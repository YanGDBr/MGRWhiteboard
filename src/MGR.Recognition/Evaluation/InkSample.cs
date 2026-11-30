using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

using MGR.Core.Geometry;

namespace MGR.Recognition.Evaluation;

/// <summary>Traço gravado de uma amostra, com identificador local à amostra.</summary>
public sealed record SampleStroke(string Id, ImmutableArray<InkPoint> Points);

/// <summary>
/// Símbolo anotado: quais traços o formam e o que ele significa. O rótulo <see cref="ScribbleLabel"/>
/// marca um rabisco fora do repertório, que o reconhecimento deve deixar como manuscrito.
/// </summary>
public sealed record SampleSymbol(ImmutableArray<string> StrokeIds, string Label)
{
    public const string ScribbleLabel = "?";

    public bool IsScribble => Label == ScribbleLabel;
}

/// <summary>Conjunto a que a amostra pertence; treino, validação e teste nunca se misturam.</summary>
public enum SampleSplit
{
    Train,
    Validation,
    Test,
}

/// <summary>
/// Escrita real gravada pelo InkRecorder: traços com horário, símbolos anotados
/// e a estrutura esperada em texto linear (<see cref="Core.Expressions.MathText"/>), que guarda as
/// relações de expoente, índice e fração. Quem escreveu é um identificador anônimo.
/// </summary>
public sealed record InkSample(
    string Writer,
    SampleSplit Split,
    string Expected,
    ImmutableArray<SampleStroke> Strokes,
    ImmutableArray<SampleSymbol> Symbols,
    DateTimeOffset CreatedAt,
    string Device = "mouse");

/// <summary>Lê e grava amostras em JSON (um arquivo por amostra).</summary>
public static class InkSampleStore
{
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static void Save(InkSample sample, string path)
    {
        ArgumentNullException.ThrowIfNull(sample);
        var file = new SampleFile(
            FormatVersion,
            sample.Writer,
            sample.Split,
            sample.Device,
            sample.Expected,
            sample.CreatedAt,
            [.. sample.Strokes.Select(s => new StrokeFile(s.Id, [.. s.Points.Select(p => new[] { Math.Round(p.X, 2), Math.Round(p.Y, 2), p.TimestampMs })]))],
            [.. sample.Symbols.Select(s => new SymbolFile([.. s.StrokeIds], s.Label))]);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(file, Options));
        File.Move(temporary, path, overwrite: true);
    }

    public static InkSample Load(string path)
    {
        SampleFile file = JsonSerializer.Deserialize<SampleFile>(File.ReadAllText(path), Options)
            ?? throw new InvalidDataException($"Amostra vazia: {path}");
        if (file.Version > FormatVersion)
        {
            throw new InvalidDataException($"Amostra em formato mais novo ({file.Version}): {path}");
        }

        return new InkSample(
            file.Writer,
            file.Split,
            file.Expected,
            [.. file.Strokes.Select(s => new SampleStroke(s.Id, [.. s.Points.Select(p => new InkPoint(p[0], p[1], (long)p[2]))]))],
            [.. file.Symbols.Select(s => new SampleSymbol([.. s.Strokes], s.Label))],
            file.CreatedAt,
            file.Device);
    }

    /// <summary>Todas as amostras (*.json) de uma pasta e subpastas.</summary>
    public static IEnumerable<InkSample> LoadAll(string directory) =>
        Directory.Exists(directory)
            ? Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(Load)
            : [];

    private sealed record SampleFile(
        int Version,
        string Writer,
        SampleSplit Split,
        string Device,
        string Expected,
        DateTimeOffset CreatedAt,
        StrokeFile[] Strokes,
        SymbolFile[] Symbols);

    private sealed record StrokeFile(string Id, double[][] Points);

    private sealed record SymbolFile(string[] Strokes, string Label);
}
