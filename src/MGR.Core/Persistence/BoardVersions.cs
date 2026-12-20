namespace MGR.Core.Persistence;

/// <summary>
/// Cópias de segurança das lousas da biblioteca (U16): antes de o salvamento automático gravar por cima, a versão
/// que estava no disco vai para <c>.versoes</c> (pasta escondida na raiz da biblioteca), uma por sessão ou por hora,
/// guardando só as mais novas. Servem para desfazer um erro grande depois de fechar a lousa.
/// </summary>
public static class BoardVersions
{
    /// <summary>Nome da pasta das versões, na raiz da biblioteca.</summary>
    public const string FolderName = ".versoes";

    /// <summary>Quantas versões de cada lousa ficam guardadas.</summary>
    public const int Keep = 5;

    /// <summary>Intervalo mínimo entre duas versões na mesma sessão.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    /// <summary>Pasta das versões de uma lousa (o caminho dela dentro da biblioteca, sem a extensão).</summary>
    public static string FolderFor(string libraryRoot, string boardPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(libraryRoot);
        ArgumentException.ThrowIfNullOrEmpty(boardPath);
        string relative = Path.GetRelativePath(libraryRoot, Path.GetFullPath(boardPath));
        return Path.Combine(libraryRoot, FolderName, Path.ChangeExtension(relative, null));
    }

    /// <summary>As versões guardadas de uma lousa, da mais nova para a mais antiga.</summary>
    public static IReadOnlyList<string> List(string libraryRoot, string boardPath)
    {
        string folder = FolderFor(libraryRoot, boardPath);
        return Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "*" + BoardFile.Extension).OrderByDescending(f => f, StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    /// Guarda o arquivo atual da lousa como versão, se ela existe no disco e se for a primeira gravação da sessão
    /// (<paramref name="firstInSession"/>) ou a última versão tiver mais de uma hora. Apaga as que passarem de
    /// <see cref="Keep"/>. Devolve o caminho da versão nova, ou nulo se não guardou.
    /// </summary>
    public static string? Snapshot(string libraryRoot, string boardPath, DateTime now, bool firstInSession)
    {
        if (!File.Exists(boardPath))
        {
            return null;
        }

        IReadOnlyList<string> existing = List(libraryRoot, boardPath);
        if (!firstInSession && existing.Count > 0 && now - File.GetCreationTime(existing[0]) < Interval)
        {
            return null;
        }

        string folder = FolderFor(libraryRoot, boardPath);
        Directory.CreateDirectory(folder);
        string root = Path.Combine(libraryRoot, FolderName);
        File.SetAttributes(root, File.GetAttributes(root) | FileAttributes.Hidden);

        // O nome é a data e hora, para a lista sair em ordem só pelo nome.
        string name = now.ToString("yyyy-MM-dd HH-mm-ss", System.Globalization.CultureInfo.InvariantCulture);
        string target = Path.Combine(folder, name + BoardFile.Extension);
        for (int n = 2; File.Exists(target); n++)
        {
            target = Path.Combine(folder, $"{name} {n}{BoardFile.Extension}");
        }

        File.Copy(boardPath, target);
        File.SetCreationTime(target, now);
        foreach (string old in List(libraryRoot, boardPath).Skip(Keep))
        {
            File.Delete(old);
        }

        return target;
    }
}
