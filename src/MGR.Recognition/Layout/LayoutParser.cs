using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Layout;

/// <summary>
/// Monta a árvore da expressão a partir dos símbolos e de suas posições, nesta ordem:
/// frações (barras com escrita acima e abaixo), símbolos de dois traços separados (⇌, "=", "≤", setas, "i"),
/// expoentes e índices (pela geometria, antes de ordenar a linha) e, por fim, o significado de
/// formas ambíguas. O "x" desenhado é sempre a variável x; a multiplicação é o ponto "·"
/// (o "×" só aparece se a pessoa escolher essa leitura manualmente).
/// </summary>
public static partial class LayoutParser
{
    private const string Equilibrium = "⇌";
    private const string EqualsCombined = "=";
    private const string Radical = "√";

    /// <summary>Quanto um candidato alternativo pode ficar acima do primeiro e ainda ser considerado.</summary>
    private const double AlternativeRatio = 1.5;

    /// <summary>Índice apoiado na linha de base: no máximo esta fração da altura da letra base.</summary>
    private const double SmallSubscriptRatio = 0.5;

    /// <summary>Com o modelo neural: probabilidade mínima de "−" para um traço reto poder ser barra de fração.</summary>
    private const double MinBarProbability = 0.05;

    /// <summary>Monta a árvore; em <see cref="Subject.Chemistry"/> basta menos evidência para ler a linha como química.</summary>
    public static MathNode Parse(IReadOnlyList<SymbolHypothesis> symbols, Subject subject = Subject.General, bool experimental = false)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        if (symbols.Count == 0)
        {
            throw new ArgumentException("A expressão precisa de pelo menos um símbolo.", nameof(symbols));
        }

        return ParseRow([.. symbols.Select(s => Unit.FromSymbol(s, experimental))], subject);
    }

    private static MathNode ParseRow(List<Unit> units, Subject subject = Subject.General)
    {
        units = ExtractRoots(units);
        units = ExtractMatrices(units);
        units = ExtractFractions(units);
        units = CombinePairs(units);
        units = CombineEllipsis(units);
        units = ExtractArrowConditions(units);
        units = ExtractAccents(units);
        units = MarkDecimalCommasAndDegrees(units);
        units = MarkAbsoluteBars(units);
        units = MarkSetBuilderBars(units);
        // Índices à esquerda (isótopos) também dizem que a linha é química.
        Dictionary<Unit, (Unit Base, bool Superscript)> prescripts = FindPrescripts(units);
        bool chemistry = prescripts.Count > 0 || IsChemistry(units) || (subject == Subject.Chemistry && LeansChemistry(units));
        if (chemistry)
        {
            units = CirclesAsOxygen(units);
            prescripts = FindPrescripts(units);
        }

        if (!chemistry && units.Any(u => u.Experimental))
        {
            ReadLineProportions(units, prescripts);
        }

        List<RowItem> items = AssignScripts(units, prescripts, chemistry);
        if (chemistry)
        {
            ApplyChemistryCase(items);
        }
        else
        {
            ChooseCaseBySize(items);
            foreach (RowItem item in items.Where(i => i.Unit.ContrastCase is not null))
            {
                item.Value = item.Unit.ContrastCase;
            }
        }

        var children = new List<MathNode>(items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            RowItem? previous = i > 0 ? items[i - 1] : null;
            RowItem? next = i + 1 < items.Count ? items[i + 1] : null;
            children.Add(BuildItem(items[i], previous, next));
        }

        children = chemistry ? FixStates(children) : MergeFunctionNames(children);

        return children.Count == 1 ? children[0] : new RowNode([.. children]);
    }

    /// <summary>
    /// Decide, pela geometria, quais unidades são expoente ou índice de qual base, e só então ordena
    /// a linha. Uma unidade é script da base mais próxima à sua esquerda em cuja zona de expoente
    /// ou de índice ela cai; operadores podem estar num script (x⁻²), mas nunca são base.
    /// </summary>
    private static List<RowItem> AssignScripts(List<Unit> units, Dictionary<Unit, (Unit Base, bool Superscript)> prescripts, bool chemistry = false)
    {
        var scriptOf = new Dictionary<Unit, (Unit Base, bool Superscript)>();

        // Limites centrados no sinal. Os laterais seguem a regra de índices e expoentes à direita.
        foreach (Unit sign in units.Where(u => u.Node is null && ValueOf(u) is "Σ" or "∏" or "∫"))
        {
            Bounds s = sign.Bounds;
            foreach (Unit unit in units.Where(u => u != sign && !prescripts.ContainsKey(u) && !scriptOf.ContainsKey(u)))
            {
                Bounds u = unit.Bounds;
                bool within = u.CenterX >= s.Left - (0.2 * s.Width) && u.CenterX <= s.Right + (0.2 * s.Width);
                bool small = u.Height <= 0.8 * s.Height;
                bool below = u.Top >= s.Bottom - (0.15 * s.Height) && u.Top - s.Bottom <= 0.6 * s.Height;
                bool above = u.Bottom <= s.Top + (0.15 * s.Height) && s.Top - u.Bottom <= 0.6 * s.Height;
                if (within && small && (below || above))
                {
                    scriptOf[unit] = (sign, above);
                }
            }
        }

        foreach (Unit unit in units)
        {
            if (prescripts.ContainsKey(unit) || scriptOf.ContainsKey(unit))
            {
                continue;
            }

            // Relações, setas e o ponto da multiplicação (escrito no meio da altura) nunca são índice nem expoente.
            // Em química, só algarismos e cargas (+, −) são scripts: uma letra pequena depois de um elemento é
            // a segunda letra dele (o "o" de "Co"), não um índice.
            if (unit.OnBaseline || unit.IsNeverScript || (chemistry && !unit.IsOperatorShape && !unit.IsNumberLike))
            {
                continue;
            }

            (Unit Base, bool Superscript, double Gap)? best = null;
            foreach (Unit candidate in units)
            {
                if (candidate == unit || !candidate.CanCarryScripts || prescripts.ContainsKey(candidate))
                {
                    continue;
                }

                bool? superscript = ScriptRelation(unit, candidate);
                if (superscript is null)
                {
                    continue;
                }

                double gap = Math.Max(0, unit.Bounds.Left - candidate.Bounds.Right);
                if (best is null || gap < best.Value.Gap)
                {
                    best = (candidate, superscript.Value, gap);
                }
            }

            if (best is null && chemistry && ChemistrySubscriptBase(unit, units) is { } element)
            {
                best = (element, false, 0);
            }

            // O índice de "Cl₂" é do "l" (que chega como "1"), e não do "C" antes dele.
            if (DigitAfterLetter(unit, units) is { } attached && (best is null || ValueOf(attached.Base) == "1"))
            {
                scriptOf[unit] = attached;
            }
            else if (best is { } found)
            {
                scriptOf[unit] = (found.Base, found.Superscript);
            }
        }

        // Encadeamento: quem continua na mesma faixa de um script já atribuído (x^{2+2}) entra nele.
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (Unit unit in units)
            {
                if (unit.OnBaseline || scriptOf.ContainsKey(unit) || scriptOf.Values.Any(v => v.Base == unit) || prescripts.ContainsKey(unit))
                {
                    continue;
                }

                foreach ((Unit script, (Unit baseUnit, bool superscript)) in scriptOf.ToList())
                {
                    bool sameBand = unit.Bounds.VerticalOverlapRatio(script.Bounds) >= 0.4
                        || Math.Abs(unit.Bounds.CenterY - script.Bounds.CenterY) <= 0.5 * script.Bounds.Height;
                    bool adjacent = unit.Bounds.Left >= script.Bounds.Left
                        && unit.Bounds.Left - script.Bounds.Right <= 0.6 * baseUnit.Bounds.Height
                        // Nada da linha no caminho: o "g" de "CO₂(g)" não pula o parêntese para entrar no índice.
                        && !units.Any(o => o != unit && o != script && !scriptOf.ContainsKey(o)
                            && o.Bounds.CenterX > script.Bounds.Right && o.Bounds.CenterX < unit.Bounds.Left);
                    // Em química, o algarismo colado a um índice continua o número dele (o "2" de "H₁₂").
                    bool chemistryDigits = chemistry && !superscript && unit.IsNumberLike && script.IsNumberLike
                        && !units.Any(o => o != unit && o != script
                            && o.Bounds.CenterX > script.Bounds.CenterX && o.Bounds.CenterX < unit.Bounds.CenterX);
                    if (sameBand && adjacent && (chemistryDigits || ScriptRelation(unit, baseUnit, checkHorizontal: false) == superscript))
                    {
                        scriptOf[unit] = (baseUnit, superscript);
                        grew = true;
                        break;
                    }
                }
            }
        }

        // Operador (+, −) em expoente só seguido de outro símbolo do mesmo expoente (x⁻², e⁻ˣ) ou pequeno e
        // bem alto numa fórmula química (carga de íon: Na⁺); em índice, só entre símbolos do mesmo índice (xᵢ₊₁). Sem isso, um
        // "+" ou "−" da própria linha, escrito um pouco acima ou abaixo, viraria script do vizinho.
        foreach ((Unit unit, (Unit baseUnit, bool superscript)) in scriptOf.ToList())
        {
            if (!unit.IsOperatorShape)
            {
                continue;
            }

            bool Partner(Unit other, bool right) => other != unit && !other.IsOperatorShape
                && scriptOf.TryGetValue(other, out (Unit Base, bool Superscript) s) && s.Base == baseUnit && s.Superscript == superscript
                && (right ? other.Bounds.CenterX > unit.Bounds.CenterX : other.Bounds.CenterX < unit.Bounds.CenterX);
            bool followed = scriptOf.Keys.Any(other => Partner(other, right: true));
            bool preceded = scriptOf.Keys.Any(other => Partner(other, right: false));
            bool charge = chemistry && superscript && unit.Bounds.Height <= 0.5 * baseUnit.Bounds.Height
                && unit.Bounds.Bottom < baseUnit.Bounds.CenterY;
            if (superscript ? !(followed || charge) : !(followed && preceded))
            {
                scriptOf.Remove(unit);
            }
        }

        // Uma base que é ela mesma script de outra não recebe scripts (sem aninhamento na etapa 1). O expoente
        // escrito logo depois de um índice passa para a base dos dois, se a geometria permitir: a carga de
        // "SO₄²⁻" e o "2" de "x₁²".
        foreach (Unit unit in scriptOf.Keys.ToList())
        {
            if (scriptOf.TryGetValue(scriptOf[unit].Base, out (Unit Base, bool Superscript) outer))
            {
                if (ScriptRelation(unit, outer.Base, checkHorizontal: false) is bool superscript && superscript != outer.Superscript)
                {
                    scriptOf[unit] = (outer.Base, superscript);
                }
                else
                {
                    scriptOf.Remove(unit);
                }
            }
        }

        var items = units.Where(u => !scriptOf.ContainsKey(u) && !prescripts.ContainsKey(u))
            .OrderBy(u => u.Bounds.Left)
            .Select(u => new RowItem(u))
            .ToList();
        foreach (RowItem item in items)
        {
            foreach ((Unit script, (Unit baseUnit, bool superscript)) in scriptOf.OrderBy(s => s.Key.Bounds.Left))
            {
                if (baseUnit == item.Unit)
                {
                    (superscript ? item.Superscripts : item.Subscripts).Add(script);
                }
            }

            foreach ((Unit script, (Unit baseUnit, bool superscript)) in prescripts.OrderBy(s => s.Key.Bounds.Left))
            {
                if (baseUnit == item.Unit)
                {
                    (superscript ? item.PreSuperscripts : item.PreSubscripts).Add(script);
                }
            }
        }

        return items;
    }

    /// <summary>
    /// Caixa da letra até a linha de base: a perna do y, do g e do q (perto de 40% da altura) não conta, senão o "+" de
    /// "y+3" fica alto o bastante para parecer expoente. O "p" fica de fora: pode ser um "P", que não desce.
    /// </summary>
    private static Bounds WithoutDescender(Unit unit)
    {
        if (unit.LineBox is { } line)
        {
            return line;
        }

        Bounds b = unit.Bounds;
        return unit.HasDescender && ValueOf(unit) != "p" ? new Bounds(b.Left, b.Top, b.Right, b.Bottom - (0.4 * b.Height)) : b;
    }

    /// <summary>
    /// Algarismo escrito logo depois de uma letra: em fórmula é quase sempre índice ou expoente dela (o coeficiente vem
    /// antes). Decide pelo centro em relação ao da letra; no meio, ou do tamanho da linha, fica como está.
    /// </summary>
    private static (Unit Base, bool Superscript)? DigitAfterLetter(Unit digit, List<Unit> units)
    {
        if (digit.Node is not null || ValueOf(digit) is not [char d] || !char.IsAsciiDigit(d))
        {
            return null;
        }

        Bounds u = digit.Bounds;
        Unit? before = units.Where(o => o != digit && o.Bounds.CenterX < u.CenterX && o.Bounds.Right <= u.CenterX
            && o.Bounds.Bottom > u.Top - (0.5 * u.Height) && o.Bounds.Top < u.Bottom + (0.5 * u.Height)).MaxBy(o => o.Bounds.Right);
        // "Cl₂", "Al₂": o "l" chega do modelo como "1", logo depois de um C ou de um A e do tamanho dele.
        bool chemicalL = before is not null && ValueOf(before) == "1" && units.Any(o => ValueOf(o) is "c" or "C" or "A"
            && o.Bounds.CenterX < before.Bounds.CenterX && before.Bounds.Left - o.Bounds.Right <= 0.4 * o.Bounds.Height
            && before.Bounds.Height >= 0.85 * o.Bounds.Height);
        if (before is null || !before.CanCarryScripts || (!chemicalL && (ValueOf(before) is not [char letter] || !char.IsLetter(letter))))
        {
            return null;
        }

        Bounds b = WithoutDescender(before);
        double middle = (b.Top + b.Bottom) / 2;
        if (u.Left - b.Right > 0.6 * b.Height)
        {
            return null;
        }

        return u.CenterY < middle - (0.15 * b.Height) && u.Bottom < b.Bottom - (0.2 * b.Height) ? (before, true)
            : u.CenterY > middle + (0.1 * b.Height) && u.Height <= 1.1 * b.Height ? (before, false)
            : null;
    }

    /// <summary>Verdadeiro para expoente, falso para índice, nulo se a unidade não é script da base.</summary>
    private static bool? ScriptRelation(Unit unit, Unit baseUnit, bool checkHorizontal = true)
    {
        Bounds u = unit.Bounds;
        Bounds b = WithoutDescender(baseUnit);
        bool toTheRight = u.CenterX > b.CenterX && (!checkHorizontal || u.Left - b.Right <= 0.6 * b.Height);
        if (!toTheRight)
        {
            return null;
        }

        // Expoentes e índices são escritos menores que a base. Uma letra minúscula ao lado de um
        // algarismo (o "x" de "2x", ~80% da altura) não é índice; o "2" de "H₂" (~60%) é.
        bool thin = unit.IsOperatorShape;

        if ((thin || u.Height <= 0.85 * b.Height)
            && u.CenterY < b.Top + (0.3 * b.Height) && u.Bottom < b.CenterY + (0.15 * b.Height))
        {
            return true;
        }

        // Claramente elevado (centro acima do topo da base, fundo no terço de cima): é expoente mesmo
        // sem ser menor. Com o mouse, o "2" de "x²" sai muitas vezes do tamanho do próprio "x".
        if (u.Height <= 1.2 * b.Height && u.CenterY < b.Top + (0.1 * b.Height) && u.Bottom < b.Top + (0.35 * b.Height))
        {
            return true;
        }

        // Índice desce abaixo da linha de base; uma letra minúscula ao lado de um algarismo
        // (o "x" de "2x") é mais baixa, mas fica apoiada na mesma linha. Depois de uma letra, um índice
        // bem menor que ela também vale apoiado na linha (o "m" de "Vm", o "0" de "V0"); depois de um
        // algarismo, não: "2x" é coeficiente.
        // Algarismo quase nunca tem índice: depois dele, só vale um índice que desce bem abaixo da linha
        // (um "x" escrito um pouco mais baixo em "2x" continua coeficiente).
        bool descends = u.Bottom > b.Bottom + ((baseUnit.IsNumberLike ? 0.3 : 0.15) * b.Height);
        bool smallOnBaseline = !baseUnit.IsNumberLike && u.Height <= SmallSubscriptRatio * b.Height;
        if ((thin || u.Height <= 0.75 * b.Height)
            && u.CenterY > b.Bottom - (0.3 * b.Height) && u.Top > b.CenterY - (0.15 * b.Height)
            && (descends || smallOnBaseline))
        {
            return false;
        }

        // Depois de uma letra, um símbolo que desce claramente abaixo da linha é índice com até 90% da
        // altura dela (o "0" de "V₀" escrito grande). Letras com perna (y, g, p, q) descem por natureza:
        // só contam se começarem bem abaixo do meio da base (o "y" de "Vy" é produto, não índice).
        bool clearlyBelow = u.Bottom > b.Bottom + (0.25 * b.Height) && u.Top > b.CenterY - (0.1 * b.Height);
        bool startsLow = !unit.HasDescender || u.Top > b.CenterY + (0.15 * b.Height);
        if (!baseUnit.IsNumberLike && !thin && u.Height <= 0.9 * b.Height && clearlyBelow && startsLow)
        {
            return false;
        }

        return null;
    }

    private static MathNode BuildItem(RowItem item, RowItem? previous, RowItem? next)
    {
        MathNode node = item.Unit.Node ?? SymbolFor(item, previous, next);
        if (item.Superscripts.Count > 0 || item.Subscripts.Count > 0)
        {
            node = new ScriptNode(
                node,
                item.Superscripts.Count > 0 ? ParseRow(item.Superscripts) : null,
                item.Subscripts.Count > 0 ? ParseRow(item.Subscripts) : null);
        }

        return item.PreSuperscripts.Count == 0 && item.PreSubscripts.Count == 0
            ? node
            : new PrescriptNode(
                node,
                item.PreSuperscripts.Count > 0 ? ParseRow(item.PreSuperscripts) : null,
                item.PreSubscripts.Count > 0 ? ParseRow(item.PreSubscripts) : null);
    }

    /// <summary>
    /// Índices à esquerda (isótopos, ¹⁴₆C): algarismos pequenos logo à esquerda de uma letra, em cima (número
    /// de massa) ou embaixo (número atômico), sem nada perto à esquerda deles que pudesse recebê-los como
    /// índice ou expoente: o "2" de "H₂O", o "6" de "C₆H₁₂O₆" e o "2" de "x²y" continuam com o anterior. O
    /// número atômico (embaixo) só vale junto com o de massa (em cima), como na notação de isótopo.
    /// </summary>
    private static Dictionary<Unit, (Unit Base, bool Superscript)> FindPrescripts(List<Unit> units)
    {
        var result = new Dictionary<Unit, (Unit Base, bool Superscript)>();
        List<Unit> ordered = [.. units.OrderBy(u => u.Bounds.Left)];
        foreach (Unit letter in ordered.Where(u => u.Node is null && ValueOf(u) is [char c] && (char.IsAsciiLetter(c) || c == '0')))
        {
            Bounds l = letter.Bounds;
            double h = l.Height;
            foreach (bool superscript in new[] { true, false })
            {
                var digits = new List<Unit>();
                double edge = l.Left;
                while (ordered.Where(u => u != letter && u.Node is null && IsDigitUnit(u) && !result.ContainsKey(u) && !digits.Contains(u)
                        && u.Bounds.Height <= 0.6 * h && u.Bounds.Right <= edge + (0.1 * h)
                        && edge - u.Bounds.Right <= (digits.Count == 0 ? 0.5 : 0.3) * h
                        && (superscript ? u.Bounds.Bottom <= l.Top + (0.5 * h) : u.Bounds.Top >= l.Top + (0.5 * h)))
                    .MaxBy(u => u.Bounds.Right) is { } next)
                {
                    digits.Add(next);
                    edge = next.Bounds.Left;
                }

                if (digits.Count == 0)
                {
                    continue;
                }

                Bounds span = Span(digits);
                Unit? before = ordered.Where(u => u != letter && !digits.Contains(u) && !result.ContainsKey(u) && u.Bounds.CenterX < span.Left)
                    .MaxBy(u => u.Bounds.Right);
                bool free = before is null || before.IsOperatorShape || before.IsNeverScript || span.Left - before.Bounds.Right > 0.6 * h;

                // O isótopo sempre mostra o número de massa em cima; o atômico sozinho, embaixo, não se usa.
                bool hasMass = superscript || result.Any(r => r.Value.Base == letter && r.Value.Superscript);
                if (free && hasMass)
                {
                    foreach (Unit digit in digits)
                    {
                        result[digit] = (letter, superscript);
                    }
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Letras que só diferem da maiúscula pelo tamanho (c, k, p, s, u, v, w, z) chegam do modelo como minúsculas (ou
    /// como a pessoa as ensinou). A caixa sai da linha: o "p" e o "y" minúsculos descem abaixo da linha de base, e a
    /// maiúscula não (nas 40 pessoas "trn" da UJI, 99% do "p" e 91% do "y"); nas outras, vale a altura em relação aos
    /// algarismos e maiúsculas, às minúsculas, ou ao próprio índice ("Vm", "V0"). Sem referência, fica a leitura.
    /// </summary>
    private static void ChooseCaseBySize(List<RowItem> items)
    {
        foreach (RowItem item in items)
        {
            Unit unit = item.Unit;
            if (unit.ForcedLabel is not null || unit.Node is not null || unit.Shape is not { Length: 1 } shape
                || char.ToLowerInvariant(shape[0]) is var letter && letter != 'y' && !CaseBySizeLetters.Contains(letter)
                || unit.Candidates.IsEmpty || !unit.Candidates[0].HasProbability)
            {
                continue;
            }

            Bounds[] tall = [.. items.Where(o => o != item && IsTallReference(o.Unit)).Select(o => o.Unit.Bounds)];
            Bounds[] small = [.. items.Where(o => o != item && IsSmallReference(o.Unit, forHeight: true)).Select(o => o.Unit.Bounds)];
            Bounds[] baseline = [.. items.Where(o => o != item && IsSmallReference(o.Unit, forHeight: false)).Select(o => o.Unit.Bounds)];
            bool? upper = letter is 'p' or 'y' ? AboveBaseline(unit.Bounds, tall, baseline, unit.UppercaseThreshold) : null;
            if (letter == 'y')
            {
                // O modelo já separa o y do Y pelo desenho: a linha de base só corrige o "Y" que desce abaixo dela.
                item.Value = upper is false ? "y" : item.Value;
                continue;
            }

            // Só o índice serve de referência: o expoente é pequeno em qualquer caixa (v² não vira V²).
            double height = unit.Bounds.Height;
            double[] scripts = [.. item.Subscripts.Select(s => s.Bounds.Height)];
            upper ??= tall.Length > 0 ? height >= (unit.UppercaseThreshold ?? Profile.CaseSizes.General) * Median([.. tall.Select(b => b.Height)])
                : small.Length > 0 ? height >= UppercaseOfSmall * Median([.. small.Select(b => b.Height)])
                : scripts.Length > 0 && char.IsAsciiLetterLower(shape[0]) ? height >= UppercaseOfScript * scripts.Max()
                : null;
            if (upper is { } isUpper)
            {
                item.Value = (isUpper ? char.ToUpperInvariant(letter) : letter).ToString();
            }
        }
    }

    /// <summary>A letra termina na linha de base das vizinhas (maiúscula) ou desce abaixo dela; nulo sem referência.</summary>
    private static bool? AboveBaseline(Bounds letter, Bounds[] tall, Bounds[] small, double? threshold)
    {
        Bounds[] line = tall.Length > 0 ? tall : small;
        if (line.Length == 0)
        {
            return null;
        }

        double digit = Median([.. line.Select(b => b.Height)]) * (tall.Length > 0 ? 1 : UppercaseOfSmall);
        return Profile.CaseSizes.Rise(letter.Bottom, Median([.. line.Select(b => b.Bottom)]), digit) > (threshold ?? Profile.CaseSizes.GeneralRise);
    }

    // Letras que só diferem da maiúscula pelo tamanho (o "x" fica sempre minúsculo: é a variável).
    private static readonly HashSet<char> CaseBySizeLetters = ['c', 'k', 'p', 's', 'u', 'v', 'w', 'z'];

    // Algarismos, maiúsculas e minúsculas com haste: altura de maiúscula. O Δ fica de fora (é escrito pequeno), e o
    // "f" também: muita gente o faz descendo abaixo da linha.
    private static bool IsTallReference(Unit unit) => unit.Node is null && (unit.ForcedLabel ?? unit.Shape) is { Length: 1 } s
        && IsTallShape(s[0])
        && (unit.ForcedLabel is not null || !CaseBySizeLetters.Contains(char.ToLowerInvariant(s[0])) && s[0] != 'Y');

    /// <summary>
    /// Algarismos, maiúsculas e as minúsculas de haste alta (não as gregas: o Δ costuma sair pequeno). O "t" fica de fora: a haste dele é curta
    /// em muita letra (na da pessoa, mais baixa que o "v" ao lado).
    /// </summary>
    internal static bool IsTallShape(char c) => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c) || "bdhl".Contains(c);

    // Minúsculas sem haste nem perna: altura de x e linha de base. Para a altura, as que mudam de caixa pelo tamanho
    // (c, s, u, v, w, z) não servem de régua: a caixa delas é justamente o que está em dúvida. A linha de base não muda
    // com a caixa, então para ela servem todas.
    private static bool IsSmallReference(Unit unit, bool forHeight) => unit.Node is null && (unit.ForcedLabel ?? unit.Shape) is { Length: 1 } s
        && (forHeight ? "aemnorx" : "acemnorsuvwxz").Contains(s[0]);

    private const double UppercaseOfSmall = 1.45;
    private const double UppercaseOfScript = 2.0;

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private static SymbolNode SymbolFor(RowItem item, RowItem? previous, RowItem? next)
    {
        Unit unit = item.Unit;
        if (unit.ForcedLabel is { } label)
        {
            return SymbolRoles.NumberSetLetter(label) is { } forcedSet
                ? new SymbolNode(forcedSet, SymbolRole.NumberSet, unit.Strokes)
                : new SymbolNode(label, RoleOf(label), unit.Strokes);
        }

        if (item.Value is { } cased)
        {
            return new SymbolNode(cased, item.Role ?? RoleOf(cased), unit.Strokes);
        }

        (string value, SymbolRole role) = unit.Shape switch
        {
            ShapeClasses.X => ("x", SymbolRole.Identifier),
            ShapeClasses.HorizontalLine => ("−", SymbolRole.Operator),
            ShapeClasses.Plus => ("+", SymbolRole.Operator),
            ShapeClasses.EqualsSign or EqualsCombined => ("=", SymbolRole.Relation),
            ShapeClasses.ArrowRight => ("→", SymbolRole.Arrow),
            ShapeClasses.ArrowLeft => ("←", SymbolRole.Arrow),
            ShapeClasses.HarpoonRight => ("⇀", SymbolRole.Arrow),
            ShapeClasses.HarpoonLeft => ("↽", SymbolRole.Arrow),
            ShapeClasses.Dot => ("·", SymbolRole.Operator),
            Equilibrium => (Equilibrium, SymbolRole.Arrow),
            { } digit when ShapeClasses.IsDigit(digit) => (digit, SymbolRole.Digit),
            // Conjunto numérico (ℝ): a letra, com o papel de conjunto.
            { } set when SymbolRoles.NumberSetLetter(set) is { } letter => (letter, SymbolRole.NumberSet),
            // Modelo neural: o rótulo já é o significado (letras, Δ, ≤...).
            { } meaning => (meaning, RoleOf(meaning)),
            _ => ("?", SymbolRole.Other),
        };

        return new SymbolNode(value, role, unit.Strokes);
    }

    /// <summary>Papel do símbolo: a mesma regra da entrada digitada (<see cref="SymbolRoles"/>).</summary>
    internal static SymbolRole RoleOf(string label) => SymbolRoles.Of(label);

    /// <summary>
    /// Reticências: três ou mais pontos pequenos em fila, perto uns dos outros e sem nada entre eles (os pontos
    /// de "1·2·3" têm algarismos no meio e continuam multiplicação).
    /// </summary>
    private static List<Unit> CombineEllipsis(List<Unit> units)
    {
        double typical = TypicalHeight(units);
        List<Unit> dots = [.. units.Where(u => u.Node is null && u.ForcedLabel is null && u.Shape == ShapeClasses.Dot
            && Math.Max(u.Bounds.Width, u.Bounds.Height) <= 0.35 * typical).OrderBy(u => u.Bounds.Left)];
        bool Neighbors(Unit a, Unit b) => b.Bounds.Left - a.Bounds.Right <= 0.6 * typical
            && Math.Abs(b.Bounds.CenterY - a.Bounds.CenterY) <= 0.2 * typical
            && !units.Any(u => u != a && u != b && u.Bounds.CenterX > a.Bounds.Right && u.Bounds.CenterX < b.Bounds.Left);
        static double Gap(Unit a, Unit b) => b.Bounds.CenterX - a.Bounds.CenterX;
        var result = new List<Unit>(units);
        for (int i = 0; i + 2 < dots.Count;)
        {
            // Pontos com espaçamento regular: a vírgula antes das reticências ("2, …") fica mais longe e fica de fora.
            int j = i;
            while (j + 1 < dots.Count && Neighbors(dots[j], dots[j + 1])
                && (j == i || (Gap(dots[j], dots[j + 1]) <= 1.6 * Gap(dots[j - 1], dots[j]) && Gap(dots[j - 1], dots[j]) <= 1.6 * Gap(dots[j], dots[j + 1]))))
            {
                j++;
            }

            if (j - i < 2)
            {
                i++;
                continue;
            }

            if (j - i >= 2)
            {
                Unit ellipsis = dots[i];
                for (int k = i + 1; k <= j; k++)
                {
                    ellipsis = Unit.Combine(ellipsis, dots[k], "…");
                }

                result.RemoveAll(u => dots[i..(j + 1)].Contains(u));
                result.Add(ellipsis);
                i = j + 1;
            }
            else
            {
                i++;
            }
        }

        return result;
    }

    /// <summary>
    /// Matriz: dois delimitadores altos (1,6 símbolo ou mais) e estreitos, um de cada lado, com a escrita entre
    /// eles arrumada em duas ou mais linhas e em colunas. O da esquerda lido como "[", "(" ou traço vertical
    /// ("1", que o modelo não separa de "|"); o da direita como "]", ")" ou traço vertical; dois traços são o
    /// determinante. Linhas e colunas saem das faixas vazias da escrita, e toda célula precisa ter algo. Com
    /// uma barra de fração dentro (que juntaria linhas) ou uma célula vazia, a escrita fica como está.
    /// </summary>
    private static List<Unit> ExtractMatrices(List<Unit> units)
    {
        var remaining = new List<Unit>(units);

        // Mediana de baixo: com poucas células ((n p)), os dois delimitadores altos são metade das unidades.
        double[] heights = [.. units.Where(u => !u.IsOperatorShape).Select(u => u.Bounds.Height).Order()];
        double typical = heights.Length == 0 ? TypicalHeight(units) : heights[(heights.Length - 1) / 2];
        foreach (Unit left in units.Where(u => DelimiterOf(u, typical, opening: true) is not null).OrderBy(u => u.Bounds.Left))
        {
            if (!remaining.Contains(left))
            {
                continue;
            }

            Bounds l = left.Bounds;
            Unit? right = remaining
                .Where(u => u != left && u.Bounds.Left > l.Right && DelimiterOf(u, typical, opening: false) is not null
                    && l.VerticalOverlapRatio(u.Bounds) >= 0.7)
                .MinBy(u => u.Bounds.Left);
            if (right is null)
            {
                continue;
            }

            Bounds r = right.Bounds;
            double top = Math.Max(l.Top, r.Top) - (0.1 * typical), bottom = Math.Min(l.Bottom, r.Bottom) + (0.1 * typical);
            List<Unit> content = [.. remaining.Where(u => u != left && u != right
                && u.Bounds.CenterX > l.Right && u.Bounds.CenterX < r.Left && u.Bounds.CenterY > top && u.Bounds.CenterY < bottom)];
            if (Grid(content, typical) is not { } grid)
            {
                continue;
            }

            MatrixDelimiter opening = DelimiterOf(left, typical, opening: true)!.Value;
            MatrixDelimiter closing = DelimiterOf(right, typical, opening: false)!.Value;
            MatrixDelimiter kind = opening == closing || closing == MatrixDelimiter.Bars ? opening
                : opening == MatrixDelimiter.Bars ? closing : opening;

            // Dois em cima um do outro entre parênteses é o número binomial (n p); entre colchetes, matriz coluna.
            MathNode node = kind == MatrixDelimiter.Parentheses && grid is [[var upper], [var lower]]
                ? new BinomialNode(ParseRow(upper), ParseRow(lower), left.Strokes, right.Strokes)
                : new MatrixNode(
                    [.. grid.Select(row => (ImmutableArray<MathNode>)[.. row.Select(cell => ParseRow(cell))])],
                    kind,
                    left.Strokes,
                    right.Strokes);
            remaining.RemoveAll(u => u == left || u == right || content.Contains(u));
            remaining.Add(Unit.FromNode(node, Span([left, right, .. content])));
        }

        return remaining;
    }

    /// <summary>Tipo de delimitador alto e estreito que a unidade pode ser, pelas três primeiras leituras.</summary>
    private static MatrixDelimiter? DelimiterOf(Unit unit, double typical, bool opening)
    {
        Bounds b = unit.Bounds;
        if (unit.Node is not null || b.Height < 1.6 * typical || b.Width > 0.5 * b.Height)
        {
            return null;
        }

        IEnumerable<string?> readings = unit.ForcedLabel is { } forced ? [forced] : unit.Candidates.Where(c => !c.IsJunk).Take(3).Select(c => c.ShapeClass);
        foreach (string? reading in readings)
        {
            MatrixDelimiter? kind = (reading, opening) switch
            {
                ("[", true) or ("]", false) => MatrixDelimiter.Brackets,
                ("(", true) or (")", false) => MatrixDelimiter.Parentheses,
                ("1" or "|" or "l" or "I", _) => MatrixDelimiter.Bars,
                _ => null,
            };
            if (kind is not null)
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>
    /// Escrita arrumada em grade: linhas pelas faixas vazias na vertical, colunas pelas faixas vazias na
    /// horizontal (folga de meio símbolo dentro de uma célula). Nulo se for uma linha só, se alguma célula
    /// ficar vazia ou se houver uma barra de fração.
    /// </summary>
    private static List<List<List<Unit>>>? Grid(List<Unit> content, double typical)
    {
        if (content.Count < 2 || content.Any(bar => bar.CouldBeBar
            && content.Any(u => u != bar && u.Bounds.CenterX >= bar.Bounds.Left && u.Bounds.CenterX <= bar.Bounds.Right && u.Bounds.Bottom <= bar.Bounds.CenterY)
            && content.Any(u => u != bar && u.Bounds.CenterX >= bar.Bounds.Left && u.Bounds.CenterX <= bar.Bounds.Right && u.Bounds.Top >= bar.Bounds.CenterY)))
        {
            return null;
        }

        List<(double Start, double End)> rows = Bands(content.Select(u => (u.Bounds.Top, u.Bounds.Bottom)), 0.15 * typical);
        List<(double Start, double End)> columns = Bands(content.Select(u => (u.Bounds.Left, u.Bounds.Right)), 0.5 * typical);
        if (rows.Count < 2)
        {
            return null;
        }

        var grid = rows.Select(row => columns.Select(column => content.Where(u =>
            u.Bounds.CenterY >= row.Start && u.Bounds.CenterY <= row.End
            && u.Bounds.CenterX >= column.Start && u.Bounds.CenterX <= column.End).ToList()).ToList()).ToList();
        return grid.All(row => row.All(cell => cell.Count > 0)) ? grid : null;
    }

    /// <summary>Junta intervalos que se cruzam ou ficam a menos de <paramref name="gap"/> um do outro.</summary>
    private static List<(double Start, double End)> Bands(IEnumerable<(double Start, double End)> intervals, double gap)
    {
        var bands = new List<(double Start, double End)>();
        foreach ((double start, double end) in intervals.OrderBy(i => i.Start))
        {
            if (bands.Count > 0 && start <= bands[^1].End + gap)
            {
                bands[^1] = (bands[^1].Start, Math.Max(bands[^1].End, end));
            }
            else
            {
                bands.Add((start, end));
            }
        }

        return bands;
    }

    /// <summary>
    /// Condições de uma seta (de reação): o que está escrito pequeno logo acima (Δ, luz) ou logo abaixo
    /// (catalisador, Pt) de uma seta, dentro da largura dela, vai para cima ou para baixo da seta. A unidade
    /// nova fica com a caixa da seta, para o resto da linha não mudar de altura.
    /// </summary>
    private static List<Unit> ExtractArrowConditions(List<Unit> units)
    {
        var remaining = new List<Unit>(units);
        double typical = TypicalHeight(units);
        foreach (Unit arrow in units.Where(u => u.Node is null
            && (u.ForcedLabel ?? u.Shape) is ShapeClasses.ArrowRight or ShapeClasses.ArrowLeft or Equilibrium or "⇌"))
        {
            Bounds a = arrow.Bounds;
            bool Within(Unit u) => u != arrow && u.Bounds.CenterX >= a.Left && u.Bounds.CenterX <= a.Right
                && u.Bounds.Height <= 0.8 * typical;
            List<Unit> over = [.. remaining.Where(u => Within(u) && u.Bounds.Bottom <= a.CenterY && a.Top - u.Bounds.Bottom <= 0.8 * typical)];
            List<Unit> under = [.. remaining.Where(u => Within(u) && u.Bounds.Top >= a.CenterY && u.Bounds.Top - a.Bottom <= 0.8 * typical)];

            // Condição tem algo além de operadores: um traço solto perto da seta é outra coisa (o "=" mal lido
            // como "←" e "−", visto no treino em 10/12/2026).
            over = over.Any(u => !u.IsOperatorShape) ? over : [];
            under = under.Any(u => !u.IsOperatorShape) ? under : [];
            if (over.Count == 0 && under.Count == 0)
            {
                continue;
            }

            string symbol = (arrow.ForcedLabel ?? arrow.Shape) switch
            {
                ShapeClasses.ArrowRight => "→",
                ShapeClasses.ArrowLeft => "←",
                _ => "⇌",
            };
            var node = new StackNode(
                new SymbolNode(symbol, SymbolRole.Arrow, arrow.Strokes),
                over.Count > 0 ? ParseRow(over) : null,
                under.Count > 0 ? ParseRow(under) : null);
            remaining.RemoveAll(u => u == arrow || over.Contains(u) || under.Contains(u));
            remaining.Add(Unit.FromNode(node, a));
        }

        return remaining;
    }

    /// <summary>
    /// Barra ou seta logo acima de letras ou algarismos vira acento: seta (lida como "→" ou "⇀") é vetor, F⃗;
    /// traço horizontal é barra, x̄, AB̄, 0,3̄. A marca precisa ser achatada, cobrir a base na horizontal sem
    /// passar muito dela e ficar perto do alto da base (frações já saíram antes). A unidade nova fica com a
    /// caixa da base, para índice e expoente se prenderem a ela como a uma letra (F⃗₁, v⃗₀).
    /// </summary>
    private static List<Unit> ExtractAccents(List<Unit> units)
    {
        var remaining = new List<Unit>(units);
        foreach (Unit mark in units.Where(u => u.Node is null && u.ForcedLabel is null
            && (u.IsDash || u.Shape is ShapeClasses.ArrowRight or ShapeClasses.HarpoonRight or "⌒")))
        {
            if (!remaining.Contains(mark))
            {
                continue;
            }

            Bounds m = mark.Bounds;
            List<Unit> below = [.. remaining.Where(u => u != mark && u.Node is null && !u.IsOperatorShape && !u.IsNeverScript
                && u.Bounds.CenterX >= m.Left - (0.1 * m.Width) && u.Bounds.CenterX <= m.Right + (0.1 * m.Width)
                && u.Bounds.Top >= m.Bottom - (0.25 * u.Bounds.Height) && u.Bounds.Top - m.Bottom <= 0.8 * u.Bounds.Height)];
            if (below.Count == 0)
            {
                continue;
            }

            Bounds span = Span(below);
            double height = below.Max(u => u.Bounds.Height);
            bool sameLine = below.All(u => Math.Abs(u.Bounds.Bottom - span.Bottom) <= 0.5 * height);
            bool flat = m.Height <= 0.5 * height;
            bool fits = m.Width >= 0.5 * span.Width && m.Width <= (2.5 * span.Width) + (0.5 * height);
            if (!sameLine || !flat || !fits)
            {
                continue;
            }

            AccentKind kind = mark.IsDash ? AccentKind.Bar : mark.Shape == "⌒" ? AccentKind.Arc : AccentKind.Arrow;
            var node = new AccentNode(ParseRow(below), kind, mark.Strokes);
            remaining.RemoveAll(u => u == mark || below.Contains(u));
            remaining.Add(Unit.FromNode(node, span));
        }

        return remaining;
    }

    /// <summary>
    /// Vírgula decimal e grau, pela posição (o modelo não tem vírgula, e um círculo pequeno sozinho parece um
    /// zero): uma marca pequena e baixa (lida como ponto, "1", "/" ou parêntese) entre dois algarismos da mesma
    /// linha é a vírgula (o Brasil escreve
    /// 3,14); um círculo pequeno e redondo no alto, logo depois de um algarismo, é o grau (30°). Um zero de
    /// expoente comum (2⁰) é maior que a metade do algarismo ou mais alto que largo, e continua expoente.
    /// </summary>
    private static List<Unit> MarkDecimalCommasAndDegrees(List<Unit> units)
    {
        List<Unit> ordered = [.. units.OrderBy(u => u.Bounds.Left)];
        var marked = new Dictionary<Unit, Unit>();

        // Linha de base da linha: o pé mediano dos símbolos de tamanho cheio, sem as letras com perna.
        double typical = TypicalHeight(units);
        double[] feet = [.. units.Where(u => u.Node is null && !u.IsOperatorShape && !u.HasDescender && u.Bounds.Height >= 0.6 * typical)
            .Select(u => u.Bounds.Bottom).Order()];
        double? baseline = feet.Length == 0 ? null : feet[feet.Length / 2];
        for (int i = 1; i < ordered.Count; i++)
        {
            Unit unit = ordered[i], left = ordered[i - 1];
            if (unit.Node is not null || unit.ForcedLabel is not null)
            {
                continue;
            }

            Bounds u = unit.Bounds, l = left.Bounds;
            if (IsDigitUnit(left) && i + 1 < ordered.Count && IsDigitUnit(ordered[i + 1]))
            {
                Bounds r = ordered[i + 1].Bounds;
                double h = Math.Max(l.Height, r.Height);
                bool sameLine = l.VerticalOverlapRatio(r) >= 0.5 && Math.Min(l.Height, r.Height) >= 0.6 * h;
                // Com o mouse, a vírgula sai como ponto, tracinho inclinado ou risquinho: o modelo lê ponto, "1",
                // "/" ou parêntese. Operadores e relações ("−", "=") nunca são vírgula.
                bool commaShape = unit.Shape is ShapeClasses.Dot or "1" or "/" or "(" or ")";
                bool small = Math.Max(u.Width, u.Height) <= 0.4 * h;
                bool low = u.Top >= Math.Min(l.Top, r.Top) + (0.5 * h);
                bool between = u.CenterX > l.CenterX && u.CenterX < r.CenterX && r.Left - l.Right <= 0.8 * h;
                if (commaShape && sameLine && small && low && between)
                {
                    marked[unit] = unit.WithShape(",");
                    continue;
                }
            }

            // Vírgula que separa ("a₁, a₂", "1, 2, …"): ponto pequeno na altura da linha de base, logo depois de
            // um operando. O ponto da multiplicação fica no meio da altura.
            bool separator = unit.Shape == ShapeClasses.Dot && baseline is { } foot
                && Math.Max(u.Width, u.Height) <= 0.35 * typical && u.CenterY >= foot - (0.25 * typical)
                && !left.IsOperatorShape && !left.IsNeverScript && u.Left - l.Right <= 0.6 * typical;
            if (separator)
            {
                marked[unit] = unit.WithShape(",");
                continue;
            }

            if (!IsDigitUnit(left))
            {
                continue;
            }

            bool circle = unit.Shape == "0" && u.Height <= 0.45 * l.Height && u.Width >= 0.75 * u.Height;
            // Lido como ponto, só no quarto de cima do algarismo e sem algarismo logo depois: o ponto da
            // multiplicação da pessoa fica a um terço da altura ("2·3", visto no treino em 10/12/2026).
            bool dot = unit.Shape == ShapeClasses.Dot && Math.Max(u.Width, u.Height) <= 0.45 * l.Height
                && u.CenterY <= l.Top + (0.25 * l.Height) && !(i + 1 < ordered.Count && IsDigitUnit(ordered[i + 1]));
            bool high = u.Bottom <= l.Top + (0.5 * l.Height);
            bool next = u.CenterX > l.CenterX && u.Left - l.Right <= 0.6 * l.Height;
            if ((circle || dot) && high && next)
            {
                marked[unit] = unit.WithShape("°");
            }
        }

        return [.. units.Select(u => marked.GetValueOrDefault(u, u))];
    }

    /// <summary>
    /// Módulo: dois traços verticais finos da mesma altura (o modelo lê "1", pois não separa | de 1) que cobrem
    /// na vertical a escrita entre eles viram as barras de |x|. Dentro precisa haver um operando, nenhuma
    /// relação, nenhum outro traço tão alto quanto as barras, e o conteúdo não pode começar com operador (a não
    /// ser o "−") nem terminar com um: "1 + 1" e "12x − 11" continuam números. Se dentro só houver algarismos e
    /// sinais, as barras precisam ser bem mais altas que eles ("|−3|"); senão "1 − 31" viraria módulo.
    /// </summary>
    private static List<Unit> MarkAbsoluteBars(List<Unit> units)
    {
        List<Unit> ordered = [.. units.OrderBy(u => u.Bounds.Left)];
        var bars = new Dictionary<Unit, Unit>();
        for (int i = 0; i < ordered.Count; i++)
        {
            if (!IsThinStem(ordered[i]) || bars.ContainsKey(ordered[i]))
            {
                continue;
            }

            for (int j = i + 2; j < ordered.Count; j++)
            {
                Unit left = ordered[i], right = ordered[j];
                if (!IsThinStem(right))
                {
                    continue;
                }

                List<Unit> inside = ordered[(i + 1)..j];
                Bounds content = Span(inside);
                double barHeight = Math.Min(left.Bounds.Height, right.Bounds.Height);
                bool similar = Math.Abs(left.Bounds.Height - right.Bounds.Height) <= 0.25 * Math.Max(left.Bounds.Height, right.Bounds.Height)
                    && Math.Abs(left.Bounds.Top - right.Bounds.Top) <= 0.25 * barHeight;
                bool covers = new[] { left, right }.All(b => b.Bounds.Top <= content.Top + (0.15 * content.Height)
                    && b.Bounds.Bottom >= content.Bottom - (0.15 * content.Height));
                bool operand = inside.Any(u => !u.IsOperatorShape && !u.IsNeverScript);
                bool relation = inside.Any(u => ValueOf(u) is ShapeClasses.EqualsSign or EqualsCombined or Equilibrium
                    || (ValueOf(u) is { } v && RoleOf(v) is SymbolRole.Relation or SymbolRole.Arrow));
                bool firstOk = !inside[0].IsOperatorShape || inside[0].IsDash;
                bool lastOk = !inside[^1].IsOperatorShape;
                bool innerBar = inside.Any(u => IsThinStem(u) && u.Bounds.Height >= 0.9 * barHeight);
                bool onlyNumbers = inside.All(u => u.IsOperatorShape || IsDigitUnit(u));
                bool tallEnough = !onlyNumbers || barHeight >= 1.15 * content.Height;
                if (similar && covers && operand && !relation && firstOk && lastOk && !innerBar && tallEnough)
                {
                    bars[left] = left.WithShape("|");
                    bars[right] = right.WithShape("|");
                    break;
                }
            }
        }

        return [.. units.Select(u => bars.GetValueOrDefault(u, u))];
    }

    /// <summary>
    /// Barra de "tal que" entre chaves de conjunto ({x ∈ ℝ | x > 2}): o traço vertical fino (lido como "1")
    /// com uma letra ou um conjunto numérico antes e uma letra depois. O "1" de "{1, 2, 3}" continua número.
    /// </summary>
    private static List<Unit> MarkSetBuilderBars(List<Unit> units)
    {
        List<Unit> ordered = [.. units.OrderBy(u => u.Bounds.Left)];
        int open = ordered.FindIndex(u => ValueOf(u) == "{");
        int close = ordered.FindLastIndex(u => ValueOf(u) == "}");
        if (open < 0 || close <= open + 2)
        {
            return units;
        }

        static bool Letter(Unit u) => u.Node is null && ValueOf(u) is [char c] && char.IsLetter(c);
        var bars = new Dictionary<Unit, Unit>();
        for (int i = open + 2; i < close - 1; i++)
        {
            if (IsThinStem(ordered[i]) && Letter(ordered[i - 1]) && Letter(ordered[i + 1])
                && ordered[i].Bounds.Height >= ordered[i + 1].Bounds.Height)
            {
                bars[ordered[i]] = ordered[i].WithShape("|");
            }
        }

        return bars.Count == 0 ? units : [.. units.Select(u => bars.GetValueOrDefault(u, u))];
    }

    private static bool IsDigitUnit(Unit unit) => unit.Node is AccentNode { Base: SymbolNode { Role: SymbolRole.Digit } }
        || (unit.Node is null && (unit.ForcedLabel ?? unit.Shape) is [char c] && char.IsAsciiDigit(c));

    private static bool IsThinStem(Unit unit) => unit.Node is null && unit.ForcedLabel is null && unit.Shape == "1"
        && unit.Strokes.Length == 1 && unit.Bounds.Width <= 0.2 * unit.Bounds.Height;

    /// <summary>
    /// Letras seguidas que formam o nome de uma função (sen, cos, tg, cotg, sec, cossec, log, ln, e as grafias
    /// em inglês) viram um símbolo só, em pé. Só com um argumento depois: "10 g" no fim de uma conta não é
    /// "log". O "o" e o "l" chegam do modelo como "0" e "1" (ele não os separa sem contexto). Expoente ou
    /// índice na última letra passam para a função (sen²x, log₂8).
    /// </summary>
    /// <summary>
    /// Grafias de função reconhecidas na escrita, da mais longa para a mais curta. Só as brasileiras (e as
    /// iguais em inglês): sin, tan, cot e csc ficam para a digitação, porque "csc" apareceria em CsCl.
    /// </summary>
    private static readonly string[] HandwrittenFunctions = ["cossec", "cosec", "cotg", "sen", "cos", "sec", "log", "det", "tg", "ln"];

    /// <summary>Letra que um símbolo lido pode ser num nome de função ("0" é o "o", "1" é o "l").</summary>
    private static char FunctionLetter(char c) => c switch
    {
        '0' => 'o',
        '1' => 'l',
        _ => char.ToLowerInvariant(c),
    };

    private static List<MathNode> MergeFunctionNames(List<MathNode> children)
    {
        var result = new List<MathNode>(children.Count);
        int i = 0;
        while (i < children.Count)
        {
            if (FunctionAt(children, i) is (string meaning, int length))
            {
                SymbolNode[] letters = [.. children.Skip(i).Take(length).Select(c => c as SymbolNode ?? (SymbolNode)((ScriptNode)c).Base)];
                var name = new SymbolNode(meaning, SymbolRole.Function, [.. letters.SelectMany(l => l.Strokes)]);
                result.Add(children[i + length - 1] is ScriptNode scripts ? scripts with { Base = name } : name);
                i += length;
            }
            else
            {
                result.Add(children[i++]);
            }
        }

        return result;
    }

    private static (string Meaning, int Length)? FunctionAt(List<MathNode> children, int start)
    {
        foreach (string spelling in HandwrittenFunctions)
        {
            int end = start + spelling.Length;
            if (end >= children.Count || !IsArgument(children[end]))
            {
                continue;
            }

            bool matches = true;
            for (int k = 0; k < spelling.Length && matches; k++)
            {
                MathNode child = children[start + k];
                SymbolNode? letter = child as SymbolNode
                    ?? (k == spelling.Length - 1 && child is ScriptNode { Base: SymbolNode scripted } ? scripted : null);
                matches = letter is { Role: SymbolRole.Identifier or SymbolRole.Digit, Value: [char c] } && FunctionLetter(c) == spelling[k];
            }

            if (matches)
            {
                return (MathFunctions.MeaningOf(spelling)!, spelling.Length);
            }
        }

        return null;

        static bool IsArgument(MathNode node) => node is not SymbolNode
        {
            Role: SymbolRole.Operator or SymbolRole.Relation or SymbolRole.Arrow,
        } and not SymbolNode { Value: ")" or "]" };
    }

    /// <summary>
    /// Raiz: o "√" com escrita sob o traço de cima vira raiz. O radicando é o que fica à direita da ponta de
    /// baixo do sinal (a do "V") e dentro da altura dele; o índice é o que fica pequeno, à esquerda dessa
    /// ponta e acima do meio do sinal. Raízes maiores primeiro (raiz dentro de raiz). Roda antes das frações:
    /// a raiz de uma fração leva a fração inteira, e uma raiz no numerador vira uma unidade só para a barra.
    /// Sem nada embaixo, o "√" fica como símbolo.
    /// </summary>
    private static List<Unit> ExtractRoots(List<Unit> units)
    {
        var remaining = new List<Unit>(units);
        foreach (Unit sign in units.Where(u => u.IsRadical).OrderByDescending(u => u.Bounds.Width * u.Bounds.Height))
        {
            if (!remaining.Contains(sign))
            {
                continue;
            }

            Bounds b = sign.Bounds;
            double h = b.Height;

            // Sinal em dois traços: a barra que começa na ponta de cima do "V" é parte dele, mesmo se o agrupamento a
            // deixou solta (encostar só pela ponta é ambíguo: o "1" ao lado da barra de fração também encosta).
            Unit? bar = remaining.Where(u => u != sign && u.IsDash && u.Bounds.Width >= 0.4 * h
                && Math.Abs(u.Bounds.Left - b.Right) <= 0.2 * h && Math.Abs(u.Bounds.CenterY - b.Top) <= 0.2 * h).MinBy(u => Math.Abs(u.Bounds.Left - b.Right));
            b = bar is null ? b : b.Union(bar.Bounds);
            double hook = sign.HookX ?? (b.Left + (0.3 * h));
            List<Unit> radicand = [.. remaining.Where(u => u != sign && u != bar
                && u.Bounds.CenterX > hook && u.Bounds.CenterX < b.Right + (0.1 * h)
                && u.Bounds.CenterY > b.Top && u.Bounds.CenterY < b.Bottom + (0.1 * h)
                && u.Bounds.Top >= b.Top - (0.1 * h))];
            if (radicand.Count == 0)
            {
                continue;
            }

            List<Unit> index = [.. remaining.Where(u => u != sign && u != bar && !radicand.Contains(u)
                && u.Bounds.Right <= hook + (0.05 * h) && u.Bounds.Right >= b.Left - (0.1 * h)
                && u.Bounds.Bottom <= b.Top + (0.65 * h) && u.Bounds.Bottom >= b.Top - (0.3 * h)
                && Math.Max(u.Bounds.Width, u.Bounds.Height) <= 0.6 * h)];
            var node = new RootNode(ParseRow(radicand), index.Count == 0 ? null : ParseRow(index), bar is null ? sign.Strokes : [.. sign.Strokes, .. bar.Strokes]);
            remaining.RemoveAll(u => u == sign || u == bar || radicand.Contains(u) || index.Contains(u));
            remaining.Add(Unit.FromNode(node, Span([.. radicand, .. index, sign]).Union(b)));
        }

        return remaining;
    }

    /// <summary>
    /// Traço horizontal com escrita acima e abaixo, dentro da sua largura, vira fração. Barras mais
    /// largas primeiro (frações dentro de frações). Numerador, denominador e barra nunca dividem traços.
    /// Um traço cuja primeira leitura não é "hline", mas que é reto e tem "hline" como alternativa
    /// próxima, também pode ser barra.
    /// </summary>
    private static List<Unit> ExtractFractions(List<Unit> units)
    {
        var remaining = new List<Unit>(units);
        double typicalHeight = TypicalHeight(units);
        foreach (Unit bar in units.Where(u => u.CouldBeBar).OrderByDescending(u => u.Bounds.Width))
        {
            if (!remaining.Contains(bar))
            {
                continue;
            }

            Bounds b = bar.Bounds;
            double tolerance = 0.1 * b.Width;
            bool WithinBar(Unit u) => u.Bounds.CenterX >= b.Left - tolerance && u.Bounds.CenterX <= b.Right + tolerance;

            List<Unit> above = [.. remaining.Where(u => u != bar && WithinBar(u)
                && u.Bounds.CenterY < b.CenterY && b.CenterY - u.Bounds.Bottom <= 2 * typicalHeight && u.Bounds.Bottom <= b.Bottom)];
            List<Unit> below = [.. remaining.Where(u => u != bar && !above.Contains(u) && WithinBar(u)
                && u.Bounds.CenterY > b.CenterY && u.Bounds.Top - b.CenterY <= 2 * typicalHeight && u.Bounds.Top >= b.Top)];

            if (!above.Any(u => !u.IsOperatorShape) || !below.Any(u => !u.IsOperatorShape))
            {
                continue;
            }

            // A barra precisa cobrir a maior parte do que está sobre ela (antes de somar o que passa da ponta).
            double contentWidth = Math.Max(Span(above).Width, Span(below).Width);
            if (b.Width < 0.6 * contentWidth)
            {
                continue;
            }

            // Numerador ou denominador mais largo que a barra (R30): a letra, o algarismo ou a grega que continua a linha
            // de cima (ou de baixo) logo depois da ponta direita, inteira do mesmo lado da barra e na mesma altura,
            // também é dele ("ω = 2π/T" com o π passando da ponta). Traços de operador ficam de fora: o "=" ainda está
            // em dois traços nesta etapa, e o de cima não é numerador.
            Overflow(above, isAbove: true);
            Overflow(below, isAbove: false);

            var node = new FractionNode(ParseRow(above), ParseRow(below), bar.Strokes);
            remaining.RemoveAll(u => u == bar || above.Contains(u) || below.Contains(u));
            remaining.Add(Unit.FromNode(node, Span([.. above, .. below, bar])));

            void Overflow(List<Unit> side, bool isAbove)
            {
                bool grew = true;
                while (grew)
                {
                    grew = false;
                    Bounds span = Span(side);
                    foreach (Unit u in remaining)
                    {
                        if (u == bar || above.Contains(u) || below.Contains(u))
                        {
                            continue;
                        }

                        Bounds ub = u.Bounds;
                        bool sameSide = isAbove ? ub.Bottom <= b.Bottom && ub.Bottom >= b.Top - typicalHeight
                            : ub.Top >= b.Top && ub.Top <= b.Bottom + typicalHeight;
                        double overlap = Math.Min(ub.Bottom, span.Bottom) - Math.Max(ub.Top, span.Top);
                        double gap = ub.Left - span.Right;
                        bool beyondEnd = ub.CenterX > b.Right + tolerance;
                        if (sameSide && beyondEnd && !u.IsNeverScript && !u.IsOperatorShape && u.Node is null
                            && overlap >= 0.5 * Math.Min(ub.Height, span.Height) && gap <= 0.5 * typicalHeight)
                        {
                            side.Add(u);
                            grew = true;
                            break;
                        }
                    }
                }
            }
        }

        return remaining;
    }

    /// <summary>
    /// Junta pares de símbolos desenhados em traços separados, que com o mouse muitas vezes nem se
    /// encostam: meia-seta para a direita sobre meia-seta para a esquerda (ou seta sobre seta oposta)
    /// vira ⇌; dois traços horizontais empilhados viram "="; "&lt;" ou "&gt;" sobre um traço vira "≤" ou "≥";
    /// traço seguido de "&gt;" (ou "&lt;" seguido de traço) na mesma altura vira seta; ponto logo acima de
    /// uma haste vira "i". Roda depois das frações, então a barra de fração já não entra nessas contas.
    /// </summary>
    private static List<Unit> CombinePairs(List<Unit> units)
    {
        var result = new List<Unit>(units);
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int i = 0; i < result.Count && !changed; i++)
            {
                for (int j = 0; j < result.Count && !changed; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }

                    Unit first = result[i];
                    Unit second = result[j];
                    string? combined = CombinationOf(first, second, result);
                    if (combined is null)
                    {
                        continue;
                    }

                    result.Remove(first);
                    result.Remove(second);
                    result.Add(Unit.Combine(first, second, combined));
                    changed = true;
                }
            }
        }

        return result;
    }

    /// <summary>O símbolo formado por <paramref name="first"/> (em cima ou à esquerda) e <paramref name="second"/>, se houver.</summary>
    private static string? CombinationOf(Unit first, Unit second, List<Unit> all)
    {
        if (first.ForcedLabel is not null || second.ForcedLabel is not null || first.Node is not null || second.Node is not null)
        {
            return null;
        }

        return StackedCombination(first, second, all) ?? ArrowCombination(first, second, all) ?? DottedStem(first, second)
            ?? Exclamation(first, second) ?? Exclamation(second, first);
    }

    private static string? StackedCombination(Unit top, Unit bottom, List<Unit> all)
    {
        Bounds a = top.Bounds;
        Bounds b = bottom.Bounds;
        if (a.CenterY >= b.CenterY)
        {
            return null;
        }

        double width = Math.Max(a.Width, b.Width);
        bool nothingBetween = !all.Any(u => u != top && u != bottom && u.Bounds.CenterY > a.CenterY && u.Bounds.CenterY < b.CenterY
            && u.Bounds.HorizontalOverlapRatio(a) > 0 && u.Bounds.HorizontalOverlapRatio(b) > 0);
        bool stacked = a.HorizontalOverlapRatio(b) >= 0.6
            && Math.Min(a.Width, b.Width) >= 0.6 * width
            && b.CenterY - a.CenterY <= 1.5 * width;

        bool equilibrium = stacked
            && (top.Shape is ShapeClasses.HarpoonRight or ShapeClasses.ArrowRight)
            && (bottom.Shape is ShapeClasses.HarpoonLeft or ShapeClasses.ArrowLeft);
        if (equilibrium)
        {
            return Equilibrium;
        }

        // "=": com o mouse, um dos traços sai bem mais curto ou deslocado. Basta metade do traço menor
        // ficar sobre o outro, com pelo menos 30% do comprimento dele, sem nada entre os dois.
        bool loose = a.HorizontalOverlapRatio(b) >= 0.5
            && Math.Min(a.Width, b.Width) >= 0.3 * width
            && b.CenterY - a.CenterY <= 1.5 * width
            && nothingBetween;
        if (loose && top.IsDash && bottom.IsDash)
        {
            return EqualsCombined;
        }

        // "≤" e "≥": o traço de baixo é tão largo quanto o sinal, pelo menos metade dele.
        if (loose && bottom.IsDash && b.Width >= 0.5 * a.Width && top.Shape is "<" or ">")
        {
            return top.Shape == "<" ? "≤" : "≥";
        }

        return null;
    }

    /// <summary>
    /// Seta de dois traços cuja ponta não encosta na haste: "−" seguido de "&gt;" (→) ou "&lt;" seguido de "−" (←),
    /// com a ponta na altura da haste e nada entre os dois. "−&gt;" não aparece em matemática de outro jeito.
    /// </summary>
    private static string? ArrowCombination(Unit left, Unit right, List<Unit> all)
    {
        (Unit shaft, Unit head, string arrow) = (left.Shape, right.Shape) switch
        {
            (ShapeClasses.HorizontalLine, ">") => (left, right, ShapeClasses.ArrowRight),
            ("<", ShapeClasses.HorizontalLine) => (right, left, ShapeClasses.ArrowLeft),
            _ => (left, left, ""),
        };
        if (arrow.Length == 0 || left.Bounds.CenterX >= right.Bounds.CenterX)
        {
            return null;
        }

        Bounds s = shaft.Bounds;
        Bounds h = head.Bounds;
        double gap = right.Bounds.Left - left.Bounds.Right;
        bool level = Math.Abs(h.CenterY - s.CenterY) <= 0.3 * h.Height;
        bool close = gap <= Math.Max(h.Width, 0.5 * h.Height);
        bool flatShaft = s.Height <= 0.5 * h.Height;
        bool nothingBetween = !all.Any(u => u != left && u != right
            && u.Bounds.CenterX > left.Bounds.Right && u.Bounds.CenterX < right.Bounds.Left);
        return level && close && flatShaft && nothingBetween ? arrow : null;
    }

    /// <summary>Ponto logo acima de uma haste ("1", que o modelo junta com l, I e |): é o "i".</summary>
    /// <summary>Ponto logo abaixo de uma haste fina: o "!" do fatorial (o "i" é o ponto em cima).</summary>
    private static string? Exclamation(Unit stem, Unit dot)
    {
        if (dot.Shape != ShapeClasses.Dot || stem.Shape != "1")
        {
            return null;
        }

        // Embaixo da haste, não ao lado: a vírgula de "1, 2" fica na altura do pé do "1", à direita.
        Bounds d = dot.Bounds;
        Bounds t = stem.Bounds;
        bool below = d.CenterY > t.Bottom && d.Top - t.Bottom <= 0.5 * t.Height;
        bool aligned = Math.Abs(d.CenterX - t.CenterX) <= (t.Width / 2) + (0.15 * t.Height);
        bool small = Math.Max(d.Width, d.Height) <= 0.35 * t.Height;
        return below && aligned && small ? "!" : null;
    }

    private static string? DottedStem(Unit dot, Unit stem)
    {
        if (dot.Shape != ShapeClasses.Dot || stem.Shape != "1")
        {
            return null;
        }

        Bounds d = dot.Bounds;
        Bounds t = stem.Bounds;
        bool above = d.Bottom <= t.Top + (0.1 * t.Height) && t.Top - d.Bottom <= t.Height;
        bool aligned = Math.Abs(d.CenterX - t.CenterX) <= 0.35 * t.Height;
        return above && aligned ? "i" : null;
    }

    private static double TypicalHeight(List<Unit> units)
    {
        double[] heights = [.. units.Where(u => !u.IsOperatorShape).Select(u => u.Bounds.Height).Order()];
        return heights.Length == 0 ? units.Max(u => u.Bounds.Width) / 2 : heights[heights.Length / 2];
    }

    private static Bounds Span(IEnumerable<Unit> units) => units.Aggregate(Bounds.Empty, (s, u) => s.Union(u.Bounds));

    private sealed class RowItem(Unit unit)
    {
        public Unit Unit { get; } = unit;

        public List<Unit> Superscripts { get; } = [];

        public List<Unit> Subscripts { get; } = [];

        /// <summary>Índices à esquerda (número de massa em cima, número atômico embaixo).</summary>
        public List<Unit> PreSuperscripts { get; } = [];

        public List<Unit> PreSubscripts { get; } = [];

        /// <summary>Leitura escolhida pela análise da linha (maiúscula pelo tamanho, elemento químico), no lugar da do símbolo.</summary>
        public string? Value { get; set; }

        /// <summary>Papel escolhido pela análise da linha (elemento químico: desenhado reto).</summary>
        public SymbolRole? Role { get; set; }
    }

    private sealed class Unit
    {
        private static readonly HashSet<string> OperatorShapes =
        [
            ShapeClasses.HorizontalLine, ShapeClasses.EqualsSign, ShapeClasses.Plus, ShapeClasses.ArrowRight,
            ShapeClasses.ArrowLeft, ShapeClasses.HarpoonRight, ShapeClasses.HarpoonLeft, Equilibrium, EqualsCombined,
            ShapeClasses.Dot,
        ];

        private Unit(
            Bounds bounds,
            string? shape,
            string? forcedLabel,
            ImmutableArray<StrokeId> strokes,
            MathNode? node,
            ImmutableArray<ShapeCandidate> candidates,
            double? hookX = null)
        {
            HookX = hookX;
            Bounds = bounds;
            Shape = shape;
            ForcedLabel = forcedLabel;
            Strokes = strokes;
            Node = node;
            Candidates = candidates;
        }

        public Bounds Bounds { get; }

        public string? Shape { get; set; }

        public bool Experimental { get; init; }

        public bool OnBaseline { get; set; }

        public Bounds? LineBox { get; set; }

        public string? ContrastCase { get; set; }

        public string? ForcedLabel { get; }

        public ImmutableArray<StrokeId> Strokes { get; }

        /// <summary>Nó já montado (frações e raízes).</summary>
        public MathNode? Node { get; }

        /// <summary>Num sinal de raiz, o x da ponta de baixo do "V" (o ponto mais baixo da tinta).</summary>
        public double? HookX { get; }

        public bool IsRadical => Node is null && (ForcedLabel ?? Shape) == Radical;

        public ImmutableArray<ShapeCandidate> Candidates { get; }

        /// <summary>
        /// Operadores, relações e setas: nunca são base de expoente. Leituras escolhidas pela pessoa
        /// mantêm o papel geométrico do símbolo escolhido.
        /// </summary>
        public bool IsOperatorShape => ForcedLabel is { } label
            ? RoleOf(label) is SymbolRole.Operator or SymbolRole.Relation or SymbolRole.Arrow
            : Shape is not null && (OperatorShapes.Contains(Shape)
                || RoleOf(Shape) is SymbolRole.Operator or SymbolRole.Relation or SymbolRole.Arrow);

        public bool CanCarryScripts => (Node is null || Node is AccentNode) && !IsOperatorShape && (ForcedLabel ?? Shape) is not ("," or "°");

        /// <summary>
        /// Traço reto horizontal: lido como "−", ou como ponto mas achatado (um traço curto do "=" que o
        /// modelo leu como "·").
        /// </summary>
        public bool IsDash => Node is null && (Shape == ShapeClasses.HorizontalLine
            || (Shape == ShapeClasses.Dot && Strokes.Length == 1 && Bounds.Width >= 2 * Bounds.Height && Bounds.Width > 0));

        /// <summary>Letras com perna, que descem abaixo da linha por natureza.</summary>
        public bool HasDescender => (ForcedLabel ?? Shape) is [char c] && "gjpqyβμρ".Contains(c);

        /// <summary>Relações, setas e o ponto da multiplicação: ficam sempre na linha.</summary>
        public bool IsNeverScript => Node is StackNode || (ForcedLabel ?? Shape) is { } value
            && (value is ShapeClasses.Dot or "·" or "," or "°" or ShapeClasses.EqualsSign or EqualsCombined or Equilibrium
                    or ShapeClasses.ArrowRight or ShapeClasses.ArrowLeft or ShapeClasses.HarpoonRight or ShapeClasses.HarpoonLeft
                || RoleOf(value) is SymbolRole.Relation or SymbolRole.Arrow);

        public bool IsNumberLike => Node is FractionNode or RootNode
            || (ForcedLabel ?? Shape) is { } s && s.All(char.IsAsciiDigit);

        /// <summary>
        /// Pode ser barra de fração: lido como "hline", ou reto e achatado com "hline" entre as
        /// alternativas próximas (o $Q às vezes prefere "7" ou "1" para um traço levemente torto).
        /// </summary>
        public bool CouldBeBar
        {
            get
            {
                if (ForcedLabel is not null || Node is not null)
                {
                    return false;
                }

                if (Shape == ShapeClasses.HorizontalLine)
                {
                    return true;
                }

                bool flat = Bounds.Height < 0.25 * Bounds.Width;
                if (!Candidates.IsEmpty && Candidates[0].HasProbability)
                {
                    // Modelo neural: um traço só, com "−" entre as leituras com alguma probabilidade
                    // (dois traços achatados são um "=", nunca uma barra).
                    return flat && Strokes.Length == 1 && Candidates.Any(c => ShapeOf(c.ShapeClass) == ShapeClasses.HorizontalLine
                        && c.Probability >= MinBarProbability);
                }

                double best = Candidates.IsEmpty ? double.PositiveInfinity : Candidates[0].Distance;
                bool alternative = Candidates.Any(c => ShapeOf(c.ShapeClass) == ShapeClasses.HorizontalLine
                    && c.Distance <= Math.Max(best, 1e-9) * AlternativeRatio);
                return flat && alternative;
            }
        }

        /// <summary>A mesma unidade com outra leitura (o círculo de uma fórmula química vira "O").</summary>
        public Unit WithShape(string shape) => new(Bounds, shape, ForcedLabel, Strokes, Node, Candidates);

        public double? UppercaseThreshold { get; init; }

        public static Unit FromSymbol(SymbolHypothesis symbol, bool experimental)
        {
            string? shape = ShapeOf(symbol.BestShape);
            double? hook = (symbol.ForcedLabel ?? shape) == Radical
                ? symbol.Strokes.SelectMany(s => s.Points).MaxBy(p => p.Y).X
                : null;
            return new(symbol.Bounds, shape, symbol.ForcedLabel, symbol.StrokeIds, null, symbol.Candidates, hook)
            {
                UppercaseThreshold = symbol.UppercaseThreshold,
                Experimental = experimental,
            };
        }

        /// <summary>
        /// O modelo neural dá significados ("−", "+", "→"); o $Q dá classes de forma ("hline", "plus").
        /// As regras de estrutura usam classes de forma, então significados conhecidos são convertidos.
        /// O "×" desenhado vira a forma "x" (a variável): a multiplicação é o ponto.
        /// </summary>
        private static string? ShapeOf(string? label) =>
            label is null ? null : ShapeMeanings.ShapeOf(label) ?? label;

        public static Unit FromNode(MathNode node, Bounds bounds) =>
            new(bounds, null, null, [.. node.SourceStrokes()], node, []);

        public static Unit Combine(Unit a, Unit b, string shape) =>
            new(a.Bounds.Union(b.Bounds), shape, null, [.. a.Strokes, .. b.Strokes], null, []);
    }
}
