using System.Collections.Immutable;

namespace MGR.Recognition.Evaluation;

/// <summary>
/// Símbolos que uma estrutura esperada em texto linear contém (ex.: <c>x^{2}+2x=3</c> →
/// x, 2, +, 2, x, =, 3). Cada <c>\frac</c> conta uma barra, anotada como "−". Serve para conferir,
/// antes de salvar, se os rótulos de uma amostra batem com o que a pessoa devia escrever.
/// </summary>
public static class ExpectedSymbols
{
    private const string FractionCommand = @"\frac";

    public static ImmutableArray<string> From(string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var symbols = ImmutableArray.CreateBuilder<string>();
        for (int i = 0; i < expected.Length; i++)
        {
            if (expected.AsSpan(i).StartsWith(FractionCommand, StringComparison.Ordinal))
            {
                symbols.Add("−");
                i += FractionCommand.Length - 1;
                continue;
            }

            char c = expected[i];
            if (c is '{' or '}' or '^' or '_' || char.IsWhiteSpace(c))
            {
                continue;
            }

            symbols.Add(Normalize(c.ToString()));
        }

        return symbols.ToImmutable();
    }

    /// <summary>
    /// Diferença entre os rótulos anotados e os símbolos esperados (rabiscos "?" ignorados).
    /// Vazia quando batem como multiconjunto.
    /// </summary>
    public static (ImmutableArray<string> Missing, ImmutableArray<string> Extra) Compare(string expected, IEnumerable<string> labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var remaining = From(expected).GroupBy(s => s).ToDictionary(g => g.Key, g => g.Count());
        var extra = ImmutableArray.CreateBuilder<string>();
        foreach (string label in labels.Where(l => l != SampleSymbol.ScribbleLabel))
        {
            string normalized = Normalize(label);
            if (remaining.TryGetValue(normalized, out int count) && count > 0)
            {
                remaining[normalized] = count - 1;
            }
            else
            {
                extra.Add(normalized);
            }
        }

        ImmutableArray<string> missing = [.. remaining.SelectMany(kv => Enumerable.Repeat(kv.Key, kv.Value))];
        return (missing, extra.ToImmutable());
    }

    /// <summary>Rótulo anotado na forma que o app produz: o hífen digitado ("-") é o sinal de menos ("−").</summary>
    public static string Normalize(string label) => label == "-" ? "−" : label;
}
