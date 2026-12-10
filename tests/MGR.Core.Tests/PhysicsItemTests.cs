using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.Core.Tests;

/// <summary>Vetores, ângulos e o plano inclinado: medidas, giro e arquivo.</summary>
public sealed class PhysicsItemTests
{
    [Fact]
    public void VectorsAndAnglesMeasureTurnAndSurviveSaveAndLoad()
    {
        var vector = new VectorItem(ItemId.New(), (0, 0), (30, -30), "F_1", StrokeStyle.Default, showComponents: true);
        Assert.Equal(45, vector.AngleDegrees, 6);
        VectorItem turned = vector.Rotate(0, 0, Math.PI / 2);
        Assert.Equal(315, turned.AngleDegrees, 6);

        var angle = new AngleItem(ItemId.New(), (10, 10), 350, 20, 30, "α", StrokeStyle.Default);
        Assert.Equal(30, angle.Degrees, 6);
        Assert.Equal(30, angle.Rotate(0, 0, 0.3).Degrees, 6);

        var document = new BoardDocument();
        var history = new CommandHistory(document);
        history.Execute(DocumentCommands.AddItem(vector));
        history.Execute(DocumentCommands.AddItems(PhysicsPresets.InclinedPlane((0, 0), (200, 100), StrokeStyle.Default), "Plano", group: true));
        Assert.Equal(4, document.Items.Count);
        AngleItem slope = Assert.Single(document.Items.OfType<AngleItem>());
        Assert.Equal(Math.Atan2(100, 200) * 180 / Math.PI, slope.Degrees, 6);

        using var stream = new MemoryStream();
        BoardFile.Write(document, stream);
        stream.Position = 0;
        BoardDocument loaded = BoardFile.Read(stream);
        VectorItem reloaded = Assert.Single(loaded.Items.OfType<VectorItem>());
        Assert.Equal((vector.Start, vector.End, vector.Label, vector.ShowComponents), (reloaded.Start, reloaded.End, reloaded.Label, reloaded.ShowComponents));
        Assert.Equal(slope.Degrees, Assert.Single(loaded.Items.OfType<AngleItem>()).Degrees, 6);
    }
}
