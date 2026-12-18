using System.Globalization;
using System.Text;
using System.Text.Json;

using Microsoft.ML.OnnxRuntime;

namespace MGR.Recognition.SecondOpinion;

internal sealed class SecondOpinionModel : IDisposable
{
    private bool _disposed;

    public SecondOpinionModel(string folder, string encoderFile, string decoderFile, int threads)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "vocab.json")));
        JsonElement root = document.RootElement;
        JsonElement tokens = root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("tokens");
        Vocabulary = [.. tokens.EnumerateArray().Select(t => t.GetString() ?? throw new InvalidDataException("Token ONNX nulo."))];
        if (Vocabulary.Length <= 3)
        {
            throw new InvalidDataException("Vocabulário ONNX incompleto.");
        }

        using var options = new SessionOptions { IntraOpNumThreads = threads, InterOpNumThreads = 1 };
        Encoder = new InferenceSession(Path.Combine(folder, encoderFile), options);
        try
        {
            Decoder = new InferenceSession(Path.Combine(folder, decoderFile), options);
        }
        catch
        {
            Encoder.Dispose();
            throw;
        }
    }

    public string[] Vocabulary { get; }

    public InferenceSession Encoder { get; }

    public InferenceSession Decoder { get; }

    public void CheckDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        lock (this)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Decoder.Dispose();
            Encoder.Dispose();
        }
    }

    public static bool HasFiles(string folder, params string[] files)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        return files.All(file => File.Exists(Path.Combine(folder, file)));
    }

    public static double ShiftedLogSumExp(ReadOnlySpan<float> logits, double max)
    {
        double sum = 0;
        foreach (float logit in logits)
        {
            sum += Math.Exp(logit - max);
        }

        return Math.Log(sum);
    }

    public static string JoinLatex(IReadOnlyList<string> tokens, bool decodeBytes = false)
    {
        var latex = new StringBuilder();
        Span<byte> bytes = decodeBytes ? new byte[tokens.Count] : [];
        for (int i = 0; i < tokens.Count; i++)
        {
            string token = tokens[i];
            if (decodeBytes && TryGetByte(token, out byte value))
            {
                int count = 0;
                do
                {
                    bytes[count++] = value;
                    i++;
                }
                while (i < tokens.Count && TryGetByte(tokens[i], out value));
                i--;
                token = Encoding.UTF8.GetString(bytes[..count]);
            }
            else if (decodeBytes && token == "<sp>")
            {
                token = " ";
            }

            if (token.Length > 0 && char.IsLetter(token[0]) && EndsWithControlWord(latex))
            {
                latex.Append(' ');
            }

            latex.Append(token);
        }

        return latex.ToString();
    }

    private static bool TryGetByte(string token, out byte value)
    {
        value = 0;
        return token.Length == 6 && token.StartsWith("<0x", StringComparison.Ordinal) && token[^1] == '>'
            && byte.TryParse(token.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value) && value >= 0x80;
    }

    private static bool EndsWithControlWord(StringBuilder latex)
    {
        int at = latex.Length;
        while (at > 0 && char.IsAsciiLetter(latex[at - 1]))
        {
            at--;
        }

        if (at == latex.Length)
        {
            return false;
        }

        int endOfSlashes = at;
        while (at > 0 && latex[at - 1] == '\\')
        {
            at--;
        }

        return (endOfSlashes - at) % 2 != 0;
    }
}