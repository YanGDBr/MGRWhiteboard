using System.Collections.Frozen;

using MGR.Core.Expressions;

namespace MGR.Recognition.Layout;

/// <summary>
/// Quanto cada matéria favorece ou desfavorece uma leitura. Inclina, não proíbe: o fator fica entre
/// 1/<see cref="Push"/> e <see cref="Push"/>, então a razão entre duas leituras muda no máximo <see cref="Push"/>² vezes
/// e um desenho claro (97% contra 2%) continua ganhando.
/// </summary>
public static class SubjectBias
{
    /// <summary>Fator de uma leitura favorecida; a desfavorecida recebe o inverso.</summary>
    public const double Push = 3;

    /// <summary>Certeza do classificador a partir da qual a matéria não mexe na leitura do símbolo.</summary>
    public const double ClearDrawing = 0.9;

    private static readonly FrozenDictionary<Subject, (FrozenSet<string> Favored, FrozenSet<string> Disfavored)> s_tables =
        new Dictionary<Subject, (FrozenSet<string>, FrozenSet<string>)>
        {
            [Subject.Mathematics] = (
                Set("0 1 2 3 4 5 6 7 8 9 x y z a b c n k m f g h t π θ Δ √ ∞ ( ) ∈ ∉ ⊂ ∪ ∩ ∅ ∥ ⊥ ∠ ± ≤ ≥ ≠"),
                Set("O I l ⇌ ↑ ↓")),
            [Subject.Physics] = (
                Set("F m a v t g P V R T U I E Q W s d h k q ρ μ λ ω θ Δ α β · ="),
                Set("O ⇌ ↑ ↓ ∈ ∉ ⊂ ∪ ∩")),
            [Subject.Chemistry] = (
                Set("H C N O S P K F I B L M Z A l a e g n u r i → ⇌ ↑ ↓ + ( ) Δ"),
                Set("π θ λ ω ρ μ σ √ ∞ ∈ ∉ ⊂ ∪ ∩ ∫ x y z")),
        }.ToFrozenDictionary();

    /// <summary>Fator da leitura na matéria (1 em Geral ou para um símbolo que a matéria não menciona).</summary>
    public static double Factor(Subject subject, string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (!s_tables.TryGetValue(subject, out var table))
        {
            return 1;
        }

        return table.Favored.Contains(token) ? Push : table.Disfavored.Contains(token) ? 1 / Push : 1;
    }

    /// <summary>A matéria deixa o contexto escolher as letras que o app junta a algarismos (O no "0", l e I no "1").</summary>
    public static bool AllowsLetterVariants(Subject subject) => subject == Subject.Chemistry;

    private static FrozenSet<string> Set(string tokens) =>
        tokens.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToFrozenSet(StringComparer.Ordinal);
}
