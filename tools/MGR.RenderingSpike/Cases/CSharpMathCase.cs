using Avalonia;

using CSharpMath.Atom;
using CSharpMath.Display;
using CSharpMath.Display.Displays;
using CSharpMath.Display.FrontEnd;
using CSharpMath.Rendering.BackEnd;
using CSharpMath.Rendering.FrontEnd;

using SkiaSharp;

namespace MGR.RenderingSpike;

internal static class CSharpMathCase
{
    private const string Power = @"x^{2}";
    private const string Chemistry = @"N_{2}+3H_{2}\rightleftharpoons 2NH_{3}";

    internal static void Run<TCanvas, TColor>(string output, string name, MathPainter<TCanvas, TColor> painter,
        Action<string> setInput, Func<string, SKBitmap> capture)
    {
        painter.FontSize = 48;
        painter.DisplayErrorInline = false;

        setInput(Power);
        MathList source = RequireLayout(painter);
        string sourceLatex = LaTeXParser.MathListToLaTeX(source).ToString();
        using SKBitmap powerImage = capture(System.IO.Path.Combine(output, $"{name}-potencia.png"));
        CheckExponent(painter.Display, source, powerImage);

        setInput(Chemistry);
        MathList reaction = RequireLayout(painter);
        Program.Check(reaction.Any(atom => atom.Nucleus == "⇌"), "O parser deve produzir o átomo da seta de equilíbrio.");
        using SKBitmap reactionImage = capture(System.IO.Path.Combine(output, $"{name}-reacao.png"));

        // A cópia de exibição é a única árvore que recebe o atributo tipográfico.
        MathList styled = source.Clone(false);
        styled.Atoms[0].FontStyle = FontStyle.Caligraphic;
        painter.Content = styled;
        _ = RequireLayout(painter);

        const int scriptX = 0x1D4CD;
        Glyph drawnX = BaseLine(painter.Display).Runs.Single().Run.Glyphs.Single();
        bool hasScriptX = drawnX.Info.GlyphIndex != 0 && drawnX.Typeface.GetGlyphIndex(scriptX) == drawnX.Info.GlyphIndex;
        if (!hasScriptX)
        {
            Console.WriteLine("A combinação de estilo e fonte não produziu o x cursivo. Testando o estilo romano.");
            styled.Atoms[0].FontStyle = FontStyle.Roman;
            painter.Content = styled;
            _ = RequireLayout(painter);
        }

        string styleName = hasScriptX ? "cursivo" : "romano";
        using SKBitmap scriptImage = capture(System.IO.Path.Combine(output, $"{name}-{styleName}.png"));
        Glyph renderedX = BaseLine(painter.Display).Runs.Single().Run.Glyphs.Single();
        int expectedCodepoint = hasScriptX ? scriptX : 'x';
        Program.Check(renderedX.Info.GlyphIndex != 0 &&
            renderedX.Typeface.GetGlyphIndex(expectedCodepoint) == renderedX.Info.GlyphIndex,
            "O glifo do x desenhado deve corresponder ao estilo escolhido.");
        Program.Check(source.Atoms[0].Nucleus == "x" && styled.Atoms[0].Nucleus == "x" &&
            source.Atoms[0].FontStyle != styled.Atoms[0].FontStyle &&
            LaTeXParser.MathListToLaTeX(source).ToString() == sourceLatex,
            "A fonte da expressão e o núcleo x devem ser preservados.");
        Program.Check(!powerImage.Pixels.SequenceEqual(scriptImage.Pixels), "A troca de estilo deve alterar os pixels.");
        Console.WriteLine($"LaTeX original: {sourceLatex}; serialização da cópia visual: {painter.LaTeX}");

        var assembly = typeof(Fonts).Assembly;
        foreach (string nameInAssembly in assembly.GetManifestResourceNames())
        {
            using Stream? resource = assembly.GetManifestResourceStream(nameInAssembly);
            Console.WriteLine($"Recurso em {assembly.GetName().Name}: {nameInAssembly} ({resource?.Length} bytes)");
        }
    }

    private static MathList RequireLayout<TCanvas, TColor>(MathPainter<TCanvas, TColor> painter)
    {
        if (painter.ErrorMessage is { Length: > 0 } || painter.Content is not { } content)
        {
            throw new InvalidOperationException(painter.ErrorMessage ?? "O parser não produziu conteúdo.");
        }

        Program.Check(painter.Measure().Width > 0, "O layout precisa ter largura positiva.");
        return content;
    }

    private static void CheckExponent(IDisplay<Fonts, Glyph>? display, MathList source, SKBitmap image)
    {
        var root = display as ListDisplay<Fonts, Glyph>
            ?? throw new InvalidOperationException("A potência deveria produzir uma lista de exibição.");
        ListDisplay<Fonts, Glyph> script = root.Displays.OfType<ListDisplay<Fonts, Glyph>>()
            .Single(child => child.LinePosition == LinePosition.Superscript);
        TextLineDisplay<Fonts, Glyph> baseLine = BaseLine(root);
        TextLineDisplay<Fonts, Glyph> scriptLine = script.Displays.OfType<TextLineDisplay<Fonts, Glyph>>().Single();
        Rect baseBounds = BoundsOf(baseLine, root.Position.X, root.Position.Y);
        Rect scriptBounds = BoundsOf(scriptLine, root.Position.X + script.Position.X, root.Position.Y + script.Position.Y);

        Point overTwo = Program.FindInk(image, scriptBounds);
        Point overX = Program.FindInk(image, baseBounds);
        Program.Check(scriptBounds.Contains(overTwo) && !baseBounds.Contains(overTwo) &&
            script.IndexInParent == 0 && scriptLine.Range.Location == 0 &&
            source.Atoms[script.IndexInParent].Superscript.Atoms[scriptLine.Range.Location].Nucleus == "2",
            "O ponto na tinta do expoente deve resolver para o átomo 2.");
        Program.Check(baseBounds.Contains(overX) && !scriptBounds.Contains(overX) &&
            source.Atoms[baseLine.Range.Location].Nucleus == "x", "O segundo ponto deve resolver para a base x.");
        Console.WriteLine($"({overTwo}) → expoente 2; ({overX}) → base x.");
    }

    private static TextLineDisplay<Fonts, Glyph> BaseLine(IDisplay<Fonts, Glyph>? display) =>
        display is ListDisplay<Fonts, Glyph> root
            ? root.Displays.OfType<TextLineDisplay<Fonts, Glyph>>().Single()
            : throw new InvalidOperationException("A potência deveria produzir uma linha de base.");

    private static Rect BoundsOf(TextLineDisplay<Fonts, Glyph> line, float parentX, float parentY)
    {
        TextRunDisplay<Fonts, Glyph> textRun = line.Runs.Single();
        var run = textRun.Run;
        var bounds = GlyphBoundsProvider.Instance.GetBoundingRectsForGlyphs(run.Font, run.Glyphs, 1).Single();
        // A origem dos displays usa Y para cima. A captura do Avalonia usa Y para baixo.
        return new Rect(parentX + line.Position.X + textRun.Position.X + bounds.Left,
            -(parentY + line.Position.Y + textRun.Position.Y + bounds.Bottom), bounds.Width, bounds.Height);
    }
}