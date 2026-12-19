using System.Collections.Immutable;
using System.Reflection;
using System.Text.Json;

using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Recognition.Evaluation;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Layout;

/// <summary>
/// Contexto da expressão (R20, e a parte "leituras" do R22): depois da primeira análise, cada símbolo pode trocar
/// de leitura entre as melhores do classificador se o conjunto fica mais provável como fórmula. Um modelo de
/// linguagem pequeno dá a chance de cada classe de símbolo (algarismo, minúscula, maiúscula, grega, operador,
/// relação, seta, parênteses...) depois das duas anteriores, com a estrutura (expoente, índice, fração) como
/// parte da sequência, e a frequência de cada símbolo dentro da sua classe. A leitura também perde o viés do
/// treino do classificador, que viu as classes raras tanto quanto as comuns. As tabelas vêm de
/// <c>training/formula_lm.py</c> (recurso <c>formula-context.json</c>).
/// </summary>
public sealed class FormulaContext
{
    private const string Resource = "MGR.Recognition.formula-context.json";
    private const string Start = "<s>";
    private const string End = "</s>";

    private static readonly Lazy<FormulaContext?> s_bundled = new(LoadBundled);
    private static readonly JsonSerializerOptions s_json = new() { PropertyNameCaseInsensitive = true };

    private readonly Dictionary<string, int> _classIndex;
    private readonly int _classCount;
    private readonly double[] _trigram;
    private readonly Dictionary<string, double> _tokenInClass;
    private readonly Dictionary<string, double> _trainPrior;
    private readonly double _unknownToken;
    private readonly double _unknownPrior;

    private FormulaContext(Tables tables)
    {
        _classIndex = tables.Classes.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i, StringComparer.Ordinal);
        _classCount = tables.Classes.Length;
        _trigram = tables.Trigram;
        _tokenInClass = new Dictionary<string, double>(tables.TokenInClass, StringComparer.Ordinal);
        _trainPrior = new Dictionary<string, double>(tables.TrainPrior, StringComparer.Ordinal);
        _unknownToken = tables.UnknownToken;
        _unknownPrior = tables.UnknownPrior;
    }

    /// <summary>O modelo que acompanha o app, ou nulo se o recurso não existir.</summary>
    public static FormulaContext? Default => s_bundled.Value;

    /// <summary>Classe de um símbolo (ou o próprio marcador de estrutura).</summary>
    public static string ClassOf(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return token switch
        {
            "^{" or "_{" or @"\frac{" or "}{" or "}" or Start or End => token,
            [char c] when char.IsAsciiDigit(c) => "D",
            [char c] when char.IsAsciiLetterLower(c) => "v",
            [char c] when char.IsAsciiLetterUpper(c) => "V",
            [char c] when c is >= 'α' and <= 'ω' => "g",
            [char c] when c is >= 'Α' and <= 'Ω' => "G",
            "+" or "−" or "±" or "-" => "+",
            "·" or "×" => "*",
            "/" or "÷" => "/",
            "=" or "≠" or "<" or ">" or "≤" or "≥" or "≈" or "≡" or "∼" or "≅" or "∝" or "∈" or "∉" or "⊂" or "⊆" or "⊃" or "⊇" or "∥" or "⊥" => "=",
            "→" or "←" or "⇌" or "⇀" or "↽" or "⇒" or "⇔" or "↑" or "↓" => ">",
            "(" or "[" or "{" => "(",
            ")" or "]" or "}" => ")",
            "," or "." or "°" or "%" or "!" or "…" or "'" => ",",
            "√" => "√",
            "∫" => "G", // Mesma classe do somatório (Σ) no modelo de contexto.
            "∞" => "D",
            "ℕ" or "ℤ" or "ℚ" or "ℝ" or "ℂ" or "∅" => "V",
            _ when token.Length > 1 && token.All(char.IsAsciiLetterLower) => "F",
            _ => "?",
        };
    }

    /// <summary>
    /// Sequência da árvore: símbolos e marcadores de estrutura ("^{", "_{", "\frac{", "}{", "}"), na ordem de
    /// leitura. Cada item traz o nó do símbolo (nulo nos marcadores).
    /// </summary>
    public static List<(string Token, SymbolNode? Leaf)> Tokens(MathNode node)
    {
        var tokens = new List<(string, SymbolNode?)>();
        Append(node, tokens);
        return tokens;
    }

    private static void Append(MathNode node, List<(string, SymbolNode?)> tokens)
    {
        switch (node)
        {
            case SymbolNode symbol:
                tokens.Add((symbol.Value, symbol));
                break;
            case RowNode row:
                foreach (MathNode child in row.Children)
                {
                    Append(child, tokens);
                }

                break;
            case ScriptNode script:
                Append(script.Base, tokens);
                if (script.Subscript is not null)
                {
                    tokens.Add(("_{", null));
                    Append(script.Subscript, tokens);
                    tokens.Add(("}", null));
                }

                if (script.Superscript is not null)
                {
                    tokens.Add(("^{", null));
                    Append(script.Superscript, tokens);
                    tokens.Add(("}", null));
                }

                break;
            case FractionNode fraction:
                tokens.Add((@"\frac{", null));
                Append(fraction.Numerator, tokens);
                tokens.Add(("}{", null));
                Append(fraction.Denominator, tokens);
                tokens.Add(("}", null));
                break;
            default:
                // Raízes, acentos, matrizes e o resto entram como os símbolos que têm, sem a estrutura.
                foreach (SymbolNode leaf in RecognitionEvaluator.Leaves(node))
                {
                    tokens.Add((leaf.Value, leaf));
                }

                break;
        }
    }

    /// <summary>
    /// Escolhe de novo a leitura de cada símbolo pelo contexto. Devolve as hipóteses com as leituras em nova ordem
    /// e probabilidades com o contexto (para a confiança), ou nulo se nada mudou de ordem.
    /// </summary>
    public IReadOnlyList<SymbolHypothesis>? Rerank(MathNode root, IReadOnlyList<SymbolHypothesis> symbols, RecognitionOptions options) =>
        Read(root, symbols, options).Symbols;

    /// <summary>
    /// O mesmo, com a nota da expressão: log da chance da melhor sequência, somando a leitura de cada símbolo e o
    /// contexto. Serve para comparar formas diferentes de juntar os mesmos traços.
    /// </summary>
    public (IReadOnlyList<SymbolHypothesis>? Symbols, double Score) Read(MathNode root, IReadOnlyList<SymbolHypothesis> symbols, RecognitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(symbols);
        ArgumentNullException.ThrowIfNull(options);
        var byStrokes = new Dictionary<string, SymbolHypothesis>(StringComparer.Ordinal);
        foreach (SymbolHypothesis s in symbols)
        {
            byStrokes.TryAdd(Key(s.StrokeIds), s);
        }

        // Itens da sequência: marcadores e símbolos fixos têm uma alternativa; os outros, as leituras do classificador.
        var items = new List<Item> { Item.Fixed(Start) };
        string previous = Start;
        foreach ((string token, SymbolNode? leaf) in Tokens(root))
        {
            // Em Química o "O" concorre com o "0", mas não logo depois de um algarismo: "10 mol" continua dez.
            bool letters = options.ContextLetters
                || (SubjectBias.AllowsLetterVariants(options.Subject) && !(previous is [char p] && char.IsAsciiDigit(p)));
            previous = token;
            if (leaf is null || !byStrokes.TryGetValue(Key(leaf.Strokes), out SymbolHypothesis? hypothesis)
                || hypothesis.ForcedLabel is not null || hypothesis.Candidates.IsEmpty || hypothesis.Candidates[0].IsJunk
                || !hypothesis.Candidates[0].HasProbability)
            {
                items.Add(Item.Fixed(token));
                continue;
            }

            // A primeira alternativa é a que a análise montou (com a caixa e a química já decididas); as outras são as
            // demais leituras do classificador com chance razoável.
            ShapeCandidate first = hypothesis.Candidates[0];
            var alternatives = new List<Alternative> { new(token, first, first.Probability) };
            AddVariants(alternatives, first, options, letters);
            foreach (ShapeCandidate c in hypothesis.Candidates.Skip(1))
            {
                if (!c.IsJunk && c.Probability >= options.ContextMinProbability && alternatives.Count < options.ContextAlternatives
                    && alternatives.All(a => a.Token != c.ShapeClass))
                {
                    alternatives.Add(new Alternative(c.ShapeClass, c, c.Probability));
                    AddVariants(alternatives, c, options, letters);
                }
            }

            items.Add(new Item(alternatives, hypothesis));
        }

        items.Add(Item.Fixed(End));
        double[][] emission = [.. items.Select(i => i.Alternatives.Select(a => Emission(a, i.Hypothesis, options)).ToArray())];
        int[] best = Viterbi(items, emission, options.ContextWeight);
        CloseOrRead(items, best);

        // Símbolos que não entram na escolha (rabisco, forma sem leitura) contam pela própria leitura.
        double score = items.Select((item, i) => emission[i][best[i]]).Sum()
            + symbols.Where(h => h.ForcedLabel is null && !items.Any(i => ReferenceEquals(i.Hypothesis, h)))
                .Sum(h => Math.Log(Math.Max(h.Candidates.Where(c => !c.IsJunk).Select(c => c.HasProbability ? c.Probability : 1).DefaultIfEmpty(0).Max(), 1e-6)));
        for (int i = 1; i < items.Count; i++)
        {
            score += options.ContextWeight * Transition(i == 1 ? Start : items[i - 2].Alternatives[best[i - 2]].Token,
                items[i - 1].Alternatives[best[i - 1]].Token, items[i].Alternatives[best[i]].Token);
        }

        // Um símbolo sozinho não tem contexto: a leitura fica com o classificador; com uma matéria escolhida, só ela opina.
        if (!items.Any(i => i.Hypothesis is not null) || items.Count - 2 < 2)
        {
            return (items.Count - 2 < 2 && items.FirstOrDefault(i => i.Hypothesis is not null)?.Hypothesis is { } lone
                ? LoneWithSubject(lone, symbols, options) : null, score);
        }

        bool changed = false;
        var replaced = new Dictionary<SymbolHypothesis, SymbolHypothesis>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < items.Count; i++)
        {
            Item item = items[i];
            if (item.Hypothesis is null)
            {
                continue;
            }

            // Probabilidade com o contexto: cada alternativa com os vizinhos escolhidos, normalizada.
            double[] scores = new double[item.Alternatives.Count];
            for (int a = 0; a < scores.Length; a++)
            {
                int[] trial = [.. best];
                trial[i] = a;
                scores[a] = emission[i][a] + (options.ContextWeight * LocalTransitions(items, trial, i));
            }

            double max = scores.Max();
            double total = scores.Sum(s => Math.Exp(s - max));
            double[] posterior = [.. scores.Select(s => Math.Exp(s - max) / total)];
            changed |= best[i] != 0;
            replaced[item.Hypothesis] = WithReadings(item.Hypothesis, item.Alternatives, posterior, best[i], options);
        }

        return (changed || options.ContextConfidence
            ? [.. symbols.Select(s => replaced.TryGetValue(s, out SymbolHypothesis? r) ? r : s)]
            : null, score);
    }

    /// <summary>
    /// Um "(" que nada fecha depois dele é quase sempre a letra que o classificador também via ("C" em "NaCl", "CaCO₃"):
    /// o contexto olha só os dois vizinhos anteriores e não percebe o parêntese sem par.
    /// </summary>
    private static void CloseOrRead(List<Item> items, int[] best)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (items[i].Hypothesis is null || items[i].Alternatives[best[i]].Token != "(")
            {
                continue;
            }

            int depth = 0;
            bool closed = false;
            for (int j = i + 1; j < items.Count && !closed; j++)
            {
                string token = items[j].Alternatives[best[j]].Token;
                depth += token == "(" ? 1 : 0;
                closed = token == ")" && depth-- == 0;
            }

            int letter = items[i].Alternatives.FindIndex(a => a.Token is "C" or "c");
            if (!closed && letter >= 0)
            {
                best[i] = letter;
            }
        }
    }

    /// <summary>As letras que o app junta a este símbolo (l, I e O), com a parte delas na certeza.</summary>
    private static void AddVariants(List<Alternative> alternatives, ShapeCandidate candidate, RecognitionOptions options, bool letters)
    {
        foreach ((string label, double share) in letters ? candidate.Variants ?? [] : [])
        {
            double probability = candidate.Probability * share;
            if (probability >= options.ContextMinProbability && alternatives.All(a => a.Token != label))
            {
                alternatives.Add(new Alternative(label, new ShapeCandidate(label, -Math.Log(probability), false, probability), probability));
            }
        }
    }

    /// <summary>
    /// Símbolo sozinho com uma matéria: a leitura do classificador vezes o fator da matéria, se o desenho não estiver
    /// claro. A certeza não sobe (a probabilidade fica a do classificador), então a troca aparece como dúvida.
    /// </summary>
    private static IReadOnlyList<SymbolHypothesis>? LoneWithSubject(SymbolHypothesis lone, IReadOnlyList<SymbolHypothesis> symbols, RecognitionOptions options)
    {
        // Um "(" sozinho não é fórmula: vale a letra que o classificador também via.
        if (lone.Candidates.FirstOrDefault(c => !c.IsJunk) is { ShapeClass: "(" }
            && lone.Candidates.FirstOrDefault(c => c.ShapeClass is "C" or "c" && c.HasProbability && c.Probability >= options.ContextMinProbability) is { ShapeClass: not null } letter)
        {
            return [.. symbols.Select(s => ReferenceEquals(s, lone)
                ? new SymbolHypothesis(lone.Strokes, [letter, .. lone.Candidates.Where(c => c.ShapeClass != letter.ShapeClass)], lone.ForcedLabel)
                {
                    UppercaseThreshold = lone.UppercaseThreshold,
                }
                : s)];
        }

        if (options.Subject == Subject.General || IsClear(lone))
        {
            return null;
        }

        ShapeCandidate[] readings = [.. lone.Candidates.Where(c => !c.IsJunk && c.HasProbability)];
        ShapeCandidate best = readings.MaxBy(c => c.Probability * SubjectBias.Factor(options.Subject, c.ShapeClass));
        if (best.ShapeClass == lone.Candidates[0].ShapeClass)
        {
            return null;
        }

        var reordered = new SymbolHypothesis(lone.Strokes, [best, .. lone.Candidates.Where(c => c.ShapeClass != best.ShapeClass)], lone.ForcedLabel)
        {
            UppercaseThreshold = lone.UppercaseThreshold,
        };
        return [.. symbols.Select(s => ReferenceEquals(s, lone) ? reordered : s)];
    }

    /// <summary>Desenho claro: a matéria não mexe nele (um "π" com 97% continua π em Química).</summary>
    private static bool IsClear(SymbolHypothesis hypothesis) =>
        hypothesis.Candidates.FirstOrDefault(c => !c.IsJunk && c.HasProbability) is { Probability: >= SubjectBias.ClearDrawing };

    private double Emission(Alternative alternative, SymbolHypothesis? hypothesis, RecognitionOptions options)
    {
        if (hypothesis is null)
        {
            return 0;
        }

        double inClass = _tokenInClass.TryGetValue(alternative.Token, out double t) ? t : _unknownToken;
        string raw = alternative.Candidate.ShapeClass;
        double prior = _trainPrior.TryGetValue(raw, out double p) ? p : _unknownPrior;
        return Math.Log(Math.Max(alternative.Probability, 1e-9)) + (options.ContextPriorWeight * (inClass - prior))
            + (IsClear(hypothesis) ? 0 : Math.Log(SubjectBias.Factor(options.Subject, alternative.Token)));
    }

    private double Transition(string a, string b, string c)
    {
        int ia = Index(a), ib = Index(b), ic = Index(c);
        return _trigram[(((ia * _classCount) + ib) * _classCount) + ic];
    }

    private int Index(string token) =>
        _classIndex.TryGetValue(ClassOf(token), out int i) ? i : _classIndex["?"];

    /// <summary>Termos do trigrama que dependem do item i (o dele e os dos dois seguintes).</summary>
    private double LocalTransitions(List<Item> items, int[] choice, int i)
    {
        double sum = 0;
        for (int k = Math.Max(2, i); k <= Math.Min(items.Count - 1, i + 2); k++)
        {
            sum += Transition(items[k - 2].Alternatives[choice[k - 2]].Token, items[k - 1].Alternatives[choice[k - 1]].Token,
                items[k].Alternatives[choice[k]].Token);
        }

        if (i == 1)
        {
            // O primeiro símbolo depois do início: o bigrama do início entra como trigrama com dois inícios.
            sum += Transition(Start, Start, items[1].Alternatives[choice[1]].Token);
        }

        return sum;
    }

    /// <summary>Melhor sequência de alternativas (estado = alternativa do item anterior e do atual).</summary>
    private int[] Viterbi(List<Item> items, double[][] emission, double weight)
    {
        int n = items.Count;
        // score[(prev, cur)] no item i.
        var score = new Dictionary<(int, int), double> { [(0, 0)] = 0 };
        var back = new List<Dictionary<(int, int), int>> { new(), new() };
        // Item 1 depois do início (item 0, fixo).
        var first = new Dictionary<(int, int), double>();
        for (int a = 0; a < items[1].Alternatives.Count; a++)
        {
            first[(0, a)] = emission[1][a] + (weight * Transition(Start, Start, items[1].Alternatives[a].Token));
        }

        score = first;
        for (int i = 2; i < n; i++)
        {
            var next = new Dictionary<(int, int), double>();
            var pointers = new Dictionary<(int, int), int>();
            foreach (((int prev, int cur), double value) in score)
            {
                for (int a = 0; a < items[i].Alternatives.Count; a++)
                {
                    double s = value + emission[i][a] + (weight * Transition(
                        items[i - 2].Alternatives[prev].Token, items[i - 1].Alternatives[cur].Token, items[i].Alternatives[a].Token));
                    if (!next.TryGetValue((cur, a), out double old) || s > old)
                    {
                        next[(cur, a)] = s;
                        pointers[(cur, a)] = prev;
                    }
                }
            }

            back.Add(pointers);
            score = next;
        }

        var choice = new int[n];
        ((int last2, int last1), _) = score.MaxBy(kv => kv.Value);
        choice[n - 1] = last1;
        choice[n - 2] = last2;
        for (int i = n - 1; i >= 2; i--)
        {
            choice[i - 2] = back[i][(choice[i - 1], choice[i])];
        }

        return choice;
    }

    private static SymbolHypothesis WithReadings(SymbolHypothesis hypothesis, List<Alternative> alternatives, double[] posterior, int chosen, RecognitionOptions options)
    {
        // As alternativas ficam na frente, na ordem da probabilidade com o contexto; o resto das leituras (e o lixo)
        // vem depois, com a parte que sobrou da probabilidade original. O contexto firma uma leitura com alguma
        // evidência no classificador ("2" lido como "z" num índice), mas não transforma uma leitura fraca (6%) em
        // certeza: abaixo de ContextMinEvidence, fica a probabilidade do classificador.
        double covered = alternatives.Sum(a => a.Probability);
        double Confidence(Alternative a, int k) =>
            !options.ContextConfidence || a.Probability < options.ContextMinEvidence ? a.Probability : posterior[k] * covered;
        var readings = alternatives
            .Select((a, k) => (Candidate: a.Candidate, Probability: Confidence(a, k), First: k == chosen))
            .OrderByDescending(r => r.First)
            .ThenByDescending(r => r.Probability)
            .Select(r => new ShapeCandidate(r.Candidate.ShapeClass, -Math.Log(Math.Max(r.Probability, 1e-12)), r.Candidate.FromPersonalTemplate, r.Probability))
            .ToList();
        var used = alternatives.Select(a => a.Candidate.ShapeClass).ToHashSet(StringComparer.Ordinal);
        readings.AddRange(hypothesis.Candidates.Where(c => !used.Contains(c.ShapeClass)));
        return new SymbolHypothesis(hypothesis.Strokes, [.. readings], hypothesis.ForcedLabel) { UppercaseThreshold = Threshold(options, readings) };
    }

    private static double? Threshold(RecognitionOptions options, List<ShapeCandidate> readings) =>
        readings.FirstOrDefault(c => !c.IsJunk).ShapeClass is [var c] && options.UppercaseThresholds.TryGetValue(char.ToLowerInvariant(c), out double t) ? t : null;

    private static string Key(IEnumerable<StrokeId> strokes) =>
        string.Join(',', strokes.Select(s => s.Value.ToString("N")).Order(StringComparer.Ordinal));

    private static FormulaContext? LoadBundled()
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource);
        if (stream is null)
        {
            return null;
        }

        Tables? tables = JsonSerializer.Deserialize<Tables>(stream, s_json);
        return tables is null ? null : new FormulaContext(tables);
    }

    private sealed record Alternative(string Token, ShapeCandidate Candidate, double Probability);

    private sealed record Item(List<Alternative> Alternatives, SymbolHypothesis? Hypothesis)
    {
        public static Item Fixed(string token) => new([new Alternative(token, new ShapeCandidate(token, 0, false), 1)], null);
    }

    private sealed record Tables(
        string[] Classes,
        double[] Trigram,
        Dictionary<string, double> TokenInClass,
        Dictionary<string, double> TrainPrior,
        double UnknownToken,
        double UnknownPrior);
}
