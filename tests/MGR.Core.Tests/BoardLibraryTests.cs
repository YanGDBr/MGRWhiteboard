using MGR.Core.Documents;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Biblioteca de lousas: pastas de verdade no disco e um índice pequeno com favoritos e pastas recolhidas.</summary>
public sealed class BoardLibraryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"mgr-library-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Board(string relative)
    {
        string path = Path.Combine(_root, relative);
        BoardFile.Save(new BoardDocument(), path);
        return path;
    }

    [Fact]
    public void ScanListsFoldersAndBoardsAndHidesDotFolders()
    {
        var library = new BoardLibrary(_root);
        Board("Matemática/Física/aula 1.mgrwb");
        Board("Matemática/contas.mgrwb");
        Board("solta.mgrwb");
        Board(".versoes/solta.1.mgrwb");
        File.WriteAllText(Path.Combine(_root, "notas.txt"), "não é lousa");

        LibraryFolder tree = library.Scan();
        Assert.Equal(["solta"], tree.Boards.Select(b => b.Name));
        LibraryFolder math = Assert.Single(tree.Folders);
        Assert.Equal("Matemática", math.Name);
        Assert.Equal(["contas"], math.Boards.Select(b => b.Name));
        Assert.Equal(["aula 1"], Assert.Single(math.Folders).Boards.Select(b => b.Name));
        Assert.Equal(3, library.AllBoards().Count());
        Assert.True(library.Contains(math.Path));
        Assert.False(library.Contains(Path.GetTempPath()));
    }

    [Fact]
    public void NewNamesNeverOverwrite()
    {
        var library = new BoardLibrary(_root);
        string first = library.NewBoardPath("Sem título");
        Assert.EndsWith("Sem título 1.mgrwb", first, StringComparison.Ordinal);
        BoardFile.Save(new BoardDocument(), first);
        Assert.EndsWith("Sem título 2.mgrwb", library.NewBoardPath("Sem título"), StringComparison.Ordinal);

        string folder = library.CreateFolder("Nova pasta");
        Assert.EndsWith("Nova pasta 2", library.CreateFolder("Nova pasta"), StringComparison.Ordinal);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public void RenameMoveAndDuplicateKeepTheIndexInStep()
    {
        var library = new BoardLibrary(_root);
        string board = Board("Química/reações.mgrwb");
        string folder = Path.Combine(_root, "Química");
        library.SetFavorite(board, favorite: true);
        library.SetCollapsed(folder, collapsed: true);

        string renamed = library.Rename(board, "Reações orgânicas");
        Assert.True(File.Exists(renamed));
        Assert.True(library.IsFavorite(renamed));

        // Mudar o nome da pasta leva junto o favorito que estava dentro dela e o estado de recolhida.
        string newFolder = library.Rename(folder, "Química geral");
        string moved = Path.Combine(newFolder, "Reações orgânicas.mgrwb");
        Assert.True(library.IsFavorite(moved));
        Assert.True(library.IsCollapsed(newFolder));

        // Mover para uma pasta que já tem o nome: ganha um número.
        Board("Reações orgânicas.mgrwb");
        string atRoot = library.Move(moved, _root);
        Assert.EndsWith("Reações orgânicas 2.mgrwb", atRoot, StringComparison.Ordinal);
        Assert.True(library.IsFavorite(atRoot));

        string copy = BoardLibrary.Duplicate(atRoot, "(cópia)");
        Assert.EndsWith("Reações orgânicas 2 (cópia).mgrwb", copy, StringComparison.Ordinal);
        Assert.False(library.IsFavorite(copy));

        // O índice sobrevive a reabrir a biblioteca.
        var reopened = new BoardLibrary(_root);
        Assert.Equal([atRoot], reopened.Favorites);
        Assert.True(reopened.IsCollapsed(newFolder));
    }

    [Fact]
    public void BadNamesAndLoopsAreRefused()
    {
        var library = new BoardLibrary(_root);
        string board = Board("a.mgrwb");
        Board("b.mgrwb");
        Assert.Throws<ArgumentException>(() => library.Rename(board, "  "));
        Assert.Throws<ArgumentException>(() => library.Rename(board, "x/y"));
        Assert.Throws<IOException>(() => library.Rename(board, "b"));
        Assert.EndsWith("A.mgrwb", library.Rename(board, "A"), StringComparison.Ordinal);

        string outer = library.CreateFolder("fora");
        string inner = library.CreateFolder("dentro", outer);
        Assert.Throws<IOException>(() => library.Move(outer, inner));
    }

    [Fact]
    public void SearchIgnoresCaseAndAccents()
    {
        var library = new BoardLibrary(_root);
        Board("Física/Cinemática.mgrwb");
        Board("Álgebra.mgrwb");
        Assert.Equal(["Cinemática"], library.Search("cinematica").Select(b => b.Name));
        Assert.Equal(["Álgebra"], library.Search("ALGEB").Select(b => b.Name));
        Assert.Empty(library.Search("  "));
    }

    [Fact]
    public void ABrokenIndexStartsEmpty()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, BoardLibrary.IndexName), "{ isto não é json");
        var library = new BoardLibrary(_root);
        Assert.Empty(library.Favorites);
        string board = Board("x.mgrwb");
        library.SetFavorite(board, favorite: true);
        Assert.Equal([board], new BoardLibrary(_root).Favorites);
    }

    [Fact]
    public void VersionsAreKeptOncePerSessionOrHourAndOnlyTheNewestFive()
    {
        var library = new BoardLibrary(_root);
        string board = Board("Física/aula.mgrwb");
        var start = new DateTime(2026, 12, 20, 10, 0, 0);

        string first = Assert.IsType<string>(BoardVersions.Snapshot(_root, board, start, firstInSession: true));
        Assert.StartsWith(Path.Combine(_root, BoardVersions.FolderName, "Física", "aula"), first, StringComparison.Ordinal);
        Assert.True(File.GetAttributes(Path.Combine(_root, BoardVersions.FolderName)).HasFlag(FileAttributes.Hidden));

        // Na mesma sessão, só depois de uma hora.
        Assert.Null(BoardVersions.Snapshot(_root, board, start.AddMinutes(20), firstInSession: false));
        Assert.NotNull(BoardVersions.Snapshot(_root, board, start.AddMinutes(70), firstInSession: false));

        for (int i = 1; i <= 6; i++)
        {
            BoardVersions.Snapshot(_root, board, start.AddDays(i), firstInSession: true);
        }

        IReadOnlyList<string> versions = BoardVersions.List(_root, board);
        Assert.Equal(BoardVersions.Keep, versions.Count);
        Assert.Contains("2026-12-26", versions[0], StringComparison.Ordinal);

        // As versões não aparecem na biblioteca, e uma lousa que ainda não existe não gera versão.
        Assert.Single(library.AllBoards());
        Assert.Null(BoardVersions.Snapshot(_root, Path.Combine(_root, "nova.mgrwb"), start, firstInSession: true));
    }
}
