using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;

using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Gera imagens das telas para inspeção visual (bin/.../artifacts); só falha se a tela não abrir.</summary>
public sealed class VisualTests
{
    private readonly ITestOutputHelper _output;

    public VisualTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task DarkThemeBoard() =>
        BoardDriver.RunAsync(async board =>
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
            board.Write(ShapeClasses.Digit(3), 66, -12, 26);
            board.Write(ShapeClasses.HorizontalLine, 60, 12, 34);
            board.Write(ShapeClasses.Digit(4), 66, 36, 26);
            board.Write(ShapeClasses.X, 0, 20, 22);
            board.Write(ShapeClasses.EqualsSign, 30, 21, 22);
            board.Key(Key.Enter);
            await board.SettleAsync();
            board.Write(ShapeClasses.Digit(2), 140, 10, 30);
            board.Write(ShapeClasses.HarpoonRight, 170, 4, 32);
            board.Write(ShapeClasses.HarpoonLeft, 170, 20, 32);
            _output.WriteLine(board.Snapshot("board-dark.png"));
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        });

    [Theory]
    [InlineData("Neat", false, 28)]
    [InlineData("Neat", true, 28)]
    [InlineData("Neat", false, 64)]
    [InlineData("Fine", false, 28)]
    [InlineData("Marker", false, 28)]
    [InlineData("Marker", true, 28)]
    [InlineData("Quick", false, 28)]
    [InlineData("Stix", false, 28)]
    [InlineData("Cambria", false, 28)]
    [InlineData("LatinModern", false, 28)]
    [InlineData("Fira", false, 28)]
    [InlineData("Fira", true, 28)]
    public Task TranscriptionStyles(string look, bool dark, double size) =>
        BoardDriver.RunAsync(board =>
        {
            // As mesmas fórmulas em cada aparência, para comparar: álgebra, física, química e símbolos variados.
            // Com letra grande, só as primeiras, para ver o traço de perto.
            Application.Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            var choice = PreferencesPanel.Transcriptions.First(t => t.Key == look);
            board.Window.Board.UseTranscription(new MGR.App.Board.TranscriptionLook(choice.Style, choice.Pen, choice.Font, MGR.Rendering.LetterStyle.Italic));
            string[] formulas = size > 40 ? ["x^2 + 2x = 3   y = ax + b", "N_2 + 3H_2 <=> 2NH_3", "ρ = m/V   ω = 2π/T"] :
            [
                "x^2 + 2x = 3", "v = Δs/Δt", "N_2 + 3H_2 <=> 2NH_3", "f(x) = 3x^2 - 5", "a^2 + b^2 = c^2", "ρ = m/V",
                "ω = 2π/T", "y = ax + b", "λ ≤ μ ≠ θ", "E = m·c^2", "CaCO_3 -> CaO + CO_2", "(a + b)^2 ± 1",
            ];
            int columns = size > 40 ? 1 : 3;
            int count = size > 40 ? 3 : formulas.Length;
            double columnWidth = size > 40 ? 860 : 290, rowHeight = size > 40 ? 105 : 72;
            for (int i = 0; i < count; i++)
            {
                double left = 30 + ((i % columns) * columnWidth), top = 80 + ((i / columns) * rowHeight);
                var item = new MGR.Core.Items.TextItem(
                    MGR.Core.Items.ItemId.New(), formulas[i], new MGR.Core.Geometry.Bounds(left, top, left + columnWidth - 20, top + rowHeight),
                    size, MGR.Core.Ink.StrokeStyle.Default.ColorArgb, isFormula: true);
                board.Window.History.Execute(MGR.Core.Commands.DocumentCommands.AddItem(item));
            }

            string name = $"transcription-{look}{(dark ? "-dark" : "")}{(size > 40 ? "-large" : "")}.png";
            _output.WriteLine(board.Snapshot(name.ToLowerInvariant()));
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            return Task.CompletedTask;
        });

    [Fact]
    public Task FreeInkWithMouseTremorLooksSmooth() =>
        BoardDriver.RunAsync(board =>
        {
            // Onda e laço com o tremor de um mouse (ruído de ±1,5 px a cada ponto), com a caneta livre.
            board.Key(Key.P);
            var random = new Random(3);
            Point Jitter(double x, double y) => new(x + ((random.NextDouble() - 0.5) * 3), y + ((random.NextDouble() - 0.5) * 3));
            board.DragOnBoard([.. Enumerable.Range(0, 120).Select(i => Jitter(60 + (i * 4), 120 + (30 * Math.Sin(i / 9.0))))]);
            board.DragOnBoard([.. Enumerable.Range(0, 90).Select(i =>
            {
                double t = 2 * Math.PI * i / 80;
                return Jitter(200 + (40 * Math.Cos(t)) + (i * 1.2), 260 + (40 * Math.Sin(t)));
            })]);
            board.Window.SetPenStyle(board.Window.Board.PenStyle with { Width = 4.5 });
            board.DragOnBoard([.. Enumerable.Range(0, 60).Select(i => Jitter(380 + (i * 3), 240 + (i * 1.5)))]);
            _output.WriteLine(board.Snapshot("ink-smooth.png"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task PreferencesPanelRenders() =>
        HeadlessApp.Session.Dispatch(
            () =>
            {
                var window = new Avalonia.Controls.Window
                {
                    Content = new PreferencesPanel(new MGR.App.Settings.AppSettings { LetterStyle = MGR.Rendering.GlyphStyle.Script }),
                    Width = 560,
                    Height = 2300,
                };
                window.Show();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                string image = Path.Combine(AppContext.BaseDirectory, "artifacts", "preferences-window.png");
                Directory.CreateDirectory(Path.GetDirectoryName(image)!);
                // Janela alta para caber tudo, inclusive os atalhos das ferramentas.
                using var bitmap = new RenderTargetBitmap(new PixelSize(560, 2300));
                bitmap.Render(window);
                bitmap.Save(image, PngBitmapEncoderOptions.Default);
                _output.WriteLine(image);
                window.Close();
                return true;
            },
            TestContext.Current.CancellationToken);

    [Fact]
    public Task InkLooksRender() =>
        HeadlessApp.Session.Dispatch(
            () =>
            {
                // As cinco opções de traço lado a lado, com o mesmo exemplo e o estabilizador padrão.
                var list = new Avalonia.Controls.StackPanel { Spacing = 4, Margin = new Avalonia.Thickness(16), Background = Avalonia.Media.Brushes.White };
                foreach (MGR.Rendering.Ink.InkLook look in Enum.GetValues<MGR.Rendering.Ink.InkLook>())
                {
                    list.Children.Add(new Avalonia.Controls.TextBlock { Text = look.ToString(), Foreground = Avalonia.Media.Brushes.Gray });
                    list.Children.Add(new InkPreview { Look = look, Stabilizer = 0.5, Width = 460 });
                }

                var window = new Avalonia.Controls.Window { Width = 500, Height = 560, Content = list };
                window.Show();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                string image = Path.Combine(AppContext.BaseDirectory, "artifacts", "ink-looks.png");
                Directory.CreateDirectory(Path.GetDirectoryName(image)!);
                using var bitmap = new RenderTargetBitmap(new PixelSize(500, 560));
                bitmap.Render(window);
                bitmap.Save(image, PngBitmapEncoderOptions.Default);
                _output.WriteLine(image);
                window.Close();
                return true;
            },
            TestContext.Current.CancellationToken);

    [Fact]
    public Task HandwritingPanelRenders() =>
        HeadlessApp.Session.Dispatch(
            () =>
            {
                string path = Path.Combine(Path.GetTempPath(), $"mgr-visual-profile-{Guid.NewGuid():N}.json");
                HandwritingProfile profile = HandwritingProfile.Empty;
                var panel = new HandwritingPanel(profile, path, DefaultTemplates.Create());
                var window = new Avalonia.Controls.Window { Content = panel, Width = 1100, Height = 740 };
                window.Show();
                window.UpdateLayout();
                Point origin = panel.TeachPad.TranslatePoint(new Point(0, 0), window) ?? default;
                window.MouseDown(origin + new Point(40, 40), MouseButton.Left);
                for (int i = 1; i <= 20; i++)
                {
                    window.MouseMove(origin + new Point(40 + (i * 6), 40 + (i * 7)));
                }

                window.MouseUp(origin + new Point(160, 180), MouseButton.Left);
                window.MouseDown(origin + new Point(160, 40), MouseButton.Left);
                for (int i = 1; i <= 20; i++)
                {
                    window.MouseMove(origin + new Point(160 - (i * 6), 40 + (i * 7)));
                }

                window.MouseUp(origin + new Point(40, 180), MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                string image = Path.Combine(AppContext.BaseDirectory, "artifacts", "handwriting-window.png");
                Directory.CreateDirectory(Path.GetDirectoryName(image)!);
                using var bitmap = new RenderTargetBitmap(new PixelSize(1100, 740));
                bitmap.Render(window);
                bitmap.Save(image, PngBitmapEncoderOptions.Default);
                _output.WriteLine(image);
                window.Close();
                return true;
            },
            TestContext.Current.CancellationToken);

    [Fact]
    public Task FocusModeRenders() =>
        HeadlessApp.Session.Dispatch(
            () =>
            {
                string path = Path.Combine(Path.GetTempPath(), $"mgr-visual-profile-{Guid.NewGuid():N}.json");
                var panel = new HandwritingPanel(HandwritingProfile.Empty, path, DefaultTemplates.Create());
                var window = new Avalonia.Controls.Window { Content = panel, Width = 1100, Height = 740 };
                window.Show();
                string panelImage = Render(window, "handwriting-essentials.png");
                FocusTeachPanel focus = panel.OpenFocus();
                focus.Pad.SetStrokes([[new MGR.Core.Geometry.InkPoint(240, 60, 0), new MGR.Core.Geometry.InkPoint(300, 40, 10), new MGR.Core.Geometry.InkPoint(320, 120, 20), new MGR.Core.Geometry.InkPoint(250, 200, 30), new MGR.Core.Geometry.InkPoint(330, 200, 40)]]);
                focus.CommitNow();
                _output.WriteLine(panelImage);
                _output.WriteLine(Render(window, "focus-mode.png"));
                window.Close();
                File.Delete(path);
                return true;
            },
            TestContext.Current.CancellationToken);

    [Fact]
    public Task LibraryRenders() =>
        BoardDriver.RunAsync(async board =>
        {
            MainWindow window = board.Window;
            window.Width = 1280;
            window.Height = 760;
            string root = window.Library.Root;
            string[] boards = ["Matemática/Física/Cinemática", "Matemática/Física/Dinâmica", "Matemática/Contas", "Química/Estequiometria", "Rascunho"];
            foreach (string board1 in boards)
            {
                MGR.Core.Persistence.BoardFile.Save(new MGR.Core.Documents.BoardDocument(), Path.Combine(root, board1 + ".mgrwb"));
            }

            window.Library.SetFavorite(Path.Combine(root, "Matemática/Contas.mgrwb"), favorite: true);
            window.Library.SetCollapsed(Path.Combine(root, "Química"), collapsed: true);
            window.SetLibraryOpen(true);
            await window.OpenFromLibraryAsync(Path.Combine(root, "Matemática/Física/Cinemática.mgrwb"));
            window.UpdateLayout();
            _output.WriteLine(board.Snapshot("library.png"));
        });

    [Fact]
    public Task InsertPanelRenders() =>
        BoardDriver.RunAsync(board =>
        {
            string png = Path.Combine(Path.GetTempPath(), $"mgr-visual-{Guid.NewGuid():N}.png");
            try
            {
                using (var bitmap = new RenderTargetBitmap(new PixelSize(20, 20)))
                {
                    bitmap.Save(png, PngBitmapEncoderOptions.Default);
                }

                Assert.NotNull(board.Window.OpenInsertPanel(png));
                _output.WriteLine(board.Snapshot("insert-panel.png"));
            }
            finally
            {
                File.Delete(png);
            }

            return Task.CompletedTask;
        });

    private static string Render(Avalonia.Controls.Window window, string name)
    {
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        string image = Path.Combine(AppContext.BaseDirectory, "artifacts", name);
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)window.Width, (int)window.Height));
        bitmap.Render(window);
        bitmap.Save(image, PngBitmapEncoderOptions.Default);
        return image;
    }
}
