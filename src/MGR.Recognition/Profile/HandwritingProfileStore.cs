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
                [.. s.Strokes.Select(stroke => stroke.Select(p => new InkPoint(p[0], p[1], (long)p[2])).ToImmutableArray())],
                s.CreatedAt,
                s.Source == "correction" ? SampleSource.Correction : SampleSource.Taught)),
        ]);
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
                    [.. s.Strokes.Select(stroke => stroke.Select(p => new[] { Math.Round(p.X, 2), Math.Round(p.Y, 2), p.TimestampMs }).ToArray())],
                    s.Source == SampleSource.Correction ? "correction" : null)),
            ]);

        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(file, Options));
        File.Move(temporary, path, overwrite: true);
    }

    private sealed record ProfileFile(
        [property: JsonPropertyName("version")] int Version,
        [property: JsonPropertyName("samples")] SampleFile[] Samples);

    private sealed record SampleFile(
        [property: JsonPropertyName("id")] Guid Id,
        [property: JsonPropertyName("shape")] string ShapeClass,
        [property: JsonPropertyName("createdAt")] DateTimeOffset CreatedAt,
        [property: JsonPropertyName("strokes")] double[][][] Strokes,
        // Ausente nos perfis antigos e nos exemplos ensinados; "correction" quando veio de uma correção.
        [property: JsonPropertyName("source"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Source = null);
}
