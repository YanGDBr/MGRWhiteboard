using System.Diagnostics;

using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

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
}
