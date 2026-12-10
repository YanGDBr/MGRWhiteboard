using System.Diagnostics;

using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.App.Tests;

/// <summary>Lousa grande: desenhar não pode travar com milhares de traços.</summary>
public sealed class PerformanceTests
{
    private readonly ITestOutputHelper _output;

    public PerformanceTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task BoardWithThousandsOfStrokesRendersQuickly() =>
        BoardDriver.RunAsync(board =>
        {
            var random = new Random(3);
            CommandHistory history = board.Window.History;
            for (int i = 0; i < 4000; i++)
            {
                // Metade perto da área visível, metade espalhada por uma lousa enorme.
                double spread = i % 2 == 0 ? 900 : 40_000;
                double x = random.NextDouble() * spread;
                double y = random.NextDouble() * spread;
                var points = Enumerable.Range(0, 30)
                    .Select(k => new InkPoint(x + (k * 2), y + (Math.Sin(k / 3.0) * 6), k * 8));
                history.Execute(DocumentCommands.AddStroke(Stroke.Create(points, StrokeKind.Free)));
            }

            Dispatcher.UIThread.RunJobs();
            var size = new PixelSize((int)board.Window.Bounds.Width, (int)board.Window.Bounds.Height);
            using var bitmap = new RenderTargetBitmap(size);
            bitmap.Render(board.Window); // primeiro quadro monta o cache de geometria

            var stopwatch = Stopwatch.StartNew();
            const int Frames = 10;
            for (int f = 0; f < Frames; f++)
            {
                board.Window.Board.InvalidateVisual();
                bitmap.Render(board.Window);
            }

            stopwatch.Stop();
            double perFrame = stopwatch.Elapsed.TotalMilliseconds / Frames;
            _output.WriteLine($"4000 traços: {perFrame:F1} ms por quadro");
            Assert.True(perFrame < 200, $"Quadro levou {perFrame:F1} ms.");
            return Task.CompletedTask;
        });

    [Fact]
    public Task ZoomingOverTheDotBackgroundCostsAboutTheSameAsAPlainBoard() =>
        BoardDriver.RunAsync(board =>
        {
            // O fundo de pontos era uma geometria com milhares de círculos refeita a cada passo de zoom
            // (40 ms a mais por quadro). Agora o custo do zoom com pontos fica perto do da lousa lisa.
            var random = new Random(5);
            for (int i = 0; i < 1500; i++)
            {
                double x = random.NextDouble() * 1500, y = random.NextDouble() * 1000;
                board.Window.History.Execute(DocumentCommands.AddStroke(Stroke.Create(
                    Enumerable.Range(0, 30).Select(k => new InkPoint(x + (k * 2), y + (Math.Sin(k / 3.0) * 6), k * 8)), StrokeKind.Free)));
            }

            Dispatcher.UIThread.RunJobs();
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)board.Window.Bounds.Width, (int)board.Window.Bounds.Height));
            int step = 0;
            double ZoomFrames(BoardBackground background)
            {
                board.Window.Board.BackgroundPattern = background;
                bitmap.Render(board.Window);
                var stopwatch = Stopwatch.StartNew();
                for (int f = 0; f < 30; f++)
                {
                    board.Window.Board.ZoomBy(step++ % 2 == 0 ? 1.07 : 1 / 1.07);
                    bitmap.Render(board.Window);
                }

                return stopwatch.Elapsed.TotalMilliseconds / 30;
            }

            ZoomFrames(BoardBackground.Plain);
            double plain = ZoomFrames(BoardBackground.Plain);
            double dots = ZoomFrames(BoardBackground.Dots);
            _output.WriteLine($"zoom com fundo liso: {plain:F1} ms por quadro; com pontos: {dots:F1} ms");
            Assert.True(dots - plain < 15, $"Os pontos somam {dots - plain:F1} ms por quadro de zoom.");
            return Task.CompletedTask;
        });
}
