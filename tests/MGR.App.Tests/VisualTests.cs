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
    public Task PreferencesWindowRenders() =>
        HeadlessApp.Session.Dispatch(
            () =>
            {
                var window = new PreferencesWindow(new MGR.App.Settings.AppSettings { LetterStyle = MGR.Rendering.GlyphStyle.Script }) { Width = 560, Height = 680 };
                window.Show();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                string image = Path.Combine(AppContext.BaseDirectory, "artifacts", "preferences-window.png");
                Directory.CreateDirectory(Path.GetDirectoryName(image)!);
                using var bitmap = new RenderTargetBitmap(new PixelSize(560, 680));
                bitmap.Render(window);
                bitmap.Save(image, PngBitmapEncoderOptions.Default);
                _output.WriteLine(image);
                window.Close();
                return true;
            },
            TestContext.Current.CancellationToken);

    [Fact]
    public Task HandwritingWindowRenders() =>
        HeadlessApp.Session.Dispatch(
            () =>
            {
                string path = Path.Combine(Path.GetTempPath(), $"mgr-visual-profile-{Guid.NewGuid():N}.json");
                HandwritingProfile profile = HandwritingProfile.Empty;
                var window = new HandwritingWindow(profile, path, DefaultTemplates.Create()) { Width = 1100, Height = 740 };
                window.Show();
                window.UpdateLayout();
                Point origin = window.TeachPad.TranslatePoint(new Point(0, 0), window) ?? default;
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
}
