using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

using static MGR.Core.Tests.TestInk;

namespace MGR.Core.Tests;

/// <summary>Formas prontas, preenchimento e troca de estilo de uma seleção.</summary>
public sealed class ShapeStyleTests
{
    private static readonly StrokeStyle Blue = new(0xFF2F6FDB, 2.5);

    [Theory]
    [InlineData(ShapePreset.Rectangle, ShapeKind.Rectangle, 4)]
    [InlineData(ShapePreset.Triangle, ShapeKind.Triangle, 3)]
    [InlineData(ShapePreset.RightTriangle, ShapeKind.Triangle, 3)]
    [InlineData(ShapePreset.Rhombus, ShapeKind.Polygon, 4)]
    [InlineData(ShapePreset.Trapezoid, ShapeKind.Polygon, 4)]
    [InlineData(ShapePreset.Ellipse, ShapeKind.Ellipse, 3)]
    public void PresetFillsTheDraggedBox(ShapePreset preset, ShapeKind kind, int points)
    {
        (ShapeKind Kind, System.Collections.Immutable.ImmutableArray<(double X, double Y)> Points) shape = ShapePresets.Build(preset, (100, 50), (40, 170))!.Value;
        var item = new ShapeItem(ItemId.New(), shape.Kind, shape.Points, Blue);

        Assert.Equal(kind, shape.Kind);
        Assert.Equal(points, shape.Points.Length);
        // A forma encosta nas quatro bordas da caixa do arraste (o traço passa um pouco, metade da espessura).
        Assert.Equal(new Bounds(40, 50, 100, 170).Inflate(1.25), item.Bounds);
    }

    [Fact]
    public void SquareCircleAndRegularPolygonsKeepTheirProportions()
    {
        foreach (ShapePreset preset in new[] { ShapePreset.Square, ShapePreset.Circle })
        {
            var item = new ShapeItem(ItemId.New(), ShapePresets.Build(preset, (0, 0), (120, 40))!.Value.Kind, ShapePresets.Build(preset, (0, 0), (120, 40))!.Value.Points, Blue);
            Assert.Equal(item.Bounds.Width, item.Bounds.Height, 6);
        }

        // Pentágono e hexágono: lados iguais, dentro do quadrado do arraste.
        foreach ((ShapePreset preset, int sides) in new[] { (ShapePreset.Pentagon, 5), (ShapePreset.Hexagon, 6) })
        {
            System.Collections.Immutable.ImmutableArray<(double X, double Y)> p = ShapePresets.Build(preset, (0, 0), (120, 40))!.Value.Points;
            double[] lengths = [.. Enumerable.Range(0, sides).Select(i => Math.Sqrt(Math.Pow(p[(i + 1) % sides].X - p[i].X, 2) + Math.Pow(p[(i + 1) % sides].Y - p[i].Y, 2)))];
            Assert.True(lengths.Max() - lengths.Min() < 1e-6);
            Assert.True(p.All(q => q.X is >= -1e-6 and <= 120 + 1e-6 && q.Y is >= -1e-6 and <= 120 + 1e-6));
        }

        (ShapeKind _, System.Collections.Immutable.ImmutableArray<(double X, double Y)> right) = ShapePresets.Build(ShapePreset.RightTriangle, (0, 0), (100, 60))!.Value;
        Assert.Equal(0, ((right[0].X - right[1].X) * (right[2].X - right[1].X)) + ((right[0].Y - right[1].Y) * (right[2].Y - right[1].Y)), 9);
        Assert.Null(ShapePresets.Build(ShapePreset.Freehand, (0, 0), (10, 10)));
    }

    [Fact]
    public void RestyleChangesColorWidthAndFillInOneStep()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke ink = Line(0, 0, 50, 50, StrokeKind.Free);
        Stroke highlight = Line(0, 60, 80, 60, StrokeKind.Highlighter).WithStyle(new StrokeStyle(0x66FFD43B, 16));
        var square = new ShapeItem(ItemId.New(), ShapeKind.Rectangle, [(0, 0), (10, 0), (10, 10), (0, 10)], StrokeStyle.Default);
        var cube = new SolidItem(ItemId.New(), SolidKind.Cube, new Bounds(0, 0, 50, 50), StrokeStyle.Default);
        var text = new TextItem(ItemId.New(), "nota", new Bounds(0, 0, 40, 20), 16, StrokeStyle.Default.ColorArgb);
        history.Execute(DocumentCommands.AddStroke(ink));
        history.Execute(DocumentCommands.AddStroke(highlight));
        foreach (BoardItem item in new BoardItem[] { square, cube, text })
        {
            history.Execute(DocumentCommands.AddItem(item));
        }

        history.Execute(DocumentCommands.Restyle(document, [ink.Id, highlight.Id], [square.Id, cube.Id, text.Id], 0xFFD93B3B, 4.5, FillStyle.Light));

        Assert.Equal(new StrokeStyle(0xFFD93B3B, 4.5), document.FindStroke(ink.Id)!.Style);
        // O marca-texto troca o tom e guarda transparência e largura.
        Assert.Equal(new StrokeStyle(0x66D93B3B, 16), document.FindStroke(highlight.Id)!.Style);
        Assert.Equal((new StrokeStyle(0xFFD93B3B, 4.5), FillStyle.Light), (((ShapeItem)document.FindItem(square.Id)!).Style, ((ShapeItem)document.FindItem(square.Id)!).Fill));
        Assert.Equal(FillStyle.Light, ((SolidItem)document.FindItem(cube.Id)!).Fill);
        Assert.Equal(0xFFD93B3Bu, ((TextItem)document.FindItem(text.Id)!).ColorArgb);

        history.Undo();

        Assert.Same(ink, document.FindStroke(ink.Id));
        Assert.Same(square, document.FindItem(square.Id));
    }

    [Fact]
    public void RestyleKeepsAConvertedExpressionConverted()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        Stroke a = Line(0, 0, 10, 10);
        history.Execute(DocumentCommands.AddStroke(a));
        history.Execute(DocumentCommands.ApplyRecognition(document, [Expression("a", a)]));

        history.Execute(DocumentCommands.Restyle(document, [a.Id], [], 0xFF2E9E5B, null, null));

        Assert.Single(document.Expressions);
        Assert.Equal(0xFF2E9E5Bu, document.FindStroke(a.Id)!.Style.ColorArgb);
    }

    [Fact]
    public void FillSurvivesSaveAndLoad()
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        var circle = new ShapeItem(ItemId.New(), ShapeKind.Ellipse, [(50, 50), (90, 50), (50, 90)], Blue, fill: FillStyle.Solid);
        var cone = new SolidItem(ItemId.New(), SolidKind.Cone, new Bounds(0, 0, 60, 90), Blue, fill: FillStyle.Light);
        var line = new ShapeItem(ItemId.New(), ShapeKind.Line, [(0, 0), (10, 0)], Blue, fill: FillStyle.Solid);
        history.Execute(DocumentCommands.AddItem(circle));
        history.Execute(DocumentCommands.AddItem(cone));
        history.Execute(DocumentCommands.AddItem(line));

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);

        Assert.Equal(FillStyle.Solid, ((ShapeItem)loaded.FindItem(circle.Id)!).Fill);
        Assert.Equal(FillStyle.Light, ((SolidItem)loaded.FindItem(cone.Id)!).Fill);
        // Reta não tem interior: o preenchimento não se aplica.
        Assert.Equal(FillStyle.None, ((ShapeItem)loaded.FindItem(line.Id)!).Fill);
    }
}
