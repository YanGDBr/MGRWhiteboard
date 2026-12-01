using System.Text.Json;

using MGR.Core.Geometry;
using Microsoft.ML.OnnxRuntime;

namespace MGR.Recognition.Neural;

public sealed record SymbolInput(IReadOnlyList<IReadOnlyList<InkPoint>> Strokes);

/// <param name="Logit">Saída bruta do modelo para a classe (antes da temperatura).</param>
public sealed record SymbolProbability(int ClassIndex, string Label, string Latex, bool IsJunk, double Probability, double Logit);

public sealed record SymbolClassification(IReadOnlyList<SymbolProbability> Probabilities, IReadOnlyList<float> Embedding);

/// <summary>Classifica lotes de símbolos em CPU, sem acesso à rede.</summary>
public sealed class NeuralSymbolClassifier : IDisposable
{
    public const int EmbeddingSize = 128;

    private static readonly string[] s_inputNames = ["image", "trajectory", "extras"];
    private static readonly string[] s_outputNames = ["logits", "embedding"];
    private static readonly JsonSerializerOptions s_jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly Metadata _metadata;
    private readonly InferenceSession _session;
    private readonly Lock _lifetimeLock = new();
    private int _activeClassifications;
    private bool _disposed;

    public NeuralSymbolClassifier(string modelPath, string metadataPath)
        : this(File.ReadAllBytes(modelPath), File.ReadAllBytes(metadataPath))
    {
    }

    public NeuralSymbolClassifier(byte[] modelBytes, byte[] metadataBytes)
        : this(modelBytes, JsonSerializer.Deserialize<Metadata>(metadataBytes, s_jsonOptions))
    {
    }

    /// <summary>Lê os streams a partir das posições atuais e os deixa abertos.</summary>
    public NeuralSymbolClassifier(Stream modelStream, Stream metadataStream)
        : this(ReadModel(modelStream), JsonSerializer.Deserialize<Metadata>(metadataStream, s_jsonOptions))
    {
    }

    private NeuralSymbolClassifier(byte[] modelBytes, Metadata? metadata)
    {
        ArgumentNullException.ThrowIfNull(modelBytes);
        if (metadata is null || metadata.Version != 1 || !double.IsFinite(metadata.Temperature) || metadata.Temperature <= 0
            || (metadata.Scale is { } scale && (!double.IsFinite(scale) || scale <= 0))
            || metadata.Classes is null || (uint)metadata.JunkClass >= (uint)metadata.Classes.Length
            || metadata.Classes.Any(c => c is null || c.Latex is null || c.Label is null))
        {
            throw new InvalidDataException("Metadados inválidos para o classificador de símbolos versão 1.");
        }
        _metadata = metadata;

        // A sessão usa o provedor padrão de CPU do ONNX Runtime.
        using var options = new SessionOptions { IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount, 1, 4) };
        _session = new InferenceSession(modelBytes, options);
        try
        {
            ValidateContract();
        }
        catch
        {
            _session.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Retorna os resultados na ordem do lote, com as classes permitidas e a classe de lixo em ordem
    /// decrescente de probabilidade. Empates seguem a ordem das classes nos metadados.
    /// </summary>
    /// <summary>Temperatura de calibração: probabilidade = softmax(logit / temperatura).</summary>
    public double Temperature => _metadata.Temperature;

    /// <summary>Escala da cabeça de cosseno (logit = escala × cosseno com o protótipo da classe), se informada.</summary>
    public double? EmbeddingScale => _metadata.Scale;

    public IReadOnlyList<SymbolClassification> Classify(IReadOnlyList<SymbolInput> batch, IReadOnlySet<string>? allowedLabels = null)
    {
        ArgumentNullException.ThrowIfNull(batch);
        lock (_lifetimeLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _activeClassifications++;
        }

        try
        {
            return batch.Count == 0 ? [] : RunBatch(batch, allowedLabels);
        }
        finally
        {
            lock (_lifetimeLock)
            {
                _activeClassifications--;
                if (_disposed && _activeClassifications == 0)
                {
                    _session.Dispose();
                }
            }
        }
    }

    public void Dispose()
    {
        lock (_lifetimeLock)
        {
            if (_disposed)
            {
                return;
            }

            // As inferências em andamento terminam antes de liberar a sessão nativa.
            _disposed = true;
            if (_activeClassifications == 0)
            {
                _session.Dispose();
            }
        }
    }

    private SymbolClassification[] RunBatch(IReadOnlyList<SymbolInput> batch, IReadOnlySet<string>? allowedLabels)
    {
        const int imageSize = SymbolFeatures.ImageSize;
        const int imageLength = imageSize * imageSize;
        const int trajectoryPoints = SymbolFeatures.TrajectoryPoints;
        const int trajectoryChannels = SymbolFeatures.TrajectoryChannels;
        const int trajectoryLength = trajectoryPoints * trajectoryChannels;
        const int extraCount = SymbolFeatures.ExtraCount;
        int count = batch.Count;
        int classCount = _metadata.Classes.Length;
        var images = new float[checked(count * imageLength)];
        var trajectories = new float[checked(count * trajectoryLength)];
        var extras = new float[checked(count * extraCount)];
        for (int i = 0; i < count; i++)
        {
            SymbolFeatures.Write(batch[i].Strokes, images.AsSpan(i * imageLength, imageLength),
                trajectories.AsSpan(i * trajectoryLength, trajectoryLength), extras.AsSpan(i * extraCount, extraCount));
        }

        int[] eligible = [.. Enumerable.Range(0, classCount).Where(i =>
            i == _metadata.JunkClass || allowedLabels is null || allowedLabels.Contains(_metadata.Classes[i].Label))];
        var logits = new float[checked(count * classCount)];
        var embeddings = new float[checked(count * EmbeddingSize)];
        using OrtValue imageInput = OrtValue.CreateTensorValueFromMemory(images, [count, 1, imageSize, imageSize]);
        using OrtValue trajectoryInput = OrtValue.CreateTensorValueFromMemory(trajectories, [count, trajectoryPoints, trajectoryChannels]);
        using OrtValue extrasInput = OrtValue.CreateTensorValueFromMemory(extras, [count, extraCount]);
        using OrtValue logitsOutput = OrtValue.CreateTensorValueFromMemory(logits, [count, classCount]);
        using OrtValue embeddingOutput = OrtValue.CreateTensorValueFromMemory(embeddings, [count, EmbeddingSize]);
        using var options = new RunOptions();
        _session.Run(options, s_inputNames, [imageInput, trajectoryInput, extrasInput], s_outputNames, [logitsOutput, embeddingOutput]);

        var results = new SymbolClassification[count];
        for (int i = 0; i < count; i++)
        {
            SymbolProbability[] probabilities = Softmax(logits.AsSpan(i * classCount, classCount), eligible);
            float[] embedding = embeddings.AsSpan(i * EmbeddingSize, EmbeddingSize).ToArray();
            results[i] = new SymbolClassification(probabilities, embedding);
        }
        return results;
    }

    private SymbolProbability[] Softmax(ReadOnlySpan<float> logits, int[] eligible)
    {
        double max = double.NegativeInfinity;
        foreach (int index in eligible)
        {
            float logit = logits[index];
            if (!float.IsFinite(logit))
            {
                throw new InvalidDataException("O classificador retornou um logit não finito.");
            }
            max = Math.Max(max, logit);
        }

        // Subtrair o máximo antes de dividir evita overflow para temperaturas muito pequenas.
        var weights = new double[eligible.Length];
        double sum = 0;
        for (int i = 0; i < eligible.Length; i++)
        {
            weights[i] = Math.Exp((logits[eligible[i]] - max) / _metadata.Temperature);
            sum += weights[i];
        }

        var probabilities = new SymbolProbability[eligible.Length];
        for (int i = 0; i < eligible.Length; i++)
        {
            int index = eligible[i];
            ModelClass modelClass = _metadata.Classes[index];
            probabilities[i] = new SymbolProbability(index, modelClass.Label, modelClass.Latex,
                index == _metadata.JunkClass, weights[i] / sum, logits[index]);
        }

        Array.Sort(probabilities, static (a, b) =>
        {
            int comparison = b.Probability.CompareTo(a.Probability);
            return comparison != 0 ? comparison : a.ClassIndex.CompareTo(b.ClassIndex);
        });
        return probabilities;
    }

    private void ValidateContract()
    {
        if (_session.InputMetadata.Count != s_inputNames.Length || _session.OutputMetadata.Count != s_outputNames.Length)
        {
            throw new InvalidDataException("O classificador ONNX deve ter três entradas e duas saídas.");
        }

        ValidateTensor(_session.InputMetadata, "image", [-1, 1, SymbolFeatures.ImageSize, SymbolFeatures.ImageSize]);
        ValidateTensor(_session.InputMetadata, "trajectory", [-1, SymbolFeatures.TrajectoryPoints, SymbolFeatures.TrajectoryChannels]);
        ValidateTensor(_session.InputMetadata, "extras", [-1, SymbolFeatures.ExtraCount]);
        ValidateTensor(_session.OutputMetadata, "logits", [-1, _metadata.Classes.Length]);
        ValidateTensor(_session.OutputMetadata, "embedding", [-1, EmbeddingSize]);
    }

    private static void ValidateTensor(IReadOnlyDictionary<string, NodeMetadata> tensors, string name, ReadOnlySpan<int> shape)
    {
        if (!tensors.TryGetValue(name, out NodeMetadata? tensor) || !tensor.IsTensor || tensor.ElementType != typeof(float)
            || !shape.SequenceEqual(tensor.Dimensions))
        {
            throw new InvalidDataException($"Tensor ONNX '{name}' incompatível com o contrato do classificador de símbolos.");
        }
    }

    private static byte[] ReadModel(Stream modelStream)
    {
        ArgumentNullException.ThrowIfNull(modelStream);
        using var bytes = new MemoryStream();
        modelStream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private sealed class Metadata
    {
        public required int Version { get; init; }
        public required double Temperature { get; init; }
        public double? Scale { get; init; }
        public required int JunkClass { get; init; }
        public required ModelClass[] Classes { get; init; }
    }

    private sealed class ModelClass
    {
        public required string Latex { get; init; }
        public required string Label { get; init; }
    }
}