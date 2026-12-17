using System.Collections.Immutable;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Evaluation;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Profile;

/// <summary>
/// "Minha caligrafia" por fórmulas (P1): a pessoa copia fórmulas curtas e, como o texto é conhecido, o app descobre os
/// traços de cada símbolo (<see cref="FormulaAlignment"/>) e aprende de uma vez o desenho e o tamanho de maiúsculas e
/// minúsculas.
/// </summary>
public static class Calibration
{
    /// <summary>Fórmulas para copiar, dos símbolos mais usados para os menos: quem parar no meio já sai ganhando.</summary>
    public static ImmutableArray<string> Formulas { get; } =
    [
        @"3x+8=20",
        @"y=ax^{2}+bx+c",
        @"f(t)=5t−6",
        @"\frac{4z+1}{7}",
        @"v=v_{0}+a·t",
        @"V=\frac{S·h}{9}",
        @"F=m·g",
        @"E=\frac{k·Q·q}{d^{2}}",
        @"P=U·i",
        @"2H_{2}+N_{2}→C",
        @"s=\frac{Δs}{Δt}",
        @"(n−r)·p=u",
        @"ρ=\frac{M}{W}",
        @"e·w<K·Z",
        @"2π·R=λ",
        @"A+B=D·T",
    ];

    /// <summary>Confiança mínima do alinhamento para um símbolo virar exemplo.</summary>
    private const double MinConfidence = 0.2;

    /// <summary>Exemplos ensinados de cada símbolo a partir dos quais a calibração não acrescenta mais.</summary>
    public const int MaxSamplesPerShape = 5;

    /// <summary>
    /// Perfil com o que a fórmula copiada ensina, ou nulo se os traços não correspondem a ela (sobrou ou faltou
    /// alguma coisa). <paramref name="entryFor"/> dá a entrada de "Minha caligrafia" de cada símbolo, ou nulo.
    /// </summary>
    public static (HandwritingProfile Profile, FormulaAlignmentResult Alignment)? Learn(
        HandwritingProfile profile, MathNode formula, IReadOnlyList<Stroke> strokes, ISymbolClassifier classifier, Func<string, string?> entryFor) =>
        FormulaAlignment.Align(formula, strokes, classifier) is { } alignment ? (Absorb(profile, formula, alignment, entryFor), alignment) : null;

    /// <summary>
    /// Soma ao perfil o desenho de cada símbolo alinhado e o tamanho das letras que só mudam de caixa pela altura. O
    /// agrupamento não entra: simulado com 8 pessoas da UJI, aprendê-lo da cópia piorou um pouco a leitura.
    /// </summary>
    public static HandwritingProfile Absorb(HandwritingProfile profile, MathNode formula, FormulaAlignmentResult alignment, Func<string, string?> entryFor)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(alignment);
        ArgumentNullException.ThrowIfNull(entryFor);
        var boxes = new Dictionary<SymbolNode, Bounds>(ReferenceEqualityComparer.Instance);
        foreach (AlignedFormulaSymbol symbol in alignment.Symbols)
        {
            boxes[symbol.Expected] = symbol.Strokes.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
        }

        foreach (AlignedFormulaSymbol symbol in alignment.Symbols.Where(s => s.Confidence >= MinConfidence))
        {
            string value = symbol.Expected.Value;
            // "V" e "v" têm o mesmo desenho: o exemplo vale para os dois, e o tamanho separa.
            string shape = value is [var c] && CaseSizes.IsSameShape(c) ? char.ToLowerInvariant(c).ToString() : value;
            if (value != "·" && entryFor(shape) is { } entry && NeuralShapeClassifier.LabelOf(entry) == shape && profile.CountFor(entry) < MaxSamplesPerShape)
            {
                profile = profile.Add(PersonalSample.Create(entry, symbol.Strokes.OrderBy(s => s.StartTimeMs).Select(s => s.Points.AsEnumerable())));
            }

            if (value is [var letter] && CaseSizes.IsSameShape(letter)
                && CaseSizes.Measure(formula, symbol.Expected, n => boxes.TryGetValue(n, out Bounds b) ? b : null) is { } ratio)
            {
                profile = profile.AddCase(letter, char.IsAsciiLetterUpper(letter), ratio);
            }
        }

        return profile;
    }

    /// <summary>Uma fórmula copiada, com os traços de cada símbolo já encontrados.</summary>
    public sealed record Copy(MathNode Formula, ImmutableArray<Stroke> Strokes, FormulaAlignmentResult Alignment);

    /// <summary>
    /// Autoteste (P24): lê cada fórmula copiada com o perfil atual e com o que as outras cópias ensinariam (nunca ela
    /// mesma). Devolve quantos símbolos saem certos em cada caso.
    /// </summary>
    public static (int Before, int After, int Total) Check(
        HandwritingProfile current, IReadOnlyList<Copy> copies, NeuralShapeClassifier model, Func<string, string?> entryFor)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(copies);
        ArgumentNullException.ThrowIfNull(model);
        ExpressionRecognizer before = Recognizer(model, current);
        (int right, int better, int total) = (0, 0, 0);
        foreach (Copy copy in copies)
        {
            HandwritingProfile others = copies.Where(o => !ReferenceEquals(o, copy))
                .Aggregate(current, (p, o) => Absorb(p, o.Formula, o.Alignment, entryFor));
            right += Right(before, copy);
            better += Right(Recognizer(model, others), copy);
            total += copy.Alignment.Symbols.Length;
        }

        return (right, better, total);
    }

    private static ExpressionRecognizer Recognizer(NeuralShapeClassifier model, HandwritingProfile profile) =>
        new(model.WithProfile(profile), RecognitionOptions.Default with { UppercaseThresholds = CaseSizes.Thresholds(profile.Cases), PersonalPairs = profile.Pairs });

    private static int Right(ExpressionRecognizer recognizer, Copy copy)
    {
        var document = new BoardDocument();
        foreach (Stroke stroke in copy.Strokes)
        {
            DocumentCommands.AddStroke(stroke).Apply(document);
        }

        Dictionary<string, string> read = recognizer.Recognize(RegionSnapshot.Capture(document, new Bounds(-1e7, -1e7, 1e7, 1e7))).Expressions
            .SelectMany(e => RecognitionEvaluator.Leaves(e.Root)).Where(l => l.Strokes.Length > 0)
            .GroupBy(l => Key(l.Strokes)).ToDictionary(g => g.Key, g => g.First().Value);
        return copy.Alignment.Symbols.Count(s => read.TryGetValue(Key(s.Strokes.Select(x => x.Id)), out string? value) && value == s.Expected.Value);
    }

    private static string Key(IEnumerable<StrokeId> strokes) => string.Join(',', strokes.Select(s => s.Value).Order());
}
