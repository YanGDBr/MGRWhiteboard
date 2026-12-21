using System.Collections.Immutable;

using System.Text.Json;
using System.Text.Json.Serialization;

using MGR.Core.Geometry;

namespace MGR.Recognition.Profile;

/// <summary>
/// Lê e grava o perfil de caligrafia em JSON. A gravação é atômica (arquivo temporário +
/// substituição), para que uma queda no meio não corrompa os exemplos já cadastrados.
/// </summary>
public static class HandwritingProfileStore
{
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>Local padrão: %AppData%\MGRWhiteboard\handwriting-profile.json.</summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MGRWhiteboard", "handwriting-profile.json");

    public static HandwritingProfile Load(string path)
    {
        if (!File.Exists(path))
        {
            return HandwritingProfile.Empty;
        }

        ProfileFile? file = JsonSerializer.Deserialize<ProfileFile>(File.ReadAllText(path), Options);
        if (file is null || file.Version > FormatVersion)
        {
            throw new InvalidDataException($"Perfil de caligrafia em formato desconhecido: {path}");
        }

        return new HandwritingProfile(
        [
            .. file.Samples.Select(s => new PersonalSample(
                s.Id,
                s.ShapeClass,
                [.. s.Strokes.Select(stroke => stroke.Select(p => new InkPoint(p[0], p[1], (long)p[2],
                    p.Length > 3 && p[3] is >= 0 and <= 1 ? (float)p[3] : null)).ToImmutableArray())],
                s.CreatedAt,
                s.Source == "correction" ? SampleSource.Correction : SampleSource.Taught)),
        ])
        {
            Cases = [.. (file.Cases ?? []).Select(c => new CaseExample(c.Letter[0], c.Upper, c.Ratio, c.CreatedAt))],
            Pairs = [.. (file.Pairs ?? []).Select(p => new PairExample([.. p.Features], p.Same))],
        };
    }

    public static void Save(HandwritingProfile profile, string path)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var file = new ProfileFile(
            FormatVersion,
            [
                .. profile.Samples.Select(s => new SampleFile(
                    s.Id,
                    s.ShapeClass,
                    s.CreatedAt,
                    [.. s.Strokes.Select(stroke => stroke.Select(SavePoint).ToArray())],
                    s.Source == SampleSource.Correction ? "correction" : null)),
            ],
            profile.Cases.IsEmpty ? null : [.. profile.Cases.Select(c => new CaseFile(c.Letter.ToString(), c.Upper, Math.Round(c.Ratio, 4), c.CreatedAt))],
            profile.Pairs.IsEmpty ? null : [.. profile.Pairs.Select(p => new PairFile([.. p.Features.Select(f => Math.Round(f, 4))], p.Same))]);

        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(file, Options));
        File.Move(temporary, path, overwrite: true);
    }

    private static double[] SavePoint(InkPoint p) => p.Pressure is >= 0 and <= 1
        ? [Math.Round(p.X, 2), Math.Round(p.Y, 2), p.TimestampMs, p.Pressure.Value]
        : [Math.Round(p.X, 2), Math.Round(p.Y, 2), p.TimestampMs];

    private sealed record ProfileFile(
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("samples")] SampleFile[] Samples,
        // Ausente nos perfis sem correção de maiúscula e minúscula (e nos antigos).
        [property: JsonPropertyName("cases"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CaseFile[]? Cases = null,
        [property: JsonPropertyName("pairs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PairFile[]? Pairs = null);

    private sealed record PairFile(
        [property: JsonPropertyName("features")] double[] Features,
        [property: JsonPropertyName("same")] bool Same);

    private sealed record CaseFile(
        [property: JsonPropertyName("letter")] string Letter,
        [property: JsonPropertyName("upper")] bool Upper,
        [property: JsonPropertyName("ratio")] double Ratio,
        [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt);

    private sealed record SampleFile(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("shape")] string ShapeClass,
        [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt,
        [property: JsonPropertyName("strokes")] double[][][] Strokes,
        // Ausente nos perfis antigos e nos exemplos ensinados; "correction" quando veio de uma correção.
        [property: JsonPropertyName("source"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Source = null);
}
