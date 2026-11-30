using Avalonia.Input;

using MGR.Core.Persistence;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Salvar, abrir e recuperar lousas na janela real (headless).</summary>
public sealed class FileTests
{
    [Fact]
    public Task SavedBoardReopensWithItsConversions() =>
        BoardDriver.RunAsync(async board =>
        {
            string path = TempBoard();
            try
            {
                board.Write(ShapeClasses.X, 0, 20, 24);
                board.Write(ShapeClasses.Digit(2), 28, 4, 16);
                board.Key(Key.Enter);
                await board.SettleAsync();
                Assert.StartsWith("• ", board.Window.Title, StringComparison.Ordinal);

                Assert.True(board.Window.SaveTo(path));
                Assert.DoesNotContain("• ", board.Window.Title, StringComparison.Ordinal);

                await board.Window.NewBoardAsync();
                Assert.Empty(board.Window.History.Document.Strokes);

                Assert.True(board.Window.OpenFrom(path));
                Assert.Equal(["x^{2}"], board.Expressions());
                Assert.Equal(3, board.Window.History.Document.Strokes.Count);
            }
            finally
            {
                File.Delete(path);
            }
        });

    [Fact]
    public Task CorruptedFileKeepsTheCurrentBoard() =>
        BoardDriver.RunAsync(board =>
        {
            string path = TempBoard();
            try
            {
                board.Write(ShapeClasses.Digit(5), 0, 0, 30);
                File.WriteAllText(path, "não é uma lousa");

                Assert.False(board.Window.OpenFrom(path));
                Assert.NotEmpty(board.Window.History.Document.Strokes);
            }
            finally
            {
                File.Delete(path);
            }

            return Task.CompletedTask;
        });

    [Fact]
    public Task AutosaveCopyCanBeRecoveredAndSavingRemovesIt() =>
        BoardDriver.RunAsync(board =>
        {
            string path = TempBoard();
            try
            {
                board.Write(ShapeClasses.Digit(3), 0, 0, 30);
                board.Write(ShapeClasses.Digit(7), 40, 0, 30);
                int strokes = board.Window.History.Document.Strokes.Count;

                board.Window.AutosaveNow();
                Assert.True(board.Window.Session.HasRecovery);

                // Simula um novo início do app: a lousa atual some e a cópia é recuperada.
                board.Window.UseDocumentForTests(new MGR.Core.Documents.BoardDocument());
                board.Window.RecoverFromAutosave();
                Assert.Equal(strokes, board.Window.History.Document.Strokes.Count);
                Assert.True(board.Window.Session.IsDirty);

                Assert.True(board.Window.SaveTo(path));
                Assert.False(board.Window.Session.HasRecovery);
            }
            finally
            {
                File.Delete(path);
            }

            return Task.CompletedTask;
        });

    private static string TempBoard() => Path.Combine(Path.GetTempPath(), $"mgr-test-{Guid.NewGuid():N}{BoardFile.Extension}");
}
