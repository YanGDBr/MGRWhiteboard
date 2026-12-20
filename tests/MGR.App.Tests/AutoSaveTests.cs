using Avalonia;
using Avalonia.Input;

using MGR.Core.Documents;
using MGR.Core.Persistence;

namespace MGR.App.Tests;

/// <summary>Salvamento automático das lousas da biblioteca: sem perguntar, com casa desde a primeira mudança.</summary>
public sealed class AutoSaveTests
{
    private static void Scribble(BoardDriver board, double y) =>
        board.DragOnBoard(new Point(100, y), new Point(160, y + 20), new Point(220, y));

    [Fact]
    public Task ANewBoardGetsAHomeOnTheFirstChangeAndSavesItself() =>
        BoardDriver.RunAsync(board =>
        {
            MainWindow window = board.Window;
            board.Key(Key.P);
            Assert.Null(window.Session.CurrentPath);
            Assert.True(window.IsLibraryBoard);

            // Sem mudança, nada é criado no disco.
            Assert.True(window.SaveLibraryBoardNow());
            Assert.Empty(window.Library.AllBoards());

            Scribble(board, 120);
            Assert.True(window.Session.IsDirty);
            Assert.True(window.SaveLibraryBoardNow());

            string path = Assert.IsType<string>(window.Session.CurrentPath);
            Assert.Equal(Path.Combine(window.Library.Root, "Sem título 1.mgrwb"), path);
            Assert.False(window.Session.IsDirty);
            Assert.Single(BoardFile.Load(path).Strokes);
            Assert.Equal(path, window.Recent.Paths[0]);

            // Ctrl+S só adianta a gravação, sem perguntar onde salvar.
            Scribble(board, 220);
            board.Key(Key.S, RawInputModifiers.Control);
            Assert.False(window.Session.IsDirty);
            Assert.Equal(2, BoardFile.Load(path).Strokes.Count);
            return Task.CompletedTask;
        });

    [Fact]
    public Task SwitchingAndClosingSaveWithoutAskingAndKeepAVersion() =>
        BoardDriver.RunAsync(async board =>
        {
            MainWindow window = board.Window;
            board.Key(Key.P);
            string root = window.Library.Root;
            string first = Path.Combine(root, "primeira.mgrwb");
            string second = Path.Combine(root, "segunda.mgrwb");
            BoardFile.Save(new BoardDocument(), first);
            BoardFile.Save(new BoardDocument(), second);

            // Trocar de lousa com mudanças salva a de antes, sem caixa de pergunta.
            await window.OpenFromLibraryAsync(first);
            Scribble(board, 100);
            await window.OpenFromLibraryAsync(second);
            Assert.Equal(second, window.Session.CurrentPath);
            Assert.Single(BoardFile.Load(first).Strokes);

            // A versão de antes da primeira gravação da sessão fica em .versoes.
            string version = Assert.Single(BoardVersions.List(root, first));
            Assert.Empty(BoardFile.Load(version).Strokes);

            // Fechar a janela (✕, Alt+F4) salva e fecha.
            Scribble(board, 200);
            window.Close();
            Assert.False(window.IsVisible);
            Assert.Single(BoardFile.Load(second).Strokes);
        });

    [Fact]
    public Task BoardsOutsideTheLibraryKeepTheOldWay() =>
        BoardDriver.RunAsync(board =>
        {
            MainWindow window = board.Window;
            string outside = Path.Combine(Path.GetTempPath(), $"mgr-outside-{Guid.NewGuid():N}.mgrwb");
            try
            {
                BoardFile.Save(new BoardDocument(), outside);
                Assert.True(window.OpenFrom(outside));
                Assert.False(window.IsLibraryBoard);
                board.Key(Key.P);
                Scribble(board, 100);
                Assert.True(window.SaveLibraryBoardNow());
                Assert.True(window.Session.IsDirty);
                Assert.Empty(BoardFile.Load(outside).Strokes);
            }
            finally
            {
                File.Delete(outside);
            }

            return Task.CompletedTask;
        });
}
