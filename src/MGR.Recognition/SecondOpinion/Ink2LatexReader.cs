using MGR.Core.Expressions;
using MGR.Core.Geometry;
using Microsoft.ML.OnnxRuntime;

namespace MGR.Recognition.SecondOpinion;

/// <summary>Lê traços manuscritos com o Ink2LaTeX r3 em CPU.</summary>
public sealed class Ink2LatexReader : IDisposable
{
    private const string EncoderFile = "encoder.onnx";
    private const string DecoderFile = "decoder.onnx";
    private const int Start = 1;
    private const int End = 2;
    private const int MaxTokens = 160;
    private static readonly string[] s_encoderInputs = ["points", "point_mask"];
    private static readonly string[] s_encoderOutputs = ["memory", "memory_mask"];
    private static readonly string[] s_decoderInputs = ["previous_tokens", "memory", "memory_mask"];
    private static readonly string[] s_decoderOutputs = ["logits"];
    private readonly SecondOpinionModel _model;
    private bool _batching = true;

    public Ink2LatexReader(string folder)
    {
        _model = new SecondOpinionModel(folder, EncoderFile, DecoderFile, threads: 1);
    }

    public static Ink2LatexReader? TryCreate(string folder) =>
        SecondOpinionModel.HasFiles(folder, EncoderFile, DecoderFile, "vocab.json") ? new Ink2LatexReader(folder) : null;

    public SecondOpinionResult Read(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) => Read(strokes, beamWidth: 1);

    public SecondOpinionResult Read(IReadOnlyList<IReadOnlyList<InkPoint>> strokes, int beamWidth) =>
        ReadAll(strokes, beamWidth) is [var best, ..] ? best : SecondOpinionResult.Empty;

    /// <summary>As leituras que sobraram na busca, da mais provável para a menos (uma só com <paramref name="beamWidth"/> 1).</summary>
    public IReadOnlyList<SecondOpinionResult> ReadAll(IReadOnlyList<IReadOnlyList<InkPoint>> strokes, int beamWidth) =>
        ReadAll(strokes, beamWidth, null);

    internal IReadOnlyList<SecondOpinionResult> ReadGuided(IReadOnlyList<IReadOnlyList<InkPoint>> strokes, RecognizedExpression proposal) =>
        ReadAll(strokes, 5, proposal);

    private List<SecondOpinionResult> ReadAll(IReadOnlyList<IReadOnlyList<InkPoint>> strokes, int beamWidth, RecognizedExpression? proposal)
    {
        ArgumentNullException.ThrowIfNull(strokes);
        if (beamWidth is not (1 or 5))
        {
            throw new ArgumentOutOfRangeException(nameof(beamWidth));
        }

        lock (_model)
        {
            _model.CheckDisposed();
            float[] features = Ink2LatexFeatures.Create(strokes);
            if (features.Length == 0)
            {
                return [];
            }

            int count = features.Length / Ink2LatexFeatures.Channels;
            var valid = new bool[count];
            Array.Fill(valid, true);
            using OrtValue points = OrtValue.CreateTensorValueFromMemory(features, [1, count, Ink2LatexFeatures.Channels]);
            using OrtValue mask = OrtValue.CreateTensorValueFromMemory(valid, [1, count]);
            using var options = new RunOptions();
            using var encoded = _model.Encoder.Run(options, s_encoderInputs, [points, mask], s_encoderOutputs);
            int[] hint = proposal is null ? [] : TokensFor(proposal.Root);
            return Decode(options, encoded[0], encoded[1], beamWidth, hint);
        }
    }

    public void Dispose() => _model.Dispose();

    // Só aceita a proposta quando a sequência de tokens volta exatamente à árvore de partida.
    internal int[] TokensFor(MathNode root)
    {
        string text = MathText.Format(root);
        var ids = new List<int>();
        for (int i = 0; i < text.Length; i++)
        {
            int start = i;
            if (text[i] == '\\')
            {
                while (i + 1 < text.Length && char.IsAsciiLetter(text[i + 1]))
                {
                    i++;
                }
            }

            string token = text[start..(i + 1)] switch
            {
                "−" => "-", "·" => @"\cdot", "Δ" => @"\Delta", "π" => @"\pi", "λ" => @"\lambda",
                "α" => @"\alpha", "β" => @"\beta", "θ" => @"\theta", "ρ" => @"\rho", "ω" => @"\omega",
                var value => value,
            };
            int id = Array.IndexOf(_model.Vocabulary, token);
            if (id <= End || ids.Count >= 64)
            {
                return [];
            }

            ids.Add(id);
        }

        string latex = SecondOpinionModel.JoinLatex([.. ids.Select(i => _model.Vocabulary[i])]);
        return LatexReading.Canonical(latex) == text ? [.. ids] : [];
    }

    private List<SecondOpinionResult> Decode(RunOptions options, OrtValue memory, OrtValue memoryMask, int beamWidth, int[] hint)
    {
        int vocabularySize = _model.Vocabulary.Length;
        Beam[] beams = [new Beam([Start], 0)];
        Beam? forced = hint.Length == 0 ? null : beams[0];
        for (int step = 0; step < MaxTokens; step++)
        {
            var candidates = new List<Beam>(beamWidth * beamWidth);
            Beam[] open = [.. beams.Where(beam => !beam.Ended)];
            candidates.AddRange(beams.Where(beam => beam.Ended));
            // O modelo só expõe a próxima distribuição. Avalia a proposta token por token no mesmo lote,
            // reaproveitando o prefixo de um feixe quando coincide e sem consumir uma das cinco vagas.
            Beam[] batch = open;
            int guided = -1;
            if (forced is { Ended: false } prefix)
            {
                guided = Array.FindIndex(open, beam => beam.Ids.AsSpan().SequenceEqual(prefix.Ids));
                if (guided < 0)
                {
                    guided = open.Length;
                    batch = [.. open, prefix];
                }
            }

            float[][] next = NextLogits(options, batch, memory, memoryMask, vocabularySize);
            if (guided >= 0 && forced is not null)
            {
                float[] row = next[guided];
                double peak = row.Skip(End).Max();
                int token = step == hint.Length ? End : hint[step];
                double score = row[token] - peak - SecondOpinionModel.ShiftedLogSumExp(row.AsSpan(End), peak);
                forced = new Beam([.. forced.Ids, token], forced.Score + score);
            }
            for (int b = 0; b < open.Length; b++)
            {
                Beam beam = open[b];
                float[] logits = next[b];
                // A ordenação estável conserva o primeiro ID no empate e a ordem dos feixes entre etapas.
                // A pista só preserva uma alternativa próxima enquanto o prefixo coincide. A nota final é a do r3.
                int preferred = b == guided && step < hint.Length ? hint[step] : -1;
                int[] bestIds = [.. Enumerable.Range(End, vocabularySize - End)
                    .OrderByDescending(id => logits[id] + (id == preferred ? 0.7 : 0)).Take(beamWidth)];
                double max = preferred < 0 ? logits[bestIds[0]] : logits.Skip(End).Max();
                double logSum = SecondOpinionModel.ShiftedLogSumExp(logits.AsSpan(End), max);
                foreach (int id in bestIds)
                {
                    double logProbability = (logits[id] - max) - logSum;
                    candidates.Add(new Beam([.. beam.Ids, id], beam.Score + logProbability));
                }
            }

            beams = [.. candidates.OrderByDescending(beam => beam.Score + (forced is { Ended: false }
                && beam.Ids.AsSpan().SequenceEqual(forced.Ids) ? 0.7 : 0)).Take(beamWidth)];
            if (forced is not { Ended: false } && Array.TrueForAll(beams, beam => beam.Ended))
            {
                break;
            }
        }

        if (forced is { Ended: true } && double.IsFinite(forced.Score) && !Array.Exists(beams, b => b.Ids.AsSpan().SequenceEqual(forced.Ids)))
        {
            beams = [.. beams, forced];
        }

        return [.. beams.OrderByDescending(beam => beam.Score).Select(beam =>
        {
            int length = beam.Ids.Length - (beam.Ended ? 2 : 1);
            var tokens = new string[length];
            for (int i = 0; i < length; i++)
            {
                tokens[i] = _model.Vocabulary[beam.Ids[i + 1]];
            }

            return new SecondOpinionResult(SecondOpinionModel.JoinLatex(tokens), beam.Score, Array.AsReadOnly(tokens));
        })];
    }

    /// <summary>
    /// Os logits do próximo símbolo de cada feixe aberto. Todos têm o mesmo comprimento, então vão numa chamada só, com a
    /// memória do codificador repetida por feixe; se o modelo recusar o lote, uma chamada por feixe.
    /// </summary>
    private float[][] NextLogits(RunOptions options, Beam[] open, OrtValue memory, OrtValue memoryMask, int vocabularySize)
    {
        if (open.Length > 1 && _batching)
        {
            try
            {
                int length = open[0].Ids.Length;
                long[] ids = [.. open.SelectMany(beam => beam.Ids)];
                using OrtValue batchIds = OrtValue.CreateTensorValueFromMemory(ids, [open.Length, length]);
                using OrtValue batchMemory = Repeat(memory, open.Length);
                using OrtValue batchMask = Repeat(memoryMask, open.Length);
                using var decoded = _model.Decoder.Run(options, s_decoderInputs, [batchIds, batchMemory, batchMask], s_decoderOutputs);
                ReadOnlySpan<float> all = decoded[0].GetTensorDataAsSpan<float>();
                int per = all.Length / open.Length;
                var result = new float[open.Length][];
                for (int b = 0; b < open.Length; b++)
                {
                    result[b] = all.Slice(((b + 1) * per) - vocabularySize, vocabularySize).ToArray();
                }

                return result;
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or NotSupportedException)
            {
                // Modelo exportado sem lote: segue uma chamada por feixe.
                _batching = false;
            }
        }

        return [.. open.Select(beam =>
        {
            using OrtValue ids = OrtValue.CreateTensorValueFromMemory(beam.Ids, [1, beam.Ids.Length]);
            using var decoded = _model.Decoder.Run(options, s_decoderInputs, [ids, memory, memoryMask], s_decoderOutputs);
            return decoded[0].GetTensorDataAsSpan<float>()[^vocabularySize..].ToArray();
        })];
    }

    /// <summary>O tensor de lote 1 repetido <paramref name="count"/> vezes no lote.</summary>
    private static OrtValue Repeat(OrtValue value, int count)
    {
        OrtTensorTypeAndShapeInfo info = value.GetTensorTypeAndShape();
        long[] shape = [count, .. info.Shape.Skip(1)];
        return info.ElementDataType switch
        {
            Microsoft.ML.OnnxRuntime.Tensors.TensorElementType.Float => Tile(value.GetTensorDataAsSpan<float>(), shape, count),
            Microsoft.ML.OnnxRuntime.Tensors.TensorElementType.Bool => Tile(value.GetTensorDataAsSpan<bool>(), shape, count),
            Microsoft.ML.OnnxRuntime.Tensors.TensorElementType.Int64 => Tile(value.GetTensorDataAsSpan<long>(), shape, count),
            Microsoft.ML.OnnxRuntime.Tensors.TensorElementType.Int32 => Tile(value.GetTensorDataAsSpan<int>(), shape, count),
            _ => throw new NotSupportedException("Tipo de tensor sem suporte a lote."),
        };

        static OrtValue Tile<T>(ReadOnlySpan<T> one, long[] shape, int count)
            where T : unmanaged
        {
            var data = new T[one.Length * count];
            for (int i = 0; i < count; i++)
            {
                one.CopyTo(data.AsSpan(i * one.Length));
            }

            return OrtValue.CreateTensorValueFromMemory(data, shape);
        }
    }

    private sealed record Beam(long[] Ids, double Score)
    {
        public bool Ended => Ids[^1] == End;
    }
}
