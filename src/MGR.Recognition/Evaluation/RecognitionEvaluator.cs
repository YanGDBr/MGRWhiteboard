using System.Collections.Immutable;
using System.Globalization;
using System.Text;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Recognition.Evaluation;

/// <summary>Métricas de reconhecimento sobre um conjunto de amostras.</summary>
public sealed record EvaluationReport(
    int Samples,
    int AnnotatedSymbols,
    int ConvertedSymbols,
    int CorrectSymbols,
    int Expressions,
    int CorrectStructures,
    int Scribbles,
    int ScribblesKeptAsInk,
    ImmutableArray<string> Failures)
{
    /// <summary>Entre os símbolos convertidos automaticamente, quantos têm leitura e traços corretos.</summary>
    public double Precision => ConvertedSymbols == 0 ? 1 : CorrectSymbols / (double)ConvertedSymbols;

    /// <summary>Entre os símbolos suportados anotados, quantos foram convertidos corretamente.</summary>
    public double Coverage => AnnotatedSymbols == 0 ? 0 : CorrectSymbols / (double)AnnotatedSymbols;

    /// <summary>Entre as amostras, quantas viraram exatamente a árvore esperada.</summary>
    public double StructureAccuracy => Expressions == 0 ? 0 : CorrectStructures / (double)Expressions;

    /// <summary>Entre os rabiscos anotados, quantos ficaram como manuscrito.</summary>
    public double ScribbleRejection => Scribbles == 0 ? 1 : ScribblesKeptAsInk / (double)Scribbles;

    public override string ToString()
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Amostras: {Samples}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Precisão por símbolo: {Precision:P1} ({CorrectSymbols}/{ConvertedSymbols})");
        text.AppendLine(CultureInfo.InvariantCulture, $"Cobertura: {Coverage:P1} ({CorrectSymbols}/{AnnotatedSymbols})");
        text.AppendLine(CultureInfo.InvariantCulture, $"Estrutura correta: {StructureAccuracy:P1} ({CorrectStructures}/{Expressions})");
        text.AppendLine(CultureInfo.InvariantCulture, $"Rabiscos mantidos manuscritos: {ScribbleRejection:P1} ({ScribblesKeptAsInk}/{Scribbles})");
        return text.ToString();
    }
}

/// <summary>
/// Reproduz amostras gravadas no reconhecedor e compara com as anotações. Um símbolo convertido só
/// conta como correto se o significado e o conjunto exato de traços batem com a anotação.
/// </summary>
public static class RecognitionEvaluator
{
    private static readonly Bounds Everything = new(-1e7, -1e7, 1e7, 1e7);

    public static EvaluationReport Evaluate(IEnumerable<InkSample> samples, ExpressionRecognizer recognizer)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(recognizer);

        int count = 0, annotated = 0, converted = 0, correct = 0, expressions = 0, structures = 0, scribbles = 0, kept = 0;
        var failures = new List<string>();

        foreach (InkSample sample in samples)
        {
            count++;
            var ids = sample.Strokes.ToDictionary(s => s.Id, _ => StrokeId.New());
            var document = new BoardDocument();
            var history = new CommandHistory(document);
            foreach (SampleStroke stroke in sample.Strokes)
            {
                history.Execute(DocumentCommands.AddStroke(new Stroke(ids[stroke.Id], stroke.Points, StrokeStyle.Default, StrokeKind.Formula)));
            }

            RegionRecognition result = recognizer.Recognize(RegionSnapshot.Capture(document, Everything));
            List<SymbolNode> convertedSymbols =
            [
                .. result.Expressions.Where(e => e.Status == ExpressionStatus.Confident).SelectMany(e => Leaves(e.Root)),
            ];

            var truth = sample.Symbols.ToDictionary(
                s => Key(s.StrokeIds.Select(id => ids[id])),
                s => s);
            annotated += sample.Symbols.Count(s => !s.IsScribble);
            converted += convertedSymbols.Count;
            foreach (SymbolNode symbol in convertedSymbols)
            {
                if (truth.TryGetValue(Key(symbol.Strokes), out SampleSymbol? expected) && ExpectedSymbols.Normalize(expected.Label) == symbol.Value)
                {
                    correct++;
                }
                else
                {
                    failures.Add($"{sample.Writer} \"{sample.Expected}\": convertido \"{symbol.Value}\" ({symbol.Strokes.Length} traços) — esperado \"{expected?.Label ?? "outro agrupamento"}\"");
                }
            }

            HashSet<StrokeId> convertedStrokes = [.. convertedSymbols.SelectMany(s => s.Strokes)];
            foreach (SampleSymbol scribble in sample.Symbols.Where(s => s.IsScribble))
            {
                scribbles++;
                if (!scribble.StrokeIds.Any(id => convertedStrokes.Contains(ids[id])))
                {
                    kept++;
                }
            }

            if (!string.IsNullOrEmpty(sample.Expected))
            {
                expressions++;
                string recognized = string.Join(" ", result.Expressions.Where(e => e.Status == ExpressionStatus.Confident).Select(e => MathText.Format(e.Root)));
                if (recognized == sample.Expected)
                {
                    structures++;
                }
                else
                {
                    failures.Add($"{sample.Writer} \"{sample.Expected}\": estrutura \"{recognized}\"");
                }
            }
        }

        return new EvaluationReport(count, annotated, converted, correct, expressions, structures, scribbles, kept, [.. failures]);
    }

    private static string Key(IEnumerable<StrokeId> strokes) =>
        string.Join(',', strokes.Select(s => s.Value.ToString("N")).Order(StringComparer.Ordinal));

    private static string Opening(MatrixDelimiter delimiter) => delimiter switch
    {
        MatrixDelimiter.Parentheses => "(",
        MatrixDelimiter.Brackets => "[",
        MatrixDelimiter.Bars => "|",
        _ => string.Empty,
    };

    private static string Closing(MatrixDelimiter delimiter) => delimiter switch
    {
        MatrixDelimiter.Parentheses => ")",
        MatrixDelimiter.Brackets => "]",
        MatrixDelimiter.Bars => "|",
        _ => string.Empty,
    };

    /// <summary>Símbolos da árvore com os traços de cada um, inclusive barras, sinais de raiz, acentos e delimitadores.</summary>
    public static IEnumerable<SymbolNode> Leaves(MathNode node) => node switch
    {
        SymbolNode symbol => [symbol],
        RowNode row => row.Children.SelectMany(Leaves),
        ScriptNode script => Leaves(script.Base)
            .Concat(script.Superscript is null ? [] : Leaves(script.Superscript))
            .Concat(script.Subscript is null ? [] : Leaves(script.Subscript)),
        SystemNode system => system.Lines.SelectMany(Leaves),
        BinomialNode binomial => new[] { new SymbolNode("(", SymbolRole.Other, binomial.LeftStrokes) }
            .Concat(Leaves(binomial.Top)).Concat(Leaves(binomial.Bottom))
            .Append(new SymbolNode(")", SymbolRole.Other, binomial.RightStrokes)),
        // Os delimitadores contam como os símbolos que eles são: "[" e "]", "(" e ")" ou duas barras.
        MatrixNode matrix => new[] { new SymbolNode(Opening(matrix.Delimiter), SymbolRole.Other, matrix.LeftStrokes) }
            .Concat(matrix.Rows.SelectMany(r => r.SelectMany(Leaves)))
            .Append(new SymbolNode(Closing(matrix.Delimiter), SymbolRole.Other, matrix.RightStrokes))
            .Where(s => s.Value.Length > 0),
        PrescriptNode prescript => (prescript.Superscript is null ? [] : Leaves(prescript.Superscript))
            .Concat(prescript.Subscript is null ? [] : Leaves(prescript.Subscript))
            .Concat(Leaves(prescript.Base)),
        StackNode stack => Leaves(stack.Base)
            .Concat(stack.Over is null ? [] : Leaves(stack.Over))
            .Concat(stack.Under is null ? [] : Leaves(stack.Under)),
        // A seta do vetor conta como "→" e a barra de cima como "−", como o gravador anota os traços soltos.
        AccentNode accent => Leaves(accent.Base)
            .Append(new SymbolNode(accent.Kind switch { AccentKind.Arrow => "→", AccentKind.Arc => "⌒", _ => "−" }, SymbolRole.Other, accent.AccentStrokes)),
        // O sinal da raiz conta como o símbolo "√".
        RootNode root => new[] { new SymbolNode("√", SymbolRole.Operator, root.RadicalStrokes) }
            .Concat(root.Index is null ? [] : Leaves(root.Index))
            .Concat(Leaves(root.Radicand)),
        // A barra conta como "−", como o gravador a anota.
        FractionNode fraction => Leaves(fraction.Numerator)
            .Append(new SymbolNode("−", SymbolRole.Operator, fraction.BarStrokes))
            .Concat(Leaves(fraction.Denominator)),
        _ => [],
    };
}
