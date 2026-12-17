using System.Collections.Immutable;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Recognition.Profile;

/// <summary>Altura de uma letra corrigida em relação aos algarismos e maiúsculas da mesma linha.</summary>
public sealed record CaseExample(char Letter, bool Upper, double Ratio, DateTimeOffset CreatedAt);

/// <summary>
/// Tamanho que separa a maiúscula da minúscula na letra da pessoa (P10). "c" e "C" têm o mesmo desenho: corrigir
/// "v" para "V" ensina a altura, não o formato. Guardar o desenho como "V" faria todo "v" seguinte virar "V".
/// </summary>
public static class CaseSizes
{
    /// <summary>
    /// Limiar geral, em relação à altura dos algarismos e maiúsculas da linha. Nas 40 pessoas "trn" da UJI, qualquer
    /// valor entre 0,78 e 0,88 acerta perto de 74%; um exemplo pessoal de cada caixa leva a cerca de 78%.
    /// </summary>
    public const double General = 0.86;

    /// <summary>
    /// No "p", a caixa não sai da altura, e sim de quanto a letra desce: 1 termina na linha de base; cada décimo a menos
    /// é um décimo de algarismo abaixo dela. Até este valor é minúscula (UJI, "trn": 99% de acerto).
    /// </summary>
    public const double GeneralRise = 0.75;

    /// <summary>Medida de descida usada no "p" (ver <see cref="GeneralRise"/>).</summary>
    public static double Rise(double bottom, double baseline, double digit) => Math.Max(0.1, 1 - ((bottom - baseline) / Math.Max(digit, 1e-9)));

    private const string Letters = "ckpsuvwz";

    /// <summary>A letra tem o mesmo desenho nas duas caixas.</summary>
    public static bool IsSameShape(char letter) => Letters.Contains(char.ToLowerInvariant(letter));

    /// <summary>As duas leituras são a mesma letra de mesmo desenho em caixas diferentes ("v" e "V").</summary>
    public static bool IsCaseOnly(string from, string to) =>
        from is { Length: 1 } && to is { Length: 1 } && from != to
        && char.ToLowerInvariant(from[0]) == char.ToLowerInvariant(to[0]) && Letters.Contains(char.ToLowerInvariant(to[0]));

    /// <summary>Limiar de cada letra que a pessoa já corrigiu; as outras ficam com o geral.</summary>
    public static ImmutableDictionary<char, double> Thresholds(IEnumerable<CaseExample> examples)
    {
        ArgumentNullException.ThrowIfNull(examples);
        var result = ImmutableDictionary.CreateBuilder<char, double>();
        foreach (IGrouping<char, CaseExample> letter in examples.GroupBy(e => e.Letter))
        {
            double? upper = Median(letter.Where(e => e.Upper)), lower = Median(letter.Where(e => !e.Upper));
            double general = letter.Key == 'p' ? GeneralRise : General;
            result[letter.Key] = (upper, lower) switch
            {
                // Os dois lados: meio do caminho entre eles, meio a meio com o geral, sem passar dos próprios exemplos.
                ({ } u, { } l) when u > l => Math.Clamp(Math.Sqrt(Math.Sqrt(u * l) * general), l + (0.1 * (u - l)), u - (0.1 * (u - l))),
                // Um lado só: o limiar anda o bastante para a correção valer da próxima vez.
                ({ } u, null) => Math.Min(general, 0.95 * u),
                (null, { } l) => Math.Max(general, 1.05 * l),
                _ => general,
            };
        }

        return result.ToImmutable();
    }

    /// <summary>
    /// Altura do símbolo dividida pela mediana dos algarismos e maiúsculas da sua linha (sem expoentes nem índices), ou,
    /// no "p", quanto ele desce da linha (<see cref="Rise"/>). Nulo se a linha não tem referência.
    /// </summary>
    public static double? Measure(BoardDocument document, MathNode root, IReadOnlyCollection<StrokeId> strokes)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(strokes);
        SymbolNode? self = Rows(root).SelectMany(r => r).FirstOrDefault(s => s.Strokes.Length == strokes.Count && s.Strokes.All(strokes.Contains));
        return self is null ? null : Measure(root, self, node => node.Strokes.Length == 0 ? null
            : node.Strokes.Select(document.FindStroke).OfType<Stroke>().Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds)));
    }

    /// <summary>A mesma medida com a caixa de cada símbolo dada por fora (na calibração, pelo alinhamento).</summary>
    public static double? Measure(MathNode root, SymbolNode self, Func<SymbolNode, Bounds?> box)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(self);
        ArgumentNullException.ThrowIfNull(box);
        if (box(self) is not { } own || Rows(root).FirstOrDefault(r => r.Any(s => ReferenceEquals(s, self))) is not { } row)
        {
            return null;
        }

        Bounds[] tall =
        [
            .. row.Where(s => !ReferenceEquals(s, self) && s.Value is [var c] && (char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c) || "bdhlt".Contains(c)))
                .Select(box).OfType<Bounds>().Where(b => b.Height > 0),
        ];
        if (tall.Length == 0)
        {
            return null;
        }

        double height = Middle(tall.Select(b => b.Height));
        return self.Value is "p" or "P" ? Rise(own.Bottom, Middle(tall.Select(b => b.Bottom)), height) : own.Height / height;
    }

    /// <summary>Símbolos de cada linha da árvore, sem os que estão em expoentes e índices (que formam a sua própria).</summary>
    private static IEnumerable<SymbolNode[]> Rows(MathNode node)
    {
        var line = new List<SymbolNode>();
        var inner = new List<MathNode>();
        foreach (MathNode child in node is RowNode row ? row.Children : [node])
        {
            switch (child)
            {
                case SymbolNode symbol:
                    line.Add(symbol);
                    break;
                case ScriptNode script:
                    if (script.Base is SymbolNode carrier)
                    {
                        line.Add(carrier);
                    }
                    else
                    {
                        inner.Add(script.Base);
                    }

                    inner.AddRange(new[] { script.Superscript, script.Subscript }.OfType<MathNode>());
                    break;
                case FractionNode fraction:
                    inner.AddRange([fraction.Numerator, fraction.Denominator]);
                    break;
                case RootNode radical:
                    inner.Add(radical.Radicand);
                    break;
            }
        }

        yield return [.. line];
        foreach (SymbolNode[] other in inner.SelectMany(Rows))
        {
            yield return other;
        }
    }

    private static double Middle(IEnumerable<double> values)
    {
        double[] sorted = [.. values.Order()];
        return sorted[sorted.Length / 2];
    }

    private static double? Median(IEnumerable<CaseExample> examples)
    {
        double[] values = [.. examples.Select(e => e.Ratio).Order()];
        return values.Length == 0 ? null : values[values.Length / 2];
    }
}
