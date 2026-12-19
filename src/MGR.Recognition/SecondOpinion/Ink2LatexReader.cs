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
    public IReadOnlyList<SecondOpinionResult> ReadAll(IReadOnlyList<IReadOnlyList<InkPoint>> strokes, int beamWidth)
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
            return Decode(options, encoded[0], encoded[1], beamWidth);
        }
    }

    public void Dispose() => _model.Dispose();

    private List<SecondOpinionResult> Decode(RunOptions options, OrtValue memory, OrtValue memoryMask, int beamWidth)
    {
        int vocabularySize = _model.Vocabulary.Length;
        Beam[] beams = [new Beam([Start], 0)];
        for (int step = 0; step < MaxTokens; step++)
        {
            var candidates = new List<Beam>(beamWidth * beamWidth);
            foreach (Beam beam in beams)
            {
                if (beam.Ended)
                {
                    candidates.Add(beam);
                    continue;
                }

                using OrtValue ids = OrtValue.CreateTensorValueFromMemory(beam.Ids, [1, beam.Ids.Length]);
                using var decoded = _model.Decoder.Run(options, s_decoderInputs, [ids, memory, memoryMask], s_decoderOutputs);
                float[] logits = decoded[0].GetTensorDataAsSpan<float>()[^vocabularySize..].ToArray();
                // A ordenação estável conserva o primeiro ID no empate e a ordem dos feixes entre etapas.
                int[] bestIds = [.. Enumerable.Range(End, vocabularySize - End)
                    .OrderByDescending(id => logits[id]).Take(beamWidth)];
                double max = logits[bestIds[0]];
                double logSum = SecondOpinionModel.ShiftedLogSumExp(logits.AsSpan(End), max);
                foreach (int id in bestIds)
                {
                    double logProbability = (logits[id] - max) - logSum;
                    candidates.Add(new Beam([.. beam.Ids, id], beam.Score + logProbability));
                }
            }

            beams = [.. candidates.OrderByDescending(beam => beam.Score).Take(beamWidth)];
            if (Array.TrueForAll(beams, beam => beam.Ended))
            {
                break;
            }
        }

        return [.. beams.Select(beam =>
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

    private sealed record Beam(long[] Ids, double Score)
    {
        public bool Ended => Ids[^1] == End;
    }
}