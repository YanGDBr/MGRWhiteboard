using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Tests;

/// <summary>Girar a seleção: traços e formas giram; textos andam em volta do centro e ficam de pé.</summary>
public sealed class RotateTests
{
    [Fact]
    public void StrokesAndShapesTurnTextsOnlyMoveAndUndoRestores()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke stroke = Stroke.Create([new InkPoint(100, 0, 0), new InkPoint(200, 0, 8)], StrokeKind.Free);
        var line = new ShapeItem(ItemId.New(), ShapeKind.Line, [(0, 100), (0, 200)], StrokeStyle.Default);
        var text = new TextItem(ItemId.New(), "F = m·a", new Bounds(90, -10, 110, 10), 16, StrokeStyle.Default.ColorArgb);
        history.Execute(DocumentCommands.AddStroke(stroke));
        history.Execute(DocumentCommands.AddItem(line));
        history.Execute(DocumentCommands.AddItem(text));

        // 90° no sentido horário da tela, em volta da origem: (x, y) vira (−y, x).
        history.Execute(DocumentCommands.RotateSelection(document, [stroke.Id], [line.Id, text.Id], 0, 0, Math.PI / 2));

        Stroke turned = document.RequireStroke(stroke.Id);
        Assert.Equal((0.0, 100.0), (Math.Round(turned.Points[0].X, 6), Math.Round(turned.Points[0].Y, 6)));
        Assert.Equal((0.0, 200.0), (Math.Round(turned.Points[1].X, 6), Math.Round(turned.Points[1].Y, 6)));
        var turnedLine = (ShapeItem)document.Items[0];
        Assert.Equal((-100.0, 0.0), (Math.Round(turnedLine.Points[0].X, 6), Math.Round(turnedLine.Points[0].Y, 6)));
        var movedText = (TextItem)document.Items[1];
        Assert.Equal(20, movedText.Placement.Width, 6);
        Assert.Equal((0.0, 100.0), (Math.Round(movedText.Placement.CenterX, 6), Math.Round(movedText.Placement.CenterY, 6)));
        Assert.Equal("Girar", history.UndoDescription);

        history.Undo();
        Assert.Equal(stroke.Points, document.RequireStroke(stroke.Id).Points);
        Assert.Equal(line.Points, ((ShapeItem)document.Items[0]).Points);
    }
}
