using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Layout;

/// <summary>
/// Contexto químico. Numa linha que parece fórmula química, o círculo é o oxigênio (não o zero), as
/// letras se dividem em elementos da tabela periódica (NaCl = Na + Cl; CO = C + O) e os elementos são
/// desenhados retos, como manda a notação. A dúvida entre "Co" (cobalto) e "CO" (monóxido) é decidida
/// pelo tamanho da segunda letra.
/// </summary>
public static partial class LayoutParser
{
    private static readonly HashSet<string> Elements = new(StringComparer.Ordinal)
    {
        "H", "He", "Li", "Be", "B", "C", "N", "O", "F", "Ne", "Na", "Mg", "Al", "Si", "P", "S", "Cl", "Ar",
        "K", "Ca", "Sc", "Ti", "V", "Cr", "Mn", "Fe", "Co", "Ni", "Cu", "Zn", "Ga", "Ge", "As", "Se", "Br", "Kr",
        "Rb", "Sr", "Y", "Zr", "Nb", "Mo", "Tc", "Ru", "Rh", "Pd", "Ag", "Cd", "In", "Sn", "Sb", "Te", "I", "Xe",
        "Cs", "Ba", "La", "Ce", "Pr", "Nd", "Pm", "Sm", "Eu", "Gd", "Tb", "Dy", "Ho", "Er", "Tm", "Yb", "Lu",
        "Hf", "Ta", "W", "Re", "Os", "Ir", "Pt", "Au", "Hg", "Tl", "Pb", "Bi", "Po", "At", "Rn",
        "Fr", "Ra", "Ac", "Th", "Pa", "U", "Np", "Pu", "Am", "Cm", "Bk", "Cf", "Es", "Fm", "Md", "No", "Lr",
        "Rf", "Db", "Sg", "Bh", "Hs", "Mt", "Ds", "Rg", "Cn", "Nh", "Fl", "Mc", "Lv", "Ts", "Og",
    };

    private static string? ValueOf(Unit unit) => unit.ForcedLabel ?? unit.Shape;

    /// <summary>Alguma grafia de função começa dentro das letras de <paramref name="start"/> a <paramref name="end"/> e tem algo depois que não é operador.</summary>
    private static bool SpellsFunctionWithArgument(List<Unit> ordered, int start, int end)
    {
        for (int k = start; k < end; k++)
        {
            foreach (string spelling in HandwrittenFunctions)
            {
                int after = k + spelling.Length;
                if (after <= end && after < ordered.Count && !ordered[after].IsOperatorShape
                    && Enumerable.Range(0, spelling.Length).All(n => ValueOf(ordered[k + n]) is [char c] && FunctionLetter(c) == spelling[n]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Estado físico depois de uma fórmula: (s), (l), (g), (aq). Entre parênteses, logo depois de uma fórmula,
    /// o "1" é o "l" (o modelo não os separa), o "5" e o "S" são o "s", o "9" é o "g" (ou o "q" de "aq").
    /// </summary>
    private static List<MathNode> FixStates(List<MathNode> children)
    {
        var result = new List<MathNode>(children);
        for (int i = 1; i + 2 < result.Count; i++)
        {
            int close = result.FindIndex(i + 1, c => c is SymbolNode { Value: ")" });
            if (result[i] is not SymbolNode { Value: "(" } || close - i - 1 is < 1 or > 2
                || result[i - 1] is SymbolNode { Role: SymbolRole.Operator or SymbolRole.Relation or SymbolRole.Arrow })
            {
                continue;
            }

            // O "q" de "aq" lido como "9" pode ter virado índice do "a": desfaz.
            List<SymbolNode> inside = [];
            foreach (MathNode node in result.Skip(i + 1).Take(close - i - 1))
            {
                if (node is SymbolNode symbol)
                {
                    inside.Add(symbol);
                }
                else if (node is ScriptNode { Base: SymbolNode letter, Subscript: SymbolNode low, Superscript: null })
                {
                    inside.AddRange([letter, low]);
                }
                else
                {
                    inside.Clear();
                    break;
                }
            }

            string[]? letters = inside switch
            {
                [{ Value: "1" or "l" or "I" or "|" }] => ["l"],
                [{ Value: "5" or "s" or "S" }] => ["s"],
                [{ Value: "9" or "g" }] => ["g"],
                [{ Value: "a" or "A" or "α" }, { Value: "q" or "9" or "g" }] => ["a", "q"],
                _ => null,
            };
            if (letters is not null)
            {
                result.RemoveRange(i + 1, close - i - 1);
                result.InsertRange(i + 1, letters.Select((l, k) => (MathNode)new SymbolNode(l, SymbolRole.Identifier, inside[k].Strokes)));
            }
        }

        return result;
    }

    private static bool IsAsciiLetterLike(string? value) => value is [char c] && (char.IsAsciiLetter(c) || c is '0' or '1');

    /// <summary>
    /// Linha de fórmula química: sem "=" nem "·" (que indicam física ou álgebra), com letra seguida de
    /// algarismo menor e mais baixo (índice) ou com letras seguidas que formam elementos. Só a seta não
    /// basta: "x → 0" é um limite.
    /// </summary>
    /// <summary>
    /// Com a matéria Química escolhida: sem "=" nem "·", basta uma letra que seja símbolo de elemento (um "O" sozinho,
    /// "H" com um índice que ficou pequeno demais para a regra geral).
    /// </summary>
    private static bool LeansChemistry(List<Unit> units) =>
        !units.Any(u => ValueOf(u) is "=" or ShapeClasses.EqualsSign or EqualsCombined or "·" or ShapeClasses.Dot)
        && units.Any(u => u.Node is null && ValueOf(u) is [char c] && char.IsAsciiLetterUpper(c) && Elements.Contains(c.ToString()));

    private static bool IsChemistry(List<Unit> units)
    {
        // O ponto de um hidrato (CuSO₄·5H₂O), seguido de um coeficiente e de um elemento, não tira a linha da química.
        List<Unit> byX = [.. units.OrderBy(u => u.Bounds.Left)];
        bool HydrateDot(Unit dot)
        {
            int k = byX.IndexOf(dot);
            return k + 2 < byX.Count && IsDigitUnit(byX[k + 1])
                && ValueOf(byX[k + 2]) is [char c] && char.IsAsciiLetter(c) && Elements.Contains(char.ToUpperInvariant(c).ToString());
        }

        if (units.Any(u => ValueOf(u) is "=" or ShapeClasses.EqualsSign or EqualsCombined
            || (ValueOf(u) is "·" or ShapeClasses.Dot && !HydrateDot(u))))
        {
            return false;
        }

        // Elemento com índice numérico, e pelo menos dois elementos possíveis na linha (H₂O, CO₂). Um só
        // não basta: "V₀" (velocidade inicial) também é uma letra com índice, e V é o vanádio.
        List<Unit> ordered = [.. units.Where(u => u.Node is null).OrderBy(u => u.Bounds.Left)];
        for (int i = 0; i + 1 < ordered.Count; i++)
        {
            Unit a = ordered[i], b = ordered[i + 1];
            if (ValueOf(a) is [char c] && char.IsAsciiLetter(c) && Elements.Contains(char.ToUpperInvariant(c).ToString())
                && ValueOf(b) is [char d] && char.IsAsciiDigit(d)
                && b.Bounds.Height < 0.8 * a.Bounds.Height && b.Bounds.CenterY > a.Bounds.CenterY
                && ordered.Count(u => u != b && ValueOf(u) is [char e] && (e == '0' || (char.IsAsciiLetter(e) && Elements.Contains(char.ToUpperInvariant(e).ToString())))) >= 2)
            {
                return true;
            }
        }

        // Duas ou mais letras seguidas que só se explicam como elementos (NaCl, CO).
        for (int i = 0; i < ordered.Count; i++)
        {
            int j = i;
            while (j < ordered.Count && IsAsciiLetterLike(ValueOf(ordered[j])))
            {
                j++;
            }

            // Nome de função com argumento depois não é fórmula: "mg cos θ" não é MgCOS, "sen x" não é SeN.
            if (SpellsFunctionWithArgument(ordered, i, j))
            {
                i = j;
                continue;
            }

            // Só com uma divisão sem conflito de tamanho: "V" seguido de um "0" pequeno é V₀, não "VO".
            if (j - i >= 2 && SegmentElements([.. ordered[i..j].Select(u => (ValueOf(u)!, u.Bounds.Height, false))], circlePrior: false) is { Cost: 0 })
            {
                return true;
            }

            i = j;
        }

        return false;
    }

    /// <summary>
    /// Em química, um algarismo logo depois de uma letra (ou de um parêntese) e apoiado na linha dela é
    /// índice, mesmo do tamanho e afastado da letra: numa fórmula não existe o produto "H·2". O algarismo antes da
    /// letra é coeficiente (2H₂O), e um algarismo elevado fica com a regra de expoente (carga). Um "1" tão
    /// alto quanto a letra é o "l" de um elemento (Cl), não índice.
    /// </summary>
    private static Unit? ChemistrySubscriptBase(Unit unit, List<Unit> units)
    {
        if (ValueOf(unit) is not [char digit] || !char.IsAsciiDigit(digit))
        {
            return null;
        }

        Unit? left = units.Where(u => u != unit && u.Bounds.CenterX < unit.Bounds.CenterX).MaxBy(u => u.Bounds.Right);
        if (left is null || !left.CanCarryScripts || ValueOf(left) is not [char c] || !(char.IsAsciiLetter(c) || c == ')'))
        {
            return null;
        }

        Bounds u = unit.Bounds, b = left.Bounds;
        bool onTheLine = u.Bottom >= b.Bottom - (0.25 * b.Height);
        bool letterL = digit == '1' && u.Height >= 0.85 * b.Height;
        return onTheLine && !letterL ? left : null;
    }

    /// <summary>
    /// Na linha química, o círculo lido como zero é o oxigênio. Só é zero quando continua o número de um
    /// índice (o "0" de C₁₀H₂₂): algarismos da mesma altura logo antes dele, começando depois de uma letra.
    /// Nenhum número começa com zero, e depois de um coeficiente o círculo é o elemento (2O₂).
    /// </summary>
    private static List<Unit> CirclesAsOxygen(List<Unit> units)
    {
        List<Unit> ordered = [.. units.OrderBy(u => u.Bounds.Left)];
        var result = new List<Unit>(units.Count);
        foreach (Unit unit in units)
        {
            int i = ordered.IndexOf(unit);
            int start = i;
            while (start > 0 && ValueOf(ordered[start - 1]) is [char d] && char.IsAsciiDigit(d)
                && ordered[start - 1].Bounds.Height >= 0.8 * unit.Bounds.Height)
            {
                start--;
            }

            bool insideSubscriptNumber = start < i && start > 0
                && ValueOf(ordered[start - 1]) is [char c] && (char.IsAsciiLetter(c) || c == ')');
            result.Add(unit.ForcedLabel is null && unit.Shape == "0" && !insideSubscriptNumber ? unit.WithShape("O") : unit);
        }

        return result;
    }

    /// <summary>Divide as letras seguidas da linha em elementos, com a caixa certa, e os desenha retos.</summary>
    private static void ApplyChemistryCase(List<RowItem> items)
    {
        for (int i = 0; i < items.Count;)
        {
            int j = i;
            while (j < items.Count && items[j].Unit.ForcedLabel is null && items[j].Unit.Node is null && IsAsciiLetterLike(ValueOf(items[j].Unit)))
            {
                j++;
            }

            if (j == i)
            {
                i++;
                continue;
            }

            List<RowItem> run = items[i..j];
            if (SegmentElements([.. run.Select(r => (ValueOf(r.Unit)!, r.Unit.Bounds.Height, r.Subscripts.Count + r.Superscripts.Count > 0))], circlePrior: true) is { Letters: var letters })
            {
                for (int k = 0; k < run.Count; k++)
                {
                    run[k].Value = letters[k];
                    run[k].Role = SymbolRole.Other;
                }
            }

            i = j;
        }
    }

    /// <summary>
    /// Melhor divisão das letras em elementos (cada um: maiúscula e, se houver, uma minúscula), ou nulo se
    /// não há divisão válida. O tamanho desempata: uma segunda letra quase tão alta quanto a primeira é
    /// outro elemento (CO); bem menor, é minúscula (Co). Letras com haste (l, d, b...) não entram nessa
    /// conta. Um elemento com índice não continua na letra seguinte (H₂O não é "Ho"). O custo conta os
    /// conflitos de tamanho da divisão escolhida.
    /// Com <paramref name="circlePrior"/>, numa linha já reconhecida como química, o círculo (o modelo não
    /// separa o, O e 0) junto de uma maiúscula é o oxigênio, a menos que seja bem pequeno: CO, NO e OH são
    /// muito mais comuns que Co, No e Ho. Para decidir se a linha é química, vale só o tamanho, porque
    /// "V₀" também é letra seguida de círculo.
    /// </summary>
    private static (string[] Letters, int Cost)? SegmentElements(IReadOnlyList<(string Value, double Height, bool HasScript)> run, bool circlePrior)
    {
        int n = run.Count;
        char[] letters = [.. run.Select(r => r.Value switch { "0" => 'o', "1" => 'l', _ => char.ToLowerInvariant(r.Value[0]) })];
        var best = new (int Cost, int[] Lengths)?[n + 1];
        best[0] = (0, []);
        for (int k = 0; k < n; k++)
        {
            if (best[k] is not { } here)
            {
                continue;
            }

            int previousStart = k - (here.Lengths.Length > 0 ? here.Lengths[^1] : 0);
            string single = char.ToUpperInvariant(letters[k]).ToString();
            if (Elements.Contains(single) && run[k].Value != "1")
            {
                // Uma letra bem menor que o elemento anterior parece minúscula: tratá-la como novo elemento custa.
                double ratio = k > 0 ? run[k].Height / run[previousStart].Height : 1;
                bool looksLowercase = circlePrior && IsCircle(run[k].Value) ? ratio < SmallSubscriptRatio
                    : !HasAscender(run[k].Value) && ratio < 0.7;
                int cost = here.Cost + (looksLowercase ? 1 : 0);
                Offer(k + 1, cost, [.. here.Lengths, 1]);
            }

            if (k + 1 < n && !run[k].HasScript)
            {
                string pair = single + letters[k + 1];
                if (Elements.Contains(pair) && run[k].Value != "1")
                {
                    // Segunda letra quase da altura da primeira parece maiúscula: juntá-las custa.
                    double ratio = run[k + 1].Height / run[k].Height;
                    bool looksUppercase = circlePrior && IsCircle(run[k + 1].Value) ? ratio >= SmallSubscriptRatio
                        : !HasAscender(run[k + 1].Value) && ratio >= 0.85;
                    int cost = here.Cost + (looksUppercase ? 1 : 0);
                    Offer(k + 2, cost, [.. here.Lengths, 2]);
                }
            }
        }

        if (best[n] is not { } done)
        {
            return null;
        }

        var result = new string[n];
        int position = 0;
        foreach (int length in done.Lengths)
        {
            result[position] = char.ToUpperInvariant(letters[position]).ToString();
            if (length == 2)
            {
                result[position + 1] = letters[position + 1].ToString();
            }

            position += length;
        }

        return (result, done.Cost);

        void Offer(int at, int cost, int[] lengths)
        {
            if (best[at] is not { } current || cost < current.Cost)
            {
                best[at] = (cost, lengths);
            }
        }

        // Minúscula com haste (ou o "1" que é o "l"). Uma leitura maiúscula do modelo ("H") não conta.
        static bool HasAscender(string value) => value is [char c] && (c == '1' || "bdfhklt".Contains(c));

        static bool IsCircle(string value) => value is "0" or "O" or "o";
    }
}
