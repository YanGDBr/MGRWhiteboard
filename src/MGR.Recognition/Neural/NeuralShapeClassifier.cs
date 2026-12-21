using System.Collections.Frozen;
using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;
using Microsoft.ML.OnnxRuntime;

namespace MGR.Recognition.Neural;

/// <summary>
/// Peso dos exemplos de "Minha caligrafia". Valor medido com training/personalize.py: acerta a escrita
/// nova da pessoa (gravada em outra sessão) com pouco efeito na escrita de outras pessoas.
/// </summary>
public sealed record PersonalizationOptions
{
    public static PersonalizationOptions Default { get; } = new();

    /// <summary>
    /// Somado à semelhança de cosseno com um exemplo pessoal antes de compará-la com os protótipos do
    /// modelo. Negativo: o exemplo pessoal precisa ser um pouco mais parecido que o protótipo para vencer.
    /// </summary>
    public double Bonus { get; init; } = -0.1;

    /// <summary>Escala da semelhança; nulo usa a do próprio modelo (logit = escala × cosseno).</summary>
    public double? Scale { get; init; }

    /// <summary>
    /// Perfil incompleto (P22): quando a melhor leitura do modelo é um símbolo que a pessoa não ensinou, os exemplos
    /// dos outros precisam ser mais parecidos para vencer. Sem isso, quem ensina só os algarismos puxa as letras para
    /// eles. Zero desliga (o padrão): com o modelo v2, 0,05 subia o total de 85,1% para 85,4% nas 40 pessoas "trn" da
    /// UJI com metade dos símbolos ensinados, mas tirava certeza de leituras certas.
    /// </summary>
    public double UntaughtPenalty { get; init; } = 0.05;

    /// <summary>
    /// Peso, entre 0 e 1, que o modelo dá às letras de <see cref="NeuralShapeClassifier.RareSymbols"/>: elas
    /// aparecem bem menos nas anotações que algarismos e letras latinas, então precisam de mais evidência
    /// para vencer. O exemplo pessoal não leva esse peso: quem ensina a letra a usa. Escolhido em 10/12/2026
    /// entre 1, 1/2 e 1/4: o maior que não piora as gravações de treino sem perfil (com 1, um "4" virava "φ")
    /// e mantém cada letra lida certo em 60% ou mais das vezes no HWRT.
    /// </summary>
    public double RareSymbolWeight { get; init; } = 0.5;
}

/// <summary>
/// Liga o modelo neural ao agrupamento. Restringe as leituras ao vocabulário do app, junta as leituras
/// que o app ainda não distingue sem contexto (o "×" desenhado é a variável x; "o" é zero) e soma os
/// exemplos pessoais. O modelo compara cada escrita com um protótipo por classe (logit = escala ×
/// cosseno); cada exemplo de "Minha caligrafia" vira mais um protótipo do seu símbolo, na mesma escala.
/// Assim a escrita da pessoa é reconhecida mesmo quando difere do padrão, e um símbolo que o modelo não
/// conhece passa a existir. Imutável e seguro para usar em segundo plano.
/// </summary>
public sealed class NeuralShapeClassifier : ISymbolClassifier
{
    /// <summary>Quantas leituras cada símbolo guarda (para "Outras leituras" e para a confiança).</summary>
    public const int MaxCandidates = 8;

    /// <summary>Escala usada se os metadados do modelo não informarem a sua (valor inicial do treino).</summary>
    private const double DefaultScale = 16;

    private const string ModelResource = "MGR.Recognition.symbol-classifier.onnx";
    private const string MetadataResource = "MGR.Recognition.symbol-classifier.json";

    /// <summary>Leituras que o app já trata (antes de juntar as equivalentes).</summary>
    public static FrozenSet<string> Vocabulary { get; } = FrozenSet.Create(StringComparer.Ordinal,
    [
        "0", "1", "2", "3", "4", "5", "6", "7", "8", "9",
        "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "m", "n", "p", "q", "r", "s", "t", "u", "v", "w", "x", "y", "z",
        "A", "B", "D", "E", "F", "G", "H", "J", "L", "M", "N", "Q", "R", "T", "Y",
        "α", "β", "δ", "Δ", "θ", "λ", "μ", "π", "ρ", "σ", "Σ", "ω",
        // Entraram em 10/12/2026 (R29), mas só são lidas depois de ensinadas (ver RareSymbols). Na validação do
        // HWRT cada uma é lida certo em 60% ou mais das vezes e rouba no máximo 0,1% dos símbolos que o app já
        // lia; Π, Θ, κ e χ ficaram fora (roubam π, θ, k e x).
        "γ", "ε", "ζ", "η", "ι", "ν", "ξ", "τ", "φ", "ψ", "Γ", "Λ", "Ξ", "Φ", "Ψ", "Ω",
        "+", "−", "=", "·", "±", "/", "<", ">", "≤", "≥", "≠", "∞",
        "→", "←", "⇀", "↽", "⇌", "⇒", "(", ")", "[", "]",
        // Raiz (C1, 10/12/2026): na validação e no teste do HWRT é lida certo 102 vezes em 104 e rouba 3 de 5.515.
        "√",
        // Integral (18/12/2026): só é lida depois de ensinada (RareSymbols).
        "∫",
        // Porcentagem (C3, 10/12/2026): no HWRT, lida certo 110 vezes em 112, roubando 1 de 5.619 símbolos.
        "%",
        // Gás e precipitado (C5, 10/12/2026): no HWRT, 24 de 24 e 22 de 22 certos, sem roubar nenhum símbolo. São
        // raros nas anotações: entram só depois de ensinados (RareSymbols).
        "↑", "↓",
        // Conjuntos (C7, 10/12/2026): no HWRT (validação e teste), cada um lido certo em 98% ou mais das vezes e
        // roubando no máximo 4 de 5.731 símbolos (∪ e ⊂ roubam "u" e "c", 10 e 8). Todos só entram depois de
        // ensinados (RareSymbols): têm parecidos entre o que a pessoa escreve (R e ℝ, e e ∈, ≤ e ⊆, m e ∩, 0 e ∅,
        // 3 e }) e, ligados para todos, dividiam a certeza da leitura dela (no treino, as chaves com um "3"; no
        // teste, a cobertura caiu de 55,2% para 51,0% sem mudar nenhuma leitura).
        "∈", "∉", "⊆", "ℕ", "ℤ", "ℚ", "ℝ", "∪", "⊂", "⊇", "∀", "∃", "{", "}", "∩", "∅", "⊃",
        // Geometria e relações (C9, 10/12/2026): todos têm parecidos na escrita da pessoa (∠ e <, ∼ e −, ∥ e 11,
        // ⊥ e T, ≈ e =, ∝ e α, ≡ e =, ⇔ e ⇒), então, pelo que se viu nos conjuntos, só entram depois de ensinados.
        "∠", "≅", "∼", "∥", "⊥", "≈", "∝", "≡", "⇔", "⌒",
    ]);

    /// <summary>
    /// Símbolos do vocabulário pouco usados nas anotações. Só entram na leitura depois que a pessoa ensina o
    /// símbolo em "Minha caligrafia" (com o peso <see cref="PersonalizationOptions.RareSymbolWeight"/> no
    /// modelo): ligadas para todos, na escrita de mouse da pessoa o "t" virava "τ" e o "m", "Ω" ou "η"; com
    /// "↑" e "↓" ligadas, nenhuma leitura mudava, mas a certeza dos outros símbolos caía (menos conversões).
    /// </summary>
    public static FrozenSet<string> RareSymbols { get; } = FrozenSet.Create(StringComparer.Ordinal,
        ["γ", "ε", "ζ", "η", "ι", "ν", "ξ", "τ", "φ", "ψ", "Γ", "Λ", "Ξ", "Φ", "Ψ", "Ω", "↑", "↓",
            "∈", "∉", "⊆", "ℕ", "ℤ", "ℚ", "ℝ", "∪", "⊂", "⊇", "∀", "∃", "{", "}", "∩", "∅", "⊃",
            "∠", "≅", "∼", "∥", "⊥", "≈", "∝", "≡", "⇔", "⌒",
            // Integral (18/12/2026): ligada para todos, o "s" de "Δs" virou "∫" numa gravação de teste da pessoa.
            "∫"]);

    /// <summary>
    /// Leituras que são o mesmo símbolo para o app: o "×" desenhado (a multiplicação é o ponto), os traços
    /// que quase sempre são algarismos, o Σ letra e somatório e as variantes de triângulo do Δ.
    /// </summary>
    private static readonly Dictionary<string, string> s_sameSymbol = new(StringComparer.Ordinal)
    {
        ["×"] = "x",
        ["o"] = "0", ["O"] = "0",
        ["l"] = "1", ["I"] = "1", ["|"] = "1",
        [@"\Sigma"] = "Σ",
        [@"\triangle"] = "Δ", [@"\vartriangle"] = "Δ",
    };

    /// <summary>
    /// Maiúsculas que só diferem da minúscula pelo tamanho: o modelo não as separa (vê o desenho
    /// normalizado). Chegam como minúsculas; a análise da expressão escolhe a maiúscula pelo tamanho.
    /// </summary>
    private static readonly Dictionary<string, string> s_sameShape = new(StringComparer.Ordinal)
    {
        ["X"] = "x", ["C"] = "c", ["K"] = "k", ["P"] = "p", ["S"] = "s", ["U"] = "u", ["V"] = "v", ["W"] = "w", ["Z"] = "z",
    };

    /// <summary>Todas as junções aplicadas às leituras do modelo.</summary>
    public static FrozenDictionary<string, string> Merges { get; } =
        s_sameSymbol.Concat(s_sameShape).ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Maiúsculas de mesmo formato que a minúscula: podem ser ensinadas em "Minha caligrafia".</summary>
    public static IReadOnlyCollection<string> SameShapeUppercase => s_sameShape.Keys;

    private static readonly FrozenSet<string> s_eligible =
        Vocabulary.Except(RareSymbols).Union(Merges.Keys).ToFrozenSet(StringComparer.Ordinal);
    private static readonly Lazy<NeuralSymbolClassifier?> s_bundled = new(LoadBundled);

    private readonly NeuralSymbolClassifier _model;
    private readonly ImmutableArray<Prototype> _prototypes;
    private readonly FrozenSet<string> _eligible;
    private readonly PersonalizationOptions _options;

    public NeuralShapeClassifier(NeuralSymbolClassifier model, PersonalizationOptions? options = null)
        : this(model, [], options ?? PersonalizationOptions.Default)
    {
    }

    private NeuralShapeClassifier(NeuralSymbolClassifier model, ImmutableArray<Prototype> prototypes, PersonalizationOptions options)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        if (!double.IsFinite(options.Bonus) || options.Scale is { } scale && (!double.IsFinite(scale) || scale <= 0)
            || options.RareSymbolWeight is not (> 0 and <= 1))
        {
            throw new ArgumentException("Bônus deve ser finito, escala positiva e peso das letras raras entre 0 e 1.", nameof(options));
        }

        _prototypes = prototypes;
        _eligible = prototypes.Any(p => RareSymbols.Contains(p.Label))
            ? s_eligible.Union(prototypes.Select(p => p.Label).Where(RareSymbols.Contains)).ToFrozenSet(StringComparer.Ordinal)
            : s_eligible;
        _options = options;
    }

    /// <summary>Exemplos pessoais em uso.</summary>
    public int PrototypeCount => _prototypes.Length;

    /// <summary>
    /// Classificador com o modelo que acompanha o app, ou nulo se ele não puder ser carregado (aí o
    /// app usa o $Q). O modelo é carregado uma vez e compartilhado.
    /// </summary>
    public static NeuralShapeClassifier? CreateDefault(PersonalizationOptions? options = null) =>
        s_bundled.Value is { } model ? new NeuralShapeClassifier(model, options) : null;

    /// <summary>
    /// Rótulo de um exemplo pessoal: o significado da forma ("plus" → "+"), com as equivalências de
    /// símbolo. O perfil preserva a letra exata, inclusive l, I, o e O. A preferência por 1 e 0
    /// fica nas previsões do modelo, sem transformar os exemplos da pessoa em algarismos.
    /// </summary>
    public static string LabelOf(string shapeClass)
    {
        ArgumentNullException.ThrowIfNull(shapeClass);
        string label = ShapeMeanings.For(shapeClass) is [var first, ..] ? first : shapeClass;
        return label is [var c] && char.IsAsciiLetter(c) ? label : s_sameSymbol.GetValueOrDefault(label, label);
    }

    public static string Canonical(string label) => Merges.TryGetValue(label, out string? merged) ? merged : label;

    /// <summary>Mesmo modelo com os exemplos deste perfil (substitui os anteriores).</summary>
    public NeuralShapeClassifier WithProfile(HandwritingProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.Samples.IsEmpty)
        {
            return new NeuralShapeClassifier(_model, [], _options);
        }

        IReadOnlyList<SymbolClassification> results = _model.Classify(
            [.. profile.Samples.Select(s => new SymbolInput([.. s.Strokes.Select(st => (IReadOnlyList<InkPoint>)st)]))]);
        ImmutableArray<Prototype> prototypes =
        [
            .. profile.Samples.Select((s, i) => new Prototype(LabelOf(s.ShapeClass), Normalized(results[i].Embedding))),
        ];
        return new NeuralShapeClassifier(_model, prototypes, _options);
    }

    public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings)
    {
        ArgumentNullException.ThrowIfNull(drawings);
        if (drawings.Count == 0)
        {
            return [];
        }

        // Desenho sem pontos não tem leitura (o modelo inventaria uma para a imagem vazia).
        int[] inked = [.. Enumerable.Range(0, drawings.Count).Where(i => drawings[i].Any(s => s.Count > 0))];
        IReadOnlyList<SymbolClassification> results = inked.Length == 0
            ? []
            : _model.Classify([.. inked.Select(i => new SymbolInput(drawings[i]))], _eligible);
        var candidates = new ImmutableArray<ShapeCandidate>[drawings.Count];
        Array.Fill(candidates, []);
        for (int k = 0; k < inked.Length; k++)
        {
            candidates[inked[k]] = Candidates(results[k]);
        }

        return candidates;
    }

    /// <summary>
    /// Leituras em ordem de probabilidade. Tudo em log (logit / temperatura): leituras juntadas somam
    /// suas probabilidades, e o exemplo pessoal mais parecido de cada símbolo entra como mais um termo.
    /// </summary>
    private ImmutableArray<ShapeCandidate> Candidates(SymbolClassification result)
    {
        double temperature = _model.Temperature;
        var fromModel = new Dictionary<string, double>(StringComparer.Ordinal);
        var letters = new List<(string Letter, string Merged, double Value)>();
        foreach (SymbolProbability p in result.Probabilities)
        {
            string label = p.IsJunk ? ShapeCandidate.Junk : Canonical(p.Label);
            fromModel[label] = LogAddExp(fromModel.GetValueOrDefault(label, double.NegativeInfinity), p.Logit / temperature);
            if (p.Label is "l" or "I" or "O" && !p.IsJunk)
            {
                letters.Add((p.Label, label, p.Logit / temperature));
            }
        }

        double rare = Math.Log(_options.RareSymbolWeight);
        foreach (string label in RareSymbols)
        {
            if (fromModel.TryGetValue(label, out double value))
            {
                fromModel[label] = value + rare;
            }
        }

        string? modelTop = fromModel.Where(kv => kv.Key != ShapeCandidate.Junk).OrderByDescending(kv => kv.Value).Select(kv => kv.Key).FirstOrDefault();
        bool untaught = modelTop is not null && !_prototypes.Any(p => Canonical(p.Label) == modelTop);
        Dictionary<string, double> fromProfile = Personal(result.Embedding, temperature, _options.Bonus - (untaught ? _options.UntaughtPenalty : 0));
        List<(string Label, double Value, bool Personal)> combined =
        [
            .. fromModel.Keys.Union(fromProfile.Keys).Select(label =>
            {
                double model = fromModel.GetValueOrDefault(label, double.NegativeInfinity);
                double personal = fromProfile.GetValueOrDefault(label, double.NegativeInfinity);
                return (label, LogAddExp(model, personal), personal > model);
            }),
        ];

        double max = combined.Max(c => c.Value);
        double sum = combined.Sum(c => Math.Exp(c.Value - max));
        return
        [
            .. combined
                .Select(c =>
                {
                    double probability = Math.Exp(c.Value - max) / sum;
                    (string, double)[] variants = [.. letters.Where(l => l.Merged == c.Label).Select(l => (l.Letter, Math.Exp(l.Value - c.Value)))];
                    return new ShapeCandidate(c.Label, -Math.Log(Math.Max(probability, 1e-12)), c.Personal, probability)
                    {
                        Variants = variants.Length == 0 ? null : variants,
                    };
                })
                .OrderByDescending(c => c.Probability)
                .ThenBy(c => c.ShapeClass, StringComparer.Ordinal)
                .Take(MaxCandidates),
        ];
    }

    /// <summary>
    /// Para cada símbolo do perfil, o termo do exemplo mais parecido: escala × (cosseno + bônus) / temperatura.
    /// Vale só o mais parecido (máximo, não soma): muitos exemplos de um símbolo não o tornam mais provável.
    /// </summary>
    private Dictionary<string, double> Personal(IReadOnlyList<float> embedding, double temperature, double bonus)
    {
        var terms = new Dictionary<string, double>(StringComparer.Ordinal);
        if (_prototypes.IsEmpty)
        {
            return terms;
        }

        float[] query = Normalized(embedding);
        double scale = _options.Scale ?? _model.EmbeddingScale ?? DefaultScale;
        foreach (Prototype prototype in _prototypes)
        {
            double term = scale * (Dot(query, prototype.Embedding) + bonus) / temperature;
            terms[prototype.Label] = Math.Max(terms.GetValueOrDefault(prototype.Label, double.NegativeInfinity), term);
        }

        return terms;
    }

    private static double LogAddExp(double a, double b)
    {
        if (double.IsNegativeInfinity(a))
        {
            return b;
        }

        if (double.IsNegativeInfinity(b))
        {
            return a;
        }

        double max = Math.Max(a, b);
        return max + Math.Log(Math.Exp(a - max) + Math.Exp(b - max));
    }

    private static double Dot(float[] a, float[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            sum += (double)a[i] * b[i];
        }

        return sum;
    }

    private static float[] Normalized(IReadOnlyList<float> vector)
    {
        double norm = Math.Sqrt(vector.Sum(v => (double)v * v));
        return [.. vector.Select(v => norm > 0 ? (float)(v / norm) : 0f)];
    }

    private static NeuralSymbolClassifier? LoadBundled()
    {
        using Stream? model = typeof(NeuralShapeClassifier).Assembly.GetManifestResourceStream(ModelResource);
        using Stream? metadata = typeof(NeuralShapeClassifier).Assembly.GetManifestResourceStream(MetadataResource);
        return model is null || metadata is null ? null : TryLoad(model, metadata);
    }

    /// <summary>Carrega um modelo; nulo se o arquivo estiver corrompido ou fora do contrato (o app usa o $Q).</summary>
    internal static NeuralSymbolClassifier? TryLoad(Stream model, Stream metadata)
    {
        try
        {
            return new NeuralSymbolClassifier(model, metadata);
        }
        catch (Exception e) when (e is OnnxRuntimeException or InvalidDataException or System.Text.Json.JsonException or IOException)
        {
            return null;
        }
    }

    private sealed record Prototype(string Label, float[] Embedding);
}
