using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using MGR.Core.Documents;
using MGR.Core.Persistence;

namespace MGR.App.Tests;

/// <summary>Biblioteca de lousas na barra lateral: nova lousa, abrir, renomear, mover, buscar, favoritos e Lixeira.</summary>
public sealed class LibraryTests
{
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task FullScreenKeepsTheSidebarAndAllowsReopeningIt() =>
        BoardDriver.RunAsync(board =>
        {
            MainWindow window = board.Window;
            Click(window.LibraryButton);
            board.Key(Key.F11);
            Assert.True(window.IsFullScreen);
            Assert.True(window.LibraryPanel.IsEffectivelyVisible);
            Click(window.CollapseLibraryButton);
            Assert.True(window.LibraryButton.IsEffectivelyVisible);
            Click(window.LibraryButton);
            Assert.True(window.LibraryPanel.IsEffectivelyVisible);
            board.Key(Key.OemBackslash, RawInputModifiers.Control);
            Assert.False(window.LibraryPanel.IsVisible);
            board.Key(Key.OemBackslash, RawInputModifiers.Control);
            Assert.True(window.LibraryPanel.IsVisible);
            board.Key(Key.F11);
            Assert.False(window.IsFullScreen);
            Assert.True(window.LibraryPanel.IsVisible);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ThePanelOpensAndCollapsesAndHidesWhilePresenting() =>
        BoardDriver.RunAsync(board =>
        {
            MainWindow window = board.Window;
            Assert.False(window.LibraryPanel.IsVisible);
            Assert.True(window.LibraryButton.IsVisible);

            Click(window.LibraryButton);
            Assert.True(window.LibraryPanel.IsVisible);
            Assert.False(window.LibraryButton.IsVisible);
            Assert.True(window.Settings.LibraryOpen);

            window.SetPresenting(true);
            Assert.False(window.LibraryPanel.IsVisible);
            window.SetPresenting(false);
            Assert.True(window.LibraryPanel.IsVisible);

            board.Key(Key.OemBackslash, RawInputModifiers.Control);
            Assert.False(window.LibraryPanel.IsVisible);
            Assert.False(window.Settings.LibraryOpen);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ANewBoardIsBornInTheLibraryAndCanBeRenamed() =>
        BoardDriver.RunAsync(async board =>
        {
            MainWindow window = board.Window;
            window.SetLibraryOpen(true);
            await window.NewBoardInLibraryAsync();

            string path = Assert.IsType<string>(window.Session.CurrentPath);
            Assert.True(File.Exists(path));
            Assert.True(window.Library.Contains(path));
            Assert.Equal("Sem título 1", Path.GetFileNameWithoutExtension(path));
            Button row = Assert.IsType<Button>(window.LibraryRow("Sem título 1"));
            Assert.Contains("current", row.Classes);

            // Renomear na própria linha: o arquivo muda de nome e a lousa aberta acompanha.
            TextBox box = window.BeginRename(row, path, "Sem título 1");
            box.Text = "Cinemática";
            box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            string renamed = Path.Combine(window.Library.Root, "Cinemática.mgrwb");
            Assert.True(File.Exists(renamed));
            Assert.False(File.Exists(path));
            Assert.Equal(renamed, window.Session.CurrentPath);
            Assert.Contains("Cinemática", window.DocumentTitle.Text, StringComparison.Ordinal);
            Assert.NotNull(window.LibraryRow("Cinemática"));
        });

    [Fact]
    public Task DraggingABoardOntoAFolderMovesIt() =>
        BoardDriver.RunAsync(async board =>
        {
            MainWindow window = board.Window;
            window.SetLibraryOpen(true);
            Directory.CreateDirectory(Path.Combine(window.Library.Root, "Física"));
            await window.NewBoardInLibraryAsync();
            string path = window.Session.CurrentPath!;

            window.DragBoardForTests(path, window.LibraryRow("Física")!);
            string moved = Path.Combine(window.Library.Root, "Física", "Sem título 1.mgrwb");
            Assert.True(File.Exists(moved));
            Assert.Equal(moved, window.Session.CurrentPath);
            Assert.Equal(moved, window.Recent.Paths[0]);
        });

    [Fact]
    public Task SearchFavoritesAndTheRecycleBin() =>
        BoardDriver.RunAsync(async board =>
        {
            MainWindow window = board.Window;
            window.SetLibraryOpen(true);
            string root = window.Library.Root;
            BoardFile.Save(new BoardDocument(), Path.Combine(root, "Química", "Estequiometria.mgrwb"));
            BoardFile.Save(new BoardDocument(), Path.Combine(root, "Álgebra.mgrwb"));
            window.RefreshLibrary();

            // A busca ignora acentos e maiúsculas e mostra só os resultados.
            window.LibrarySearch.Text = "algebra";
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Assert.NotNull(window.LibraryRow("Álgebra"));
            Assert.Null(window.LibraryRow("Química"));
            window.LibrarySearch.Text = string.Empty;
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();

            // Favorita: aparece no topo, com a estrela.
            string algebra = Path.Combine(root, "Álgebra.mgrwb");
            window.Library.SetFavorite(algebra, favorite: true);
            window.RefreshLibrary();
            Assert.Equal(2, window.LibraryList.Children.OfType<Button>().Count(b => b.Tag as string == "Álgebra"));

            // Excluir a lousa aberta manda para a Lixeira e deixa uma lousa vazia na janela.
            var binned = new List<string>();
            window.SendToRecycleBin = p =>
            {
                binned.Add(p);
                File.Delete(p);
            };
            await window.OpenFromLibraryAsync(algebra);
            Assert.Equal(algebra, window.Session.CurrentPath);
            window.DeleteEntry(algebra, "Álgebra");
            Assert.Equal([algebra], binned);
            Assert.Null(window.Session.CurrentPath);
            Assert.Empty(window.Library.Favorites);
            Assert.DoesNotContain(algebra, window.Recent.Paths);
            Assert.Null(window.LibraryRow("Álgebra"));
        });
}
