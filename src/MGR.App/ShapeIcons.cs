using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using MGR.App.Board;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Miniatura de uma forma pronta para os botões da ferramenta Formas, desenhada como na lousa.</summary>
public sealed class ShapePresetIcon : Control
{
    public ShapePreset Preset { get; init; }

    public override void Render(DrawingContext context)
    {
        IBrush brush = this.TryFindResource("Text.Primary", ActualThemeVariant, out object? value) && value is IBrush themed ? themed : Brushes.Gray;
        double w = Bounds.Width, h = Bounds.Height;
        // Retângulo e elipse mais largos que altos, para não parecerem o quadrado e o círculo.
        ((double X, double Y) start, (double X, double Y) end) = Preset switch
        {
            ShapePreset.Line or ShapePreset.Arrow => ((3.0, h - 4), (w - 3, 4.0)),
            ShapePreset.Rectangle or ShapePreset.Ellipse => ((2.0, 6.0), (w - 2, h - 6)),
            _ => ((3.0, 3.0), (w - 3, h - 3)),
        };
        if (Preset is ShapePreset.Vector or ShapePreset.Angle or ShapePreset.InclinedPlane)
        {
            DrawPhysicsIcon(context, brush, w, h);
        }
        else if (Preset == ShapePreset.Table)
        {
            var table = new TableItem(ItemId.New(), new MGR.Core.Geometry.Bounds(2, 4, w - 2, h - 4), 3, 3, new StrokeStyle(0, 1.2));
            BoardCanvas.DrawTable(context, table, brush);
        }
        else if (ShapePresets.Build(Preset, start, end) is { } built)
        {
            BoardCanvas.DrawShape(context, new ShapeItem(ItemId.New(), built.Kind, built.Points, new StrokeStyle(0, 1.4)), brush);
        }
    }

    private void DrawPhysicsIcon(DrawingContext context, IBrush brush, double w, double h)
    {
        var pen = new Pen(brush, 1.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        switch (Preset)
        {
            case ShapePreset.Vector:
                context.DrawLine(pen, new Point(3, h - 4), new Point(w - 4, 5));
                context.DrawLine(pen, new Point(w - 4, 5), new Point(w - 10, 6));
                context.DrawLine(pen, new Point(w - 4, 5), new Point(w - 5, 11));
                context.DrawLine(pen, new Point(4, 4), new Point(9, 4));
                break;
            case ShapePreset.Angle:
                context.DrawLine(pen, new Point(3, h - 4), new Point(w - 3, h - 4));
                context.DrawLine(pen, new Point(3, h - 4), new Point(w - 6, 4));
                context.DrawGeometry(null, pen, StreamGeometry.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"M {11} {h - 4} A 8 8 0 0 0 {9.3} {h - 9}")));
                break;
            default:
                context.DrawGeometry(null, pen, StreamGeometry.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"M 2 {h - 3} L {w - 2} {h - 3} L {w - 2} 4 Z")));
                context.DrawGeometry(null, pen, StreamGeometry.Parse(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"M 9 {h - 8.5} L 13.5 {h - 11.5} L 16 {h - 7.5} L 11.5 {h - 4.5} Z")));
                break;
        }
    }
}

/// <summary>Miniatura do preenchimento: um quadrado só com o contorno, claro ou cheio.</summary>
public sealed class FillIcon : Control
{
    public FillStyle Fill { get; init; }

    public override void Render(DrawingContext context)
    {
        IBrush brush = this.TryFindResource("Text.Primary", ActualThemeVariant, out object? value) && value is IBrush themed ? themed : Brushes.Gray;
        var square = new Rect(3, 3, Math.Max(1, Bounds.Width - 6), Math.Max(1, Bounds.Height - 6));
        if (Fill != FillStyle.None)
        {
            using (context.PushOpacity(Fill == FillStyle.Light ? 0.3 : 1))
            {
                context.DrawRectangle(brush, null, square, 3, 3);
            }
        }

        context.DrawRectangle(null, new Pen(brush, 1.4), square, 3, 3);
    }
}

/// <summary>Miniatura de um componente de circuito (ou do fio, quando não há componente).</summary>
public sealed class CircuitPartIcon : Control
{
    public CircuitPart? Part { get; init; }

    public override void Render(DrawingContext context)
    {
        IBrush brush = this.TryFindResource("Text.Primary", ActualThemeVariant, out object? value) && value is IBrush themed ? themed : Brushes.Gray;
        double w = Bounds.Width, h = Bounds.Height;
        if (Part is not CircuitPart part)
        {
            var pen = new Pen(brush, 1.4, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            context.DrawLine(pen, new Point(3, 5), new Point(w - 8, 5));
            context.DrawLine(pen, new Point(w - 8, 5), new Point(w - 8, h - 4));
            context.DrawEllipse(brush, null, new Point(3, 5), 1.8, 1.8);
            context.DrawEllipse(brush, null, new Point(w - 8, h - 4), 1.8, 1.8);
            return;
        }

        var circuit = new CircuitItem(ItemId.New(), [new CircuitComponent(part, w / 2, part == CircuitPart.Ground ? h * 0.6 : h / 2, 0, "")], [], new StrokeStyle(0, 1.3), size: w * 0.42);
        BoardCanvas.DrawCircuit(context, circuit, brush);
    }
}

/// <summary>Miniatura de uma opção da ferramenta Química.</summary>
public sealed class ChemistryIcon : Control
{
    public ChemistryChoice Choice { get; init; }

    public override void Render(DrawingContext context)
    {
        IBrush brush = this.TryFindResource("Text.Primary", ActualThemeVariant, out object? value) && value is IBrush themed ? themed : Brushes.Gray;
        double w = Bounds.Width, h = Bounds.Height;
        var empty = new MoleculeItem(ItemId.New(), [], [], new StrokeStyle(0, 1.2), bondLength: w * 0.8);
        MoleculeItem? molecule = Choice switch
        {
            ChemistryChoice.SingleBond => empty.AddBond(null, (w * 0.15, h * 0.7), 30),
            ChemistryChoice.DoubleBond => empty.AddBond(null, (w * 0.15, h * 0.7), 30, order: 2),
            ChemistryChoice.TripleBond => empty.AddBond(null, (w * 0.15, h * 0.7), 30, order: 3),
            _ => null,
        };
        if (Choice is ChemistryChoice.Benzene or ChemistryChoice.Cyclohexane or ChemistryChoice.Cyclopentane)
        {
            molecule = new MoleculeItem(ItemId.New(), [], [], new StrokeStyle(0, 1.2), bondLength: w * 0.36).AddRing(
                Choice == ChemistryChoice.Benzene ? RingKind.Benzene : Choice == ChemistryChoice.Cyclohexane ? RingKind.Cyclohexane : RingKind.Cyclopentane, w / 2, h / 2);
        }

        if (molecule is not null)
        {
            BoardCanvas.DrawMolecule(context, molecule, brush);
            return;
        }

        string text = Choice switch
        {
            ChemistryChoice.Carbon => "C",
            ChemistryChoice.Oxygen => "O",
            ChemistryChoice.Nitrogen => "N",
            ChemistryChoice.Sulfur => "S",
            ChemistryChoice.Chlorine => "Cl",
            ChemistryChoice.Bromine => "Br",
            ChemistryChoice.Hydrogen => "H",
            ChemistryChoice.Plus => "+",
            _ => "−",
        };
        FormattedText label = AvaloniaGlyphMeasurer.Format(text, 15, MGR.Rendering.GlyphStyle.Upright, brush);
        context.DrawText(label, new Point((w - label.Width) / 2, (h - label.Height) / 2));
    }
}
