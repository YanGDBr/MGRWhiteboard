using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Cor e espessura da caneta valem para os traços e formas desenhados depois da escolha.</summary>
public sealed class PenStyleTests
{
    [Fact]
    public Task NewStrokesUseTheChosenColorAndWidth() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(100, 100), new Point(140, 120), new Point(180, 100));
            var red = new StrokeStyle(MainWindow.PenColorChoices.Single(c => c.Key == "Pen.Color.Red").Argb, 4.5);
            board.Window.SetPenStyle(red);
            board.DragOnBoard(new Point(100, 200), new Point(140, 220), new Point(180, 200));

            Stroke[] strokes = [.. board.Window.History.Document.Strokes.OrderBy(s => s.StartTimeMs)];
            Assert.Equal(StrokeStyle.Default, strokes[0].Style);
            Assert.Equal(red, strokes[1].Style);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ShapesUseTheChosenColorAndWidth() =>
        BoardDriver.RunAsync(board =>
        {
            var blue = new StrokeStyle(MainWindow.PenColorChoices.Single(c => c.Key == "Pen.Color.Blue").Argb, 1.5);
            board.Window.SetPenStyle(blue);
            board.Key(Key.G);
            board.DragOnBoard([.. Enumerable.Range(0, 21).Select(i => new Point(100 + (i * 15), 250))]);

            ShapeItem line = Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(blue, line.Style);
            return Task.CompletedTask;
        });

    [Fact]
    public Task EveryChoiceHasAText() =>
        BoardDriver.RunAsync(board =>
        {
            foreach (string key in MainWindow.PenColorChoices.Select(c => c.Key).Concat(MainWindow.PenWidthChoices.Select(w => w.Key)))
            {
                Assert.IsType<string>(Application.Current!.FindResource(key));
            }

            return Task.CompletedTask;
        });
}
