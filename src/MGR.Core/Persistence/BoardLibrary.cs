using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MGR.Core.Persistence;

/// <summary>Uma pasta da biblioteca, com as subpastas e as lousas dela (em ordem alfabética).</summary>
public sealed record LibraryFolder(string Path, string Name, IReadOnlyList<LibraryFolder> Folders, IReadOnlyList<LibraryBoard> Boards);

/// <summary>Uma lousa da biblioteca.</summary>
public sealed record LibraryBoard(string Path, string Name, DateTime Modified);

/// <summary>
/// Biblioteca de lousas (U5): uma pasta de verdade no disco (por padrão <c>Documentos\MGRWhiteboard</c>), em que cada
/// pasta da biblioteca é uma pasta e cada lousa é um <c>.mgrwb</c>. Favoritos e pastas recolhidas ficam num índice
/// pequeno, <c>library.json</c>, recriado se sumir. Pastas que começam com ponto (como <c>.versoes</c>) não aparecem.
/// Nomes e caminhos de pastas são relativos à raiz no índice, para a biblioteca poder mudar de lugar.
/// </summary>
public sealed class BoardLibrary
{
    /// <summary>Nome do índice na raiz da biblioteca.</summary>
    public const string IndexName = "library.json";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly List<string> _favorites = [];
    private readonly HashSet<string> _collapsed = new(StringComparer.OrdinalIgnoreCase);

    public BoardLibrary(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        Root = System.IO.Path.GetFullPath(root);
        Directory.CreateDirectory(Root);
        LoadIndex();
    }

    /// <summary>Documentos\MGRWhiteboard</summary>
    public static string DefaultRoot =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MGRWhiteboard");

    public string Root { get; }

    /// <summary>Lousas favoritas (caminhos completos), na ordem em que foram marcadas; as que sumiram ficam de fora.</summary>
    public IReadOnlyList<string> Favorites => [.. _favorites.Select(Full).Where(File.Exists)];

    /// <summary>O caminho está dentro da biblioteca (a própria raiz conta).</summary>
    public bool Contains(string path)
    {
        string full = System.IO.Path.GetFullPath(path);
        return string.Equals(full, Root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(Root + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Lê a árvore de pastas e lousas do disco (a pasta da biblioteca é recriada se alguém a apagou).</summary>
    public LibraryFolder Scan()
    {
        Directory.CreateDirectory(Root);
        return Scan(Root);
    }

    private LibraryFolder Scan(string folder)
    {
        var info = new DirectoryInfo(folder);
        LibraryFolder[] folders =
        [
            .. info.EnumerateDirectories()
                .Where(d => !d.Name.StartsWith('.') && !d.Attributes.HasFlag(FileAttributes.Hidden))
                .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(d => Scan(d.FullName)),
        ];
        LibraryBoard[] boards =
        [
            .. info.EnumerateFiles("*" + BoardFile.Extension)
                .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(f => new LibraryBoard(f.FullName, System.IO.Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTime)),
        ];
        string name = string.Equals(folder, Root, StringComparison.OrdinalIgnoreCase) ? string.Empty : info.Name;
        return new LibraryFolder(info.FullName, name, folders, boards);
    }

    /// <summary>Todas as lousas da biblioteca, de todas as pastas.</summary>
    public IEnumerable<LibraryBoard> AllBoards() => AllBoards(Scan());

    private static IEnumerable<LibraryBoard> AllBoards(LibraryFolder folder) =>
        folder.Boards.Concat(folder.Folders.SelectMany(AllBoards));

    /// <summary>
    /// Lousas cujo nome contém o texto, sem diferenciar maiúsculas nem acentos ("fisica" acha "Física").
    /// </summary>
    public IEnumerable<LibraryBoard> Search(string text)
    {
        string wanted = Normalize(text);
        return wanted.Length == 0 ? [] : AllBoards().Where(b => Normalize(b.Name).Contains(wanted, StringComparison.Ordinal));
    }

    /// <summary>Texto sem acentos e em minúsculas, para comparar buscas.</summary>
    public static string Normalize(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString().Trim();
    }

    /// <summary>Caminho livre para uma lousa nova chamada "<paramref name="baseName"/> N" na pasta (a raiz, se nula).</summary>
    public string NewBoardPath(string baseName, string? folder = null)
    {
        string target = folder ?? Root;
        for (int n = 1; ; n++)
        {
            string path = System.IO.Path.Combine(target, $"{baseName} {n}{BoardFile.Extension}");
            if (!File.Exists(path))
            {
                return path;
            }
        }
    }

    /// <summary>Cria uma pasta com nome livre ("Nova pasta", "Nova pasta 2"...) dentro de outra (a raiz, se nula).</summary>
    public string CreateFolder(string baseName, string? parent = null)
    {
        string target = parent ?? Root;
        string path = System.IO.Path.Combine(target, baseName);
        for (int n = 2; Directory.Exists(path) || File.Exists(path); n++)
        {
            path = System.IO.Path.Combine(target, $"{baseName} {n}");
        }

        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>
    /// Renomeia uma lousa (o <c>.mgrwb</c> continua) ou uma pasta. Devolve o caminho novo. Nome vazio, com caracteres
    /// que o Windows não aceita ou já usado na mesma pasta dá erro.
    /// </summary>
    public string Rename(string path, string newName)
    {
        string name = CheckName(newName);
        bool isFile = File.Exists(path);
        string target = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, isFile ? name + BoardFile.Extension : name);
        if (string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(target), StringComparison.Ordinal))
        {
            return target;
        }

        // Só muda maiúsculas e minúsculas: o Windows trata como o mesmo nome.
        bool sameName = string.Equals(System.IO.Path.GetFullPath(path), System.IO.Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase);
        if (!sameName && (File.Exists(target) || Directory.Exists(target)))
        {
            throw new IOException($"Já existe \"{name}\" nesta pasta.");
        }

        MoveEntry(path, target, isFile);
        return target;
    }

    /// <summary>Move uma lousa ou pasta para outra pasta da biblioteca; o nome ganha um número se já existir lá.</summary>
    public string Move(string path, string folder)
    {
        bool isFile = File.Exists(path);
        string full = System.IO.Path.GetFullPath(path);
        string targetFolder = System.IO.Path.GetFullPath(folder);
        if (!isFile && (string.Equals(full, targetFolder, StringComparison.OrdinalIgnoreCase)
            || targetFolder.StartsWith(full + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
        {
            throw new IOException("Uma pasta não pode ir para dentro dela mesma.");
        }

        if (string.Equals(System.IO.Path.GetDirectoryName(full), targetFolder, StringComparison.OrdinalIgnoreCase))
        {
            return full;
        }

        string target = FreeName(targetFolder, System.IO.Path.GetFileName(full), isFile);
        MoveEntry(full, target, isFile);
        return target;
    }

    /// <summary>Copia uma lousa na mesma pasta, com o sufixo dado ("aula (cópia)").</summary>
    public static string Duplicate(string path, string copySuffix)
    {
        string folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
        string name = $"{System.IO.Path.GetFileNameWithoutExtension(path)} {copySuffix}{BoardFile.Extension}";
        string target = FreeName(folder, name, isFile: true);
        File.Copy(path, target);
        return target;
    }

    /// <summary>A lousa sumiu (foi para a Lixeira): sai dos favoritos.</summary>
    public void Forget(string path)
    {
        string relative = Relative(path);
        _favorites.RemoveAll(f => Same(f, relative) || IsInside(f, relative));
        _collapsed.RemoveWhere(f => Same(f, relative) || IsInside(f, relative));
        SaveIndex();
    }

    public bool IsFavorite(string path) => _favorites.Any(f => Same(f, Relative(path)));

    public void SetFavorite(string path, bool favorite)
    {
        string relative = Relative(path);
        _favorites.RemoveAll(f => Same(f, relative));
        if (favorite)
        {
            _favorites.Add(relative);
        }

        SaveIndex();
    }

    public bool IsCollapsed(string folder) => _collapsed.Contains(Relative(folder));

    public void SetCollapsed(string folder, bool collapsed)
    {
        string relative = Relative(folder);
        if (collapsed ? _collapsed.Add(relative) : _collapsed.Remove(relative))
        {
            SaveIndex();
        }
    }

    private void MoveEntry(string from, string to, bool isFile)
    {
        if (isFile)
        {
            File.Move(from, to);
        }
        else
        {
            Directory.Move(from, to);
        }

        // O índice acompanha: favoritos e pastas recolhidas com o caminho novo (inclusive o que estava dentro da pasta).
        string oldRelative = Relative(from), newRelative = Relative(to);
        string Update(string entry) => Same(entry, oldRelative) ? newRelative
            : IsInside(entry, oldRelative) ? newRelative + entry[oldRelative.Length..] : entry;
        for (int i = 0; i < _favorites.Count; i++)
        {
            _favorites[i] = Update(_favorites[i]);
        }

        string[] collapsed = [.. _collapsed.Select(Update)];
        _collapsed.Clear();
        _collapsed.UnionWith(collapsed);
        SaveIndex();
    }

    private static string FreeName(string folder, string fileName, bool isFile)
    {
        string stem = isFile ? System.IO.Path.GetFileNameWithoutExtension(fileName) : fileName;
        string extension = isFile ? System.IO.Path.GetExtension(fileName) : string.Empty;
        string path = System.IO.Path.Combine(folder, fileName);
        for (int n = 2; File.Exists(path) || Directory.Exists(path); n++)
        {
            path = System.IO.Path.Combine(folder, $"{stem} {n}{extension}");
        }

        return path;
    }

    private static string CheckName(string name)
    {
        string trimmed = (name ?? string.Empty).Trim().TrimEnd('.');
        if (trimmed.Length == 0 || trimmed.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || trimmed.IndexOfAny(['<', '>', ':', '"', '/', '\\', '|', '?', '*']) >= 0)
        {
            throw new ArgumentException($"Nome inválido: \"{name}\".", nameof(name));
        }

        return trimmed;
    }

    private string Relative(string path) =>
        System.IO.Path.GetRelativePath(Root, System.IO.Path.GetFullPath(path)).Replace('\\', '/');

    private string Full(string relative) =>
        System.IO.Path.GetFullPath(System.IO.Path.Combine(Root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar)));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsInside(string entry, string folder) =>
        entry.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    private string IndexPath => System.IO.Path.Combine(Root, IndexName);

    /// <summary>Lê o índice; um índice ausente ou estragado começa vazio (as lousas estão no disco, nada se perde).</summary>
    private void LoadIndex()
    {
        try
        {
            if (File.Exists(IndexPath) && JsonNode.Parse(File.ReadAllText(IndexPath)) is JsonObject index)
            {
                _favorites.AddRange(Strings(index["favorites"]));
                _collapsed.UnionWith(Strings(index["collapsed"]));
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            _favorites.Clear();
            _collapsed.Clear();
        }
    }

    private static IEnumerable<string> Strings(JsonNode? node) =>
        node is JsonArray array ? array.OfType<JsonValue>().Select(v => v.TryGetValue(out string? s) ? s : null).OfType<string>() : [];

    private void SaveIndex()
    {
        var index = new JsonObject
        {
            ["favorites"] = new JsonArray([.. _favorites.Select(f => (JsonNode?)f)]),
            ["collapsed"] = new JsonArray([.. _collapsed.Order(StringComparer.OrdinalIgnoreCase).Select(f => (JsonNode?)f)]),
        };
        try
        {
            File.WriteAllText(IndexPath, index.ToJsonString(Indented));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // O índice é só conveniência (favoritos, pastas recolhidas): falhar nele não pode atrapalhar a lousa.
        }
    }
}
