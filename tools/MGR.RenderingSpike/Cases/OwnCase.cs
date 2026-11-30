using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using MGR.App.Board;
using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Rendering;

using SkiaSharp;

namespace MGR.RenderingSpike;

internal static class BackendCase
{
    private const double FontSize = 48;
    private static readonly Point Origin = new(24, 95);

    internal static void Run(string output)
    {
        SymbolNode variable = Symbol("x", SymbolRole.Identifier);
        SymbolNode exponent = Digit("2");
        var power = new ScriptNode(variable, exponent, null);
        var layoutEngine = new MathLayoutEngine(new AvaloniaGlyphMeasurer());
        MathLayout powerLayout = layoutEngine.Layout(power, FontSize);
        using SKBitmap powerImage = Save(powerLayout, output, "proprio-potencia.png");

        PlacedGlyph x = powerLayout.Glyphs.Single(glyph => glyph.Text == "x");
        PlacedGlyph two = powerLayout.Glyphs.Single(glyph => glyph.Text == "2");
        Point exponentPoint = Program.FindInk(powerImage, BoundsOf(two));
        Point basePoint = Program.FindInk(powerImage, BoundsOf(x));
        Program.Check(Hit(powerLayout, exponentPoint).SourceStrokes.SequenceEqual(exponent.Strokes), "O ponto deveria selecionar o traço do expoente.");
        Program.Check(Hit(powerLayout, basePoint).SourceStrokes.SequenceEqual(variable.Strokes), "O ponto deveria selecionar o traço da base.");
        Console.WriteLine($"Layout próprio: ({exponentPoint}) → expoente 2; ({basePoint}) → base x.");

        var chemistry = new RowNode([
            WithSubscript("N", "2"), Symbol("+", SymbolRole.Operator), Digit("3"), WithSubscript("H", "2"),
            Symbol("⇌", SymbolRole.Arrow), Digit("2"), Symbol("N", SymbolRole.Other), WithSubscript("H", "3"),
        ]);
        MathLayout chemistryLayout = layoutEngine.Layout(chemistry, FontSize);
        using SKBitmap chemistryImage = Save(chemistryLayout, output, "proprio-reacao.png");
        _ = Program.FindInk(chemistryImage, BoundsOf(chemistryLayout.Glyphs.Single(glyph => glyph.Text == "⇌")));

        // O estilo da prova entra na medição e no desenho, usando a mesma árvore.
        var scriptMeasurer = new ScriptGlyphMeasurer();
        MathLayout scriptLayout = new MathLayoutEngine(scriptMeasurer).Layout(power, FontSize);
        using SKBitmap scriptImage = Save(scriptLayout, output, "proprio-cursivo.png", scriptMeasurer);
        Program.Check(power.Base == variable && variable.Value == "x" &&
            scriptLayout.Glyphs[0].Text == "x" && scriptLayout.Glyphs[0].SourceStrokes.SequenceEqual(variable.Strokes),
            "A troca de aparência deve preservar x e seus traços.");
        Program.Check(!powerImage.Pixels.SequenceEqual(scriptImage.Pixels), "A troca deve alterar a aparência.");
        Console.WriteLine("Layout próprio: Segoe Script aplicado na exibição; árvore e traços preservados.");

        // Exercita a mesma API Skia do caso candidato com as dependências já instaladas.
        using SKBitmap leaseImage = Program.Capture(new SkiaCanvasControl(canvas =>
        {
            using var paint = new SKPaint { Color = SKColors.Black };
            canvas.DrawRect(24, 24, 12, 12, paint);
        }), null);
        _ = Program.FindInk(leaseImage, new Rect(24, 24, 12, 12));
        Console.WriteLine("Superfície Skia do Avalonia: operação de desenho e captura confirmadas.");
    }

    private static Rect BoundsOf(PlacedGlyph glyph) =>
        new(Origin.X + glyph.X, Origin.Y + glyph.Top, glyph.Metrics.Width, glyph.Bottom - glyph.Top);

    private static PlacedGlyph Hit(MathLayout layout, Point point) =>
        layout.Glyphs.Single(glyph => BoundsOf(glyph).Contains(point));

    private static SKBitmap Save(MathLayout layout, string output, string name, ScriptGlyphMeasurer? script = null) =>
        Program.Capture(new FormulaControl(layout, script), Path.Combine(output, name));

    private static ScriptNode WithSubscript(string element, string number) => new(Symbol(element, SymbolRole.Other), null, Digit(number));

    private static SymbolNode Digit(string value) => Symbol(value, SymbolRole.Digit);

    private static SymbolNode Symbol(string value, SymbolRole role) => new(value, role, [StrokeId.New()]);

    private sealed class FormulaControl(MathLayout layout, ScriptGlyphMeasurer? script) : Control
    {
        public override void Render(DrawingContext context)
        {
            foreach (PlacedGlyph glyph in layout.Glyphs)
            {
                FormattedText text = script?.Format(glyph.Text, glyph.FontSize, glyph.Style)
                    ?? AvaloniaGlyphMeasurer.Format(glyph.Text, glyph.FontSize, glyph.Style, Brushes.Black);
                context.DrawText(text, new Point(Origin.X + glyph.X, Origin.Y + glyph.BaselineY - text.Baseline));
            }
        }
    }

    private sealed class ScriptGlyphMeasurer : IGlyphMeasurer
    {
        private readonly AvaloniaGlyphMeasurer _default = new();
        private readonly Typeface _script = new(new FontFamily("Segoe Script"));

        internal ScriptGlyphMeasurer()
        {
            Program.Check(FontManager.Current.TryGetGlyphTypeface(_script, out GlyphTypeface? font) && font.FamilyName == "Segoe Script",
                "A amostra cursiva do layout próprio usa a fonte Segoe Script do Windows.");
        }

        internal FormattedText Format(string text, double size, GlyphStyle style) => style == GlyphStyle.Italic
            ? new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _script, size, Brushes.Black)
            : AvaloniaGlyphMeasurer.Format(text, size, style, Brushes.Black);

        public GlyphExtent Measure(string text, double fontSize, GlyphStyle style)
        {
            GlyphExtent metrics = _default.Measure(text, fontSize, style);
            return metrics with { Width = Format(text, fontSize, style).WidthIncludingTrailingWhitespace };
        }
    }
}