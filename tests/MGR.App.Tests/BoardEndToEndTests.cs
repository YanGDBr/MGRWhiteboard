using Avalonia;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.Threading;

using MGR.Core.Expressions;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>
/// Escreve com o mouse simulado na janela real, pede a conversão e confere o resultado e a imagem.
/// As imagens ficam em <c>bin/.../artifacts</c> para inspeção visual.
/// </summary>
public sealed class BoardEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public BoardEndToEndTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task WritingAlgebraWithTheMouseConvertsIt()
    {
        HeadlessUnitTestSession session = HeadlessApp.Session;
        MainWindow window = await session.Dispatch(() =>
        {
            var w = new MainWindow { Width = 900, Height = 500 };
            w.Show();
            var random = new Random(7);
            Point origin = w.Board.TranslatePoint(new Point(0, 0), w) ?? default;
            double s = 2;
            var symbols = new (string Shape, double Left, double Top, double Size)[]
            {
                (ShapeClasses.X, 0, 20, 24),
                (ShapeClasses.Digit(2), 28, 4, 16),
                (ShapeClasses.Plus, 46, 22, 20),
                (ShapeClasses.Digit(2), 74, 12, 32),
                (ShapeClasses.X, 98, 22, 22),
                (ShapeClasses.EqualsSign, 128, 22, 24),
                (ShapeClasses.Digit(3), 160, 12, 32),
            };

            foreach ((string shape, double left, double top, double size) in symbols)
            {
                var baseShape = DefaultTemplates.BaseShapes().First(b => b.ShapeClass == shape).Shape;
                foreach (List<(double X, double Y)> stroke in DefaultTemplates.Vary(baseShape, random))
                {
                    Point At((double X, double Y) p) =>
                        origin + new Point(80 + ((left + ((p.X + 0.5) * size)) * s), 120 + ((top + ((p.Y + 0.5) * size)) * s));

                    w.MouseDown(At(stroke[0]), MouseButton.Left);
                    for (int i = 1; i < stroke.Count; i++)
                    {
                        for (int k = 1; k <= 6; k++)
                        {
                            double t = k / 6.0;
                            (double X, double Y) a = stroke[i - 1];
                            (double X, double Y) b = stroke[i];
                            w.MouseMove(At((a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t))));
                        }
                    }

                    w.MouseUp(At(stroke[^1]), MouseButton.Left);
                }
            }

            Save(w, "board-before.png");
            w.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            _output.WriteLine($"Traços: {w.History.Document.Strokes.Count}; status: {w.StatusText.Text}");
            var direct = new MGR.Recognition.ExpressionRecognizer(new ShapeRecognizer(DefaultTemplates.Create()))
                .Recognize(MGR.Core.Documents.RegionSnapshot.Capture(w.History.Document, new MGR.Core.Geometry.Bounds(-1e5, -1e5, 1e5, 1e5)));
            foreach (var ex in direct.Expressions)
            {
                _output.WriteLine("Direto: " + ex);
                foreach (var sy in ex.Symbols) _output.WriteLine($"   {sy} margem={sy.Margin:F2}");
            }
            return w;
        }, TestContext.Current.CancellationToken);

        Task pending = await session.Dispatch(() => window.Recognition.LastRecognition, TestContext.Current.CancellationToken);
        _output.WriteLine($"Tarefa: {pending.Status}");
        await pending.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        _output.WriteLine($"Tarefa depois: {pending.Status} {pending.Exception?.GetBaseException()}");
        string? converted = null;
        for (int attempt = 0; attempt < 200 && converted is null; attempt++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            converted = await session.Dispatch(() =>
            {
                Dispatcher.UIThread.RunJobs();
                if (attempt == 20)
                {
                    _output.WriteLine($"Status após 1 s: {window.StatusText.Text}");
                    window.Recognition.ConvertNow();
                }

                ConvertedExpression? e = window.History.Document.Expressions.FirstOrDefault();
                return e is null ? null : MathText.Format(e.Root);
            }, TestContext.Current.CancellationToken);
        }

        await session.Dispatch(() => Save(window, "board-after.png"), TestContext.Current.CancellationToken);
        Assert.Equal("x^{2}+2x=3", converted);
    }

    private void Save(MainWindow window, string name)
    {
        Dispatcher.UIThread.RunJobs();
        _output.WriteLine($"{name}: status = {window.StatusText.Text}");
        string directory = Path.Combine(AppContext.BaseDirectory, "artifacts");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name);
        var size = new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height);
        using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
        bitmap.Render(window);
        bitmap.Save(path, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        _output.WriteLine(path);
    }
}
