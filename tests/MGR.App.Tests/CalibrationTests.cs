using Avalonia.Controls;
using Avalonia.Media.Imaging;

using MGR.Core.Geometry;
using MGR.Recognition.Profile;

namespace MGR.App.Tests;

/// <summary>"Minha caligrafia" por fórmulas, na janela real (headless).</summary>
public sealed class CalibrationTests(ITestOutputHelper output)
{
    [Fact]
    public Task CopyingAFormulaTeachesItsSymbolsAfterTheSelfTest() =>
        HeadlessApp.Session.Dispatch(async () =>
        {
            var window = new CalibrationPanel(HandwritingProfile.Empty);
            HandwritingProfile? learned = null;
            window.Learned += (_, profile) => learned = profile;
            var host = new Avalonia.Controls.Window { Content = window, Width = 860, Height = 620 };
            host.Show();

            // Sem nada escrito, ou com traços de menos, não passa da primeira fórmula.
            await window.NextAsync();
            window.SetInk([Line(0, 0, 40, 40)]);
            await window.NextAsync();
            Assert.Equal(0, window.CopiedCount);

            // "3x+8=20" copiada; na segunda vez, vale mesmo com pouca certeza.
            window.SetInk(Formula());
            await window.NextAsync();
            if (window.CopiedCount == 0)
            {
                await window.NextAsync();
            }

            Assert.Equal(1, window.CopiedCount);
            string path = Path.Combine(AppContext.BaseDirectory, "artifacts", "calibration.png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            using (var bitmap = new RenderTargetBitmap(new Avalonia.PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height)))
            {
                bitmap.Render(window);
                bitmap.Save(path, PngBitmapEncoderOptions.Default);
            }

            output.WriteLine(path);

            // Nada é guardado antes do autoteste e da confirmação.
            await window.FinishAsync();
            Assert.Null(learned);
            await window.NextAsync();
            Assert.NotNull(learned);
            Assert.Equal(1, learned.CountFor("x"));
            host.Close();
            return true;
        }, TestContext.Current.CancellationToken);

    private static IEnumerable<IEnumerable<InkPoint>> Formula() =>
    [
        Poly((0, 5), (12, 0), (18, 8), (8, 18), (20, 28), (10, 40), (0, 36)),
        Line(32, 18, 50, 40), Line(50, 18, 32, 40),
        Line(62, 22, 84, 22), Line(73, 11, 73, 33),
        Poly((108, 5), (98, 2), (96, 12), (108, 22), (110, 34), (100, 40), (94, 32), (108, 16), (108, 5)),
        Line(122, 16, 142, 16), Line(122, 26, 142, 26),
        Poly((154, 8), (164, 0), (172, 10), (154, 40), (174, 40)),
        Poly((192, 0), (184, 12), (186, 32), (196, 40), (204, 26), (202, 8), (192, 0)),
    ];

    private static InkPoint[] Line(double x1, double y1, double x2, double y2) => Poly((x1, y1), (x2, y2));

    private static InkPoint[] Poly(params (double X, double Y)[] corners) =>
        [.. corners.Zip(corners.Skip(1)).SelectMany((s, k) => Enumerable.Range(0, 10).Select(i => new InkPoint(
            200 + s.First.X + ((s.Second.X - s.First.X) * i / 10), 100 + s.First.Y + ((s.Second.Y - s.First.Y) * i / 10), (k * 80) + (i * 8)))),
            new InkPoint(200 + corners[^1].X, 100 + corners[^1].Y, corners.Length * 80)];
}
