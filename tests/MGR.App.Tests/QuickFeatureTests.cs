using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Ink;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Fundos, copiar e colar, marca-texto, lousas recentes e paleta de comandos, na janela real.</summary>
public sealed class QuickFeatureTests
{
    private readonly ITestOutputHelper _output;

    public QuickFeatureTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task CopyPasteAndDuplicateKeepExpressionsConverted() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(2), 0, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Assert.Single(board.Window.History.Document.Expressions);

            board.Key(Key.A, RawInputModifiers.Control);
            Assert.Equal(BoardTool.Lasso, board.Window.Board.Tool);
            Assert.True(await board.Window.CopyAsync());
            Assert.True(await board.Window.PasteAnythingAsync());

            Assert.Equal(2, board.Window.History.Document.Expressions.Count);
            Assert.Equal(["2", "2"], board.Expressions());
            // O que foi colado fica selecionado, pronto para arrastar.
            Assert.Equal(board.Window.History.Document.Expressions.Last().Strokes, board.Window.Board.Selection.ToHashSet());

            board.Key(Key.D, RawInputModifiers.Control);
            Assert.Equal(3, board.Window.History.Document.Expressions.Count);

            board.Key(Key.Z, RawInputModifiers.Control);
            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Single(board.Window.History.Document.Expressions);
        });

    [Fact]
    public Task CopyWithoutSelectionExplainsWhatToDo() =>
        BoardDriver.RunAsync(async board =>
        {
            Assert.False(await board.Window.CopyAsync());
            Assert.Null(board.Window.CopiedClip);
        });

    [Fact]
    public Task HighlighterIsTranslucentAndNeverConverted() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Key(Key.H);
            Assert.Equal(BoardTool.Highlighter, board.Window.Board.Tool);
            Assert.True(board.Window.PenPanel.IsVisible);
            board.DragOnBoard(new Point(100, 200), new Point(300, 205));
            board.Key(Key.Enter);
            await board.SettleAsync();

            Stroke stroke = Assert.Single(board.Window.History.Document.Strokes);
            Assert.Equal(StrokeKind.Highlighter, stroke.Kind);
            Assert.True(stroke.Style.ColorArgb >> 24 < 0xFF, "o marca-texto deixa a escrita aparecer");
            Assert.Equal(HighlighterDefaults.Width, stroke.Style.Width);
            Assert.Empty(board.Window.History.Document.Expressions);
        });

    [Fact]
    public Task BackgroundFollowsTheSettingsAndTheMenu() =>
        BoardDriver.RunAsync(board =>
        {
            Assert.Equal(BoardBackground.Dots, board.Window.Board.BackgroundPattern);

            board.Window.UpdateSettings(board.Window.Settings with { Background = BoardBackground.Grid });
            Assert.Equal(BoardBackground.Grid, board.Window.Board.BackgroundPattern);

            PreferencesWindow preferences = board.Window.OpenPreferences();
            preferences.BackgroundBox.SelectedIndex = Array.IndexOf(PreferencesWindow.Backgrounds, BoardBackground.Lined);
            Assert.Equal(BoardBackground.Lined, board.Window.Settings.Background);
            preferences.Close();
            return Task.CompletedTask;
        });

    [Fact]
    public Task CommandPaletteFindsAndRunsActions() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.K, RawInputModifiers.Control);
            Assert.True(board.Window.PalettePanel.IsVisible);

            // Com a paleta aberta, as letras não trocam a ferramenta.
            board.Key(Key.P);
            Assert.Equal(BoardTool.FormulaPen, board.Window.Board.Tool);

            board.Window.PaletteSearch.Text = "marca texto";
            Dispatcher.UIThread.RunJobs();
            AppCommand first = Assert.IsType<AppCommand>(board.Window.PaletteList.SelectedItem);
            Assert.Equal("H", first.Shortcut);
            board.Key(Key.Enter);

            Assert.False(board.Window.PalettePanel.IsVisible);
            Assert.Equal(BoardTool.Highlighter, board.Window.Board.Tool);

            board.Key(Key.F1);
            Assert.True(board.Window.PalettePanel.IsVisible);
            board.Key(Key.Escape);
            Assert.False(board.Window.PalettePanel.IsVisible);
            return Task.CompletedTask;
        });

    [Fact]
    public Task EveryCommandHasATitleAndSearchIgnoresAccents() =>
        BoardDriver.RunAsync(board =>
        {
            IReadOnlyList<AppCommand> commands = board.Window.BuildCommands();

            Assert.All(commands, c => Assert.DoesNotContain("Command.", c.Title, StringComparison.Ordinal));
            Assert.All(commands, c => Assert.DoesNotContain("Gesture.", c.Title + c.Shortcut, StringComparison.Ordinal));
            Assert.Contains(commands, c => c.Matches("PREFERENCIAS"));
            Assert.Contains(commands, c => c.Matches("fundo quadriculado"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task RecentBoardsAreListedAndTheLastOneReopens() =>
        HeadlessApp.Session.Dispatch(
            () =>
            {
                string folder = Path.Combine(Path.GetTempPath(), $"mgr-recent-{Guid.NewGuid():N}");
                Directory.CreateDirectory(folder);
                string settings = Path.Combine(folder, "settings.json");
                string profile = Path.Combine(folder, "profile.json");
                string board = Path.Combine(folder, "aula.mgrwb");
                try
                {
                    var first = new MainWindow(Path.Combine(folder, "r1.mgrwb"), profile, settings);
                    first.Show();
                    first.History.Execute(DocumentCommands.AddStroke(Stroke.Create([new(0, 0, 0), new(10, 10, 5)], StrokeKind.Free)));
                    Assert.True(first.SaveTo(board));
                    Assert.Equal(board, first.Recent.Paths[0]);
                    first.CloseWithoutPrompt();

                    var second = new MainWindow(Path.Combine(folder, "r2.mgrwb"), profile, settings);
                    Assert.Equal(board, second.Session.CurrentPath);
                    Assert.Single(second.History.Document.Strokes);
                    second.UpdateSettings(second.Settings with { ReopenLastBoard = false });
                    second.CloseWithoutPrompt();

                    var third = new MainWindow(Path.Combine(folder, "r3.mgrwb"), profile, settings);
                    Assert.Null(third.Session.CurrentPath);

                    // Uma lousa que sumiu sai da lista ao tentar abri-la.
                    File.Delete(board);
                    third.OpenRecentAsync(board).GetAwaiter().GetResult();
                    Assert.Empty(third.Recent.Paths);
                    third.CloseWithoutPrompt();
                }
                finally
                {
                    Directory.Delete(folder, recursive: true);
                }

                return true;
            },
            TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(BoardBackground.Grid, false)]
    [InlineData(BoardBackground.Lined, false)]
    [InlineData(BoardBackground.Graph, true)]
    public Task BackgroundsAndHighlighterLook(BoardBackground background, bool dark) =>
        BoardDriver.RunAsync(async board =>
        {
            board.Window.UpdateSettings(board.Window.Settings with
            {
                Background = background,
                Theme = dark ? MGR.App.Settings.ThemeMode.Dark : MGR.App.Settings.ThemeMode.Light,
            });
            board.Write(ShapeClasses.X, 0, 20, 22);
            board.Write(ShapeClasses.EqualsSign, 30, 21, 22);
            board.Write(ShapeClasses.Digit(3), 60, 18, 26);
            board.Key(Key.Enter);
            await board.SettleAsync();
            board.Key(Key.H);
            board.DragOnBoard(new Point(70, 165), new Point(280, 168));
            board.Key(Key.K, RawInputModifiers.Control);
            board.Window.PaletteSearch.Text = "fundo";
            Dispatcher.UIThread.RunJobs();
            _output.WriteLine(board.Snapshot($"background-{background}{(dark ? "-dark" : string.Empty)}.png".ToLowerInvariant()));
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        });
}
