using System.Text.Json;

using MGR.Core.Geometry;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace MGR.Recognition.SecondOpinion;

/// <summary>Lê traços manuscritos com o screen2tex student em CPU.</summary>
public sealed class Screen2TexReader : IDisposable
{
    private const string EncoderFile = "encoder.int8.onnx";
    private const string DecoderFile = "decoder.int8.onnx";
    private const string MetadataFile = "student_onnx.json";
    private const int Start = 1;
    private const int End = 2;
    private const int MaxTokens = 200;
    private static readonly string[] s_encoderInputs = ["img"];
    private readonly SecondOpinionModel _model;
    private readonly long[] _emptyCacheShape;
    private readonly string[] _crossNames;
    private readonly string[] _decoderInputs;
    private readonly string[] _decoderOutputs;

    public Screen2TexReader(string folder)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, MetadataFile)));
        JsonElement root = document.RootElement;
        int layers = root.GetProperty("layers").GetInt32();
        int heads = root.GetProperty("heads").GetInt32();
        int headSize = root.GetProperty("d_head").GetInt32();
        if (layers <= 0 || heads <= 0 || headSize <= 0)
        {
            throw new InvalidDataException("Dimensões do cache screen2tex inválidas.");
        }

        _emptyCacheShape = [1, heads, 0, headSize];
        string[] suffixes = [.. Enumerable.Range(0, layers).SelectMany(i => new[] { $"k{i}", $"v{i}" })];
        _crossNames = [.. suffixes.Select(suffix => "cross_" + suffix)];
        _decoderInputs = ["ids", .. suffixes.Select(suffix => "past_" + suffix), .. _crossNames];
        _decoderOutputs = ["logits", .. suffixes.Select(suffix => "present_" + suffix)];
        _model = new SecondOpinionModel(folder, EncoderFile, DecoderFile, threads: 4);
    }

    public static Screen2TexReader? TryCreate(string folder) =>
        SecondOpinionModel.HasFiles(folder, EncoderFile, DecoderFile, MetadataFile, "vocab.json") ? new Screen2TexReader(folder) : null;

    public SecondOpinionResult Read(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        lock (_model)
        {
            _model.CheckDisposed();
            Screen2TexImage? image = Screen2TexImage.Create(strokes);
            if (image is null)
            {
                return SecondOpinionResult.Empty;
            }

            using OrtValue input = OrtValue.CreateTensorValueFromMemory(image.Pixels, [1, 1, image.Height, image.Width]);
            using var options = new RunOptions();
            using var encoded = _model.Encoder.Run(options, s_encoderInputs, [input], _crossNames);
            return Decode(options, encoded);
        }
    }

    public void Dispose() => _model.Dispose();

    private SecondOpinionResult Decode(RunOptions options, IReadOnlyList<OrtValue> cross)
    {
        int cacheCount = _crossNames.Length;
        long[] lastToken = [Start];
        using OrtValue ids = OrtValue.CreateTensorValueFromMemory(lastToken, [1, 1]);
        using OrtValue empty = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance, TensorElementType.Float, _emptyCacheShape);
        var inputs = new OrtValue[_decoderInputs.Length];
        inputs[0] = ids;
        for (int i = 0; i < cacheCount; i++)
        {
            inputs[i + 1] = empty;
            inputs[i + 1 + cacheCount] = cross[i];
        }

        var tokens = new List<string>();
        double score = 0;
        IDisposableReadOnlyCollection<OrtValue>? previous = null;
        try
        {
            for (int step = 0; step < MaxTokens; step++)
            {
                var current = _model.Decoder.Run(options, _decoderInputs, inputs, _decoderOutputs);
                previous?.Dispose();
                previous = current;

                ReadOnlySpan<float> logits = current[0].GetTensorDataAsSpan<float>()[^_model.Vocabulary.Length..];
                int best = 0;
                for (int i = 1; i < logits.Length; i++)
                {
                    if (logits[i] > logits[best])
                    {
                        best = i;
                    }
                }

                score -= SecondOpinionModel.ShiftedLogSumExp(logits, logits[best]);
                if (best == End)
                {
                    break;
                }

                tokens.Add(_model.Vocabulary[best]);
                lastToken[0] = best;
                // Os caches continuam nos tensores do ONNX até o próximo passo terminar.
                for (int i = 0; i < cacheCount; i++)
                {
                    inputs[i + 1] = current[i + 1];
                }
            }
        }
        finally
        {
            previous?.Dispose();
        }

        return new SecondOpinionResult(SecondOpinionModel.JoinLatex(tokens, decodeBytes: true), score, tokens.AsReadOnly());
    }
}