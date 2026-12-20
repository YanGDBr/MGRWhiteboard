using System.Text.Json;

namespace MGR.App.Settings;

/// <summary>
/// Lousas abertas ou salvas por último, da mais recente para a mais antiga, guardadas num arquivo
/// próprio ao lado das preferências. Falhas de leitura ou gravação nunca impedem o uso da lousa.
/// </summary>
public sealed class RecentBoards
{
    public const int Limit = 8;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly string _path;
    private List<string> _paths;

    public RecentBoards(string path)
    {
        _path = path ?? throw new ArgumentNullException(nameof(path));
        _paths = Load(path);
    }

    /// <summary>%AppData%\MGRWhiteboard\recent.json</summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MGRWhiteboard", "recent.json");

    public IReadOnlyList<string> Paths => _paths;

    /// <summary>Põe a lousa no topo da lista (sem repetir) e grava.</summary>
    public void Add(string file)
    {
        string full = Path.GetFullPath(file);
        _paths = [full, .. _paths.Where(p => !string.Equals(p, full, StringComparison.OrdinalIgnoreCase)).Take(Limit - 1)];
        Save();
    }

    public void Remove(string file)
    {
        _paths = [.. _paths.Where(p => !string.Equals(p, file, StringComparison.OrdinalIgnoreCase))];
        Save();
    }

    /// <summary>A lousa (ou a pasta em que ela estava) mudou de nome ou de lugar: a lista acompanha.</summary>
    public void Relocate(string from, string to)
    {
        string old = Path.GetFullPath(from), now = Path.GetFullPath(to);
        _paths = [.. _paths.Select(p => string.Equals(p, old, StringComparison.OrdinalIgnoreCase) ? now
            : p.StartsWith(old + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? now + p[old.Length..] : p)];
        Save();
    }

    public void Clear()
    {
        _paths = [];
        Save();
    }

    private static List<string> Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? [.. (JsonSerializer.Deserialize<List<string>>(File.ReadAllText(path)) ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Take(Limit)]
                : [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            return [];
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            string temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_paths, Indented));
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A lista de recentes é conveniência: sem conseguir gravar, vale só nesta sessão.
        }
    }
}
