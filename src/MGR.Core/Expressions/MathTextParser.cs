using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text;

namespace MGR.Core.Expressions;

/// <summary>Fórmula digitada inválida; <see cref="Position"/> é a posição do erro, a partir de 1.</summary>
public sealed class MathTextFormatException(int position, string message) : FormatException(message)
{
    public int Position { get; } = position;
}

/// <summary>Converte uma fórmula digitada em uma árvore semântica sem traços de origem.</summary>
public static class MathTextParser
{
    /// <summary>
    /// Tamanho máximo de uma fórmula digitada. Limita a profundidade da árvore (uma cadeia "1/1/1/…" vira
    /// frações aninhadas), que o layout percorre recursivamente.
    /// </summary>
    public const int MaxLength = 400;

    /// <exception cref="MathTextFormatException">A fórmula é inválida. A mensagem indica a posição do erro, a partir de 1.</exception>
    public static MathNode Parse(string text)
    {
        text ??= string.Empty;
        if (text.Length > MaxLength)
        {
            throw Error(MaxLength, "Fórmula longa demais");
        }

        return new Parser(text).Read();
    }

    /// <summary>Como <see cref="TryParse(string, out MathNode?, out string?)"/>, devolvendo só a posição do erro (a partir de 1).</summary>
    public static bool TryParse(string text, out MathNode? node, out int errorPosition)
    {
        try
        {
            node = Parse(text);
            errorPosition = 0;
            return true;
        }
        catch (MathTextFormatException exception)
        {
            node = null;
            errorPosition = exception.Position;
            return false;
        }
    }

    /// <summary>
    /// Texto digitado com as letras dos alfabetos matemáticos (𝑥, 𝓍) trocadas pelas simples: é ele que é
    /// guardado para edição, e o conteúdo nunca guarda esses caracteres.
    /// </summary>
    public static string NormalizeSource(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = new StringBuilder(text.Length);
        foreach (Rune rune in text.EnumerateRunes())
        {
            string value = rune.ToString();
            string plain = IsStyledLetter(rune) ? value.Normalize(NormalizationForm.FormKC) : value;
            result.Append(plain);
        }

        return result.ToString();
    }

    public static bool TryParse(string text, out MathNode? node, out string? error)
    {
        try
        {
            node = Parse(text);
            error = null;
            return true;
        }
        catch (FormatException exception)
        {
            node = null;
            error = exception.Message;
            return false;
        }
    }

    private static MathTextFormatException Error(int position, string message) =>
        new(position + 1, $"{message} (posição {position + 1}).");

    private static SymbolNode Symbol(string value) => SymbolRoles.NumberSetLetter(value) is { } letter
        ? new SymbolNode(letter, SymbolRole.NumberSet, [])
        : new(value, SymbolRoles.Of(value), []);

    private static MathNode MakeRow(List<MathNode> children)
    {
        // Grupos sem vínculo estrutural perdem as chaves na formatação. Reconhece uma relação
        // que ficaria contígua no texto formatado, inclusive se o último símbolo tiver índice ou expoente.
        // O "!" fica de fora: "3! = 6" é fatorial ("!=" junto continua sendo ≠, pela leitura dos caracteres).
        int count = 0;
        for (int i = 0; i < children.Count; i++)
        {
            MathNode child = children[i];
            if (child is SymbolNode first && first.Value is ("<" or ">" or "=") && i + 1 < children.Count)
            {
                MathNode last = children[i + 1];
                string? value = BaseValue(last);
                string? alias = value is { Length: 1 } ? AsciiAlias(first.Value[0], value[0]) : null;
                if (first.Value == "<" && last is SymbolNode { Value: "=" }
                    && i + 2 < children.Count && BaseValue(children[i + 2]) == ">")
                {
                    alias = "⇌";
                    last = children[i + 2];
                    i++;
                }

                if (alias is not null)
                {
                    SymbolNode symbol = Symbol(alias);
                    child = last is ScriptNode script ? script with { Base = symbol } : symbol;
                    i++;
                }
            }

            children[count++] = child;
        }

        children.RemoveRange(count, children.Count - count);
        return children.Count == 1 ? children[0] : new RowNode([.. children]);
    }

    private static string? BaseValue(MathNode node) => node switch
    {
        SymbolNode symbol => symbol.Value,
        ScriptNode { Base: SymbolNode symbol } => symbol.Value,
        _ => null,
    };

    private static void Append(List<MathNode> row, MathNode node)
    {
        if (node is RowNode nested)
        {
            row.AddRange(nested.Children);
        }
        else
        {
            row.Add(node);
        }
    }

    private static string? AsciiAlias(char first, char second) => (first, second) switch
    {
        ('+', '-') => "±",
        ('<', '=') => "≤",
        ('>', '=') => "≥",
        ('!', '=') => "≠",
        ('-', '>') => "→",
        ('<', '-') => "←",
        ('=', '>') => "⇒",
        _ => null,
    };

    private const string RowBreak = @"\\";
    private const string CellBreak = "&";

    private const string CombiningArrow = "\u20D7";
    private const string CombiningMacron = "\u0304";
    private const string CombiningOverline = "\u0305";

    /// <summary>Acento de um comando: \vec e \overrightarrow (seta), \bar e \overline (barra).</summary>
    private static AccentKind? AccentOf(string command) => command switch
    {
        @"\vec" or @"\overrightarrow" => AccentKind.Arrow,
        @"\bar" or @"\overline" => AccentKind.Bar,
        @"\overarc" or @"\wideparen" => AccentKind.Arc,
        _ => null,
    };

    private static string? CommandSymbol(string value) => value switch
    {
        @"\alpha" => "α",
        @"\beta" => "β",
        @"\delta" => "δ",
        @"\Delta" => "Δ",
        @"\theta" => "θ",
        @"\lambda" => "λ",
        @"\mu" => "μ",
        @"\pi" => "π",
        @"\rho" => "ρ",
        @"\sigma" => "σ",
        @"\Sigma" => "Σ",
        @"\omega" => "ω",
        @"\gamma" => "γ",
        @"\epsilon" or @"\varepsilon" => "ε",
        @"\zeta" => "ζ",
        @"\eta" => "η",
        @"\iota" => "ι",
        @"\kappa" => "κ",
        @"\nu" => "ν",
        @"\xi" => "ξ",
        @"\tau" => "τ",
        @"\phi" or @"\varphi" => "φ",
        @"\chi" => "χ",
        @"\psi" => "ψ",
        @"\Gamma" => "Γ",
        @"\Theta" => "Θ",
        @"\Lambda" => "Λ",
        @"\Xi" => "Ξ",
        @"\Pi" => "Π",
        @"\Phi" => "Φ",
        @"\Psi" => "Ψ",
        @"\Omega" => "Ω",
        @"\infty" => "∞",
        @"\degree" => "°",
        @"\uparrow" => "↑",
        @"\sum" => "Σ",
        @"\int" => "∫",
        @"\angle" => "∠",
        @"\cong" => "≅",
        @"\sim" => "∼",
        @"\parallel" => "∥",
        @"\perp" => "⊥",
        @"\approx" => "≈",
        @"\propto" => "∝",
        @"\equiv" => "≡",
        @"\Leftrightarrow" or @"\iff" => "⇔",
        @"\ldots" or @"\dots" or @"\cdots" => "…",
        @"\in" => "∈",
        @"\notin" => "∉",
        @"\subset" => "⊂",
        @"\nsubset" => "⊄",
        @"\supset" => "⊃",
        @"\subseteq" => "⊆",
        @"\supseteq" => "⊇",
        @"\cup" => "∪",
        @"\cap" => "∩",
        @"\emptyset" or @"\varnothing" => "∅",
        @"\forall" => "∀",
        @"\exists" => "∃",
        @"\downarrow" => "↓",
        @"\cdot" => "·",
        @"\times" => "×",
        @"\pm" => "±",
        @"\leq" => "≤",
        @"\geq" => "≥",
        @"\neq" => "≠",
        @"\to" or @"\rightarrow" => "→",
        @"\leftarrow" => "←",
        @"\Rightarrow" => "⇒",
        @"\rightleftharpoons" => "⇌",
        _ => null,
    };

    private static List<Token> Tokenize(string text)
    {
        var tokens = new List<Token>();
        var openings = new Stack<int>();
        int position = 0;
        while (position < text.Length)
        {
            if (char.IsWhiteSpace(text[position]))
            {
                position++;
                continue;
            }

            int start = position;
            string value = ReadToken(text, ref position);
            if (value is "{" or "(" or "[")
            {
                openings.Push(tokens.Count);
            }
            else if (value is "}" or ")" or "]")
            {
                if (value == "}")
                {
                    // Um par de parênteses ou colchetes fica dentro da mesma região entre chaves.
                    while (openings.TryPeek(out int nested) && tokens[nested].Value != "{")
                    {
                        openings.Pop();
                    }
                }

                if (openings.TryPeek(out int opening) && (tokens[opening].Value, value) is
                    ("{", "}") or ("(", ")") or ("[", "]"))
                {
                    openings.Pop();
                    tokens[opening] = tokens[opening] with { ClosingIndex = tokens.Count };
                }
            }

            tokens.Add(new Token(value, start));
        }

        tokens.Add(new Token(string.Empty, text.Length));
        return tokens;
    }

    private static string ReadToken(string text, ref int position)
    {
        int start = position;
        if (text[position] == '\\')
        {
            position++;

            // Fim de linha de matriz ou sistema.
            if (position < text.Length && text[position] == '\\')
            {
                position++;
                return RowBreak;
            }

            // Chave de conjunto ({x ∈ ℝ | x > 2}), diferente da chave que agrupa.
            if (position < text.Length && text[position] is '{' or '}')
            {
                position++;
                return text[start..position];
            }

            while (position < text.Length && char.IsAsciiLetter(text[position]))
            {
                position++;
            }

            string command = text[start..position];

            // \mathbb{R}: conjunto numérico.
            if (command == @"\mathbb")
            {
                int close = text.IndexOf('}', position);
                string letter = position < text.Length && text[position] == '{' && close > position ? text[(position + 1)..close] : string.Empty;
                position = close + 1;
                return SymbolRoles.NumberSetSymbol(letter) is { Length: 1 } set && set != letter
                    ? set
                    : throw Error(start, $"Conjunto numérico desconhecido '{letter}' (use N, Z, Q, R ou C)");
            }

            // \begin{nome} e \end{nome}: um ambiente (cases, matrix, pmatrix, bmatrix, vmatrix) vira um token só.
            if (command is @"\begin" or @"\end")
            {
                int close = text.IndexOf('}', position);
                string name = position < text.Length && text[position] == '{' && close > position ? text[(position + 1)..close] : string.Empty;
                if (name is not ("cases" or "matrix" or "pmatrix" or "bmatrix" or "vmatrix"))
                {
                    throw Error(start, $"Ambiente desconhecido '{name}'");
                }

                position = close + 1;
                return $"{command}{{{name}}}";
            }

            return command is @"\frac" or @"\binom" or @"\sqrt" or @"\overset" or @"\underset" or @"\xrightarrow" or @"\xleftarrow" or @"\xrightleftharpoons" ? command
                : AccentOf(command) is not null ? command
                : CommandSymbol(command) ?? MathFunctions.MeaningOf(command[1..])
                ?? throw Error(start, $"Comando desconhecido '{command}'");
        }

        // Nome de função digitado sem a barra (sen x, cos(2t), log_2 8, mgcosθ): a grafia mais longa que
        // começa aqui. Só minúsculas: símbolos químicos (Co, Cs, Sn) começam com maiúscula.
        if (char.IsAsciiLetterLower(text[position]))
        {
            foreach (string spelling in MathFunctions.Spellings)
            {
                if (text.AsSpan(position).StartsWith(spelling, StringComparison.Ordinal))
                {
                    position += spelling.Length;
                    return MathFunctions.MeaningOf(spelling)!;
                }
            }
        }

        // Atalho de teclado para a raiz: sqrt(x), sqrt{x} e sqrt[3](x).
        if (text.AsSpan(position).StartsWith("sqrt", StringComparison.Ordinal)
            && position + 4 < text.Length && text[position + 4] is '(' or '{' or '[')
        {
            position += 4;
            return @"\sqrt";
        }

        if (text.AsSpan(position).StartsWith("...", StringComparison.Ordinal))
        {
            position += 3;
            return "…";
        }

        if (text.AsSpan(position).StartsWith("<=>", StringComparison.Ordinal))
        {
            position += 3;
            return "⇌";
        }

        if (position + 1 < text.Length && AsciiAlias(text[position], text[position + 1]) is string alias)
        {
            position += 2;
            return alias;
        }

        if (!Rune.TryGetRuneAt(text, position, out Rune rune) || Rune.IsControl(rune))
        {
            throw Error(position, "Caractere inválido");
        }

        position += rune.Utf16SequenceLength;
        return rune.Value switch
        {
            '-' => "−",
            '*' => "·",
            '~' => "∼",
            // O indicador ordinal (º, AltGr no teclado brasileiro) é digitado no lugar do grau.
            'º' => "°",
            _ when IsStyledLetter(rune) => Unstyle(rune, start),
            _ => rune.ToString(),
        };
    }

    /// <summary>Letra de um alfabeto matemático (inclusive as legadas do bloco de símbolos semelhantes a letras).</summary>
    private static bool IsStyledLetter(Rune rune) => rune.Value is >= 0x1D400 and <= 0x1D7FF or >= 0x1EE00 and <= 0x1EEBB
        or 'ℼ' or 'ℽ' or 'ℾ' or 'ℿ' or 'ⅅ' or 'ⅆ' or 'ⅇ' or 'ⅈ' or 'ⅉ'
        or 'ℊ' or 'ℋ' or 'ℌ' or 'ℍ' or 'ℎ' or 'ℐ' or 'ℑ'
        or 'ℒ' or 'ℓ' or 'ℙ' or 'ℛ' or 'ℜ' or 'ℨ' or 'ℬ' or 'ℭ'
        or 'ℯ' or 'ℰ' or 'ℱ' or 'ℳ' or 'ℴ';

    private static string Unstyle(Rune rune, int position)
    {
        string value = rune.ToString();
        string plain = value.Normalize(NormalizationForm.FormKC);
        return plain != value ? plain : throw Error(position, "Caractere matemático sem equivalente simples");
    }

    private readonly record struct Token(string Value, int Position, int ClosingIndex = -1);

    private readonly record struct Atom(MathNode Node, MathNode? Group = null);

    private sealed class Parser(string text)
    {
        private readonly List<Token> _tokens = Tokenize(text);
        private int _index;

        private Token Current => _tokens[_index];

        public MathNode Read() => ReadRow(_tokens.Count - 1)
            ?? throw Error(Current.Position, "Esperava uma expressão");

        private MathNode? ReadRow(int end)
        {
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                throw Error(Current.Position, "Há grupos aninhados demais");
            }

            var row = new List<MathNode>();
            while (_index < end)
            {
                if (!StartsOperand())
                {
                    Append(row, ReadScriptedAtom(end).Node);
                    continue;
                }

                var run = new List<MathNode>();
                Atom last = ReadScriptedAtom(end);
                while (_index < end && StartsOperand())
                {
                    Append(run, last.Node);
                    last = ReadScriptedAtom(end);
                }

                if (Current.Value != "/")
                {
                    Append(run, last.Node);
                    row.AddRange(run);
                    continue;
                }

                // Um grupo encostado na barra define o lado inteiro da fração.
                MathNode numerator;
                if (last.Group is not null)
                {
                    row.AddRange(run);
                    numerator = last.Group;
                }
                else
                {
                    Append(run, last.Node);
                    numerator = MakeRow(run);
                }

                do
                {
                    _index++;
                    numerator = new FractionNode(numerator, ReadDenominator(end), []);
                }
                while (Current.Value == "/");

                row.Add(numerator);
            }

            return row.Count > 0 ? MakeRow(row) : null;
        }

        private MathNode ReadDenominator(int end)
        {
            if (_index >= end || !StartsOperand())
            {
                throw Error(Current.Position, "Esperava um denominador para a fração");
            }

            Atom first = ReadScriptedAtom(end);
            if (first.Group is not null)
            {
                return first.Group;
            }

            var run = new List<MathNode>();
            Append(run, first.Node);
            while (_index < end && StartsOperand())
            {
                Append(run, ReadScriptedAtom(end).Node);
            }

            return MakeRow(run);
        }

        private bool StartsOperand() => Current.Value switch
        {
            "{" or @"\frac" or @"\binom" or @"\sqrt" or "√" or "∛" or "∜" or @"\overset" or @"\underset" or @"\{" => true,
            @"\}" => false,
            string environment when environment.StartsWith(@"\begin{", StringComparison.Ordinal) => true,
            CellBreak or RowBreak => false,
            string environment when environment.StartsWith(@"\end{", StringComparison.Ordinal) => false,
            string accent when AccentOf(accent) is not null => true,
            "(" or "[" => Current.ClosingIndex >= 0,
            ")" or "]" or "" => false,
            string value => SymbolRoles.Of(value) is SymbolRole.Identifier or SymbolRole.Digit or SymbolRole.Other,
        };

        private Atom ReadScriptedAtom(int end)
        {
            Token token = Current;
            if (token.Value is ("(" or "[") && token.ClosingIndex >= 0)
            {
                _index++;
                MathNode opening = ReadScripts(Symbol(token.Value), token.ClosingIndex);
                MathNode? content = ReadRow(token.ClosingIndex);
                MathNode closing = ReadScripts(Symbol(_tokens[_index++].Value), end);
                var row = new List<MathNode> { opening };
                if (content is not null)
                {
                    Append(row, content);
                }

                row.Add(closing);
                return new Atom(MakeRow(row), opening is SymbolNode && closing is SymbolNode ? content : null);
            }

            MathNode original = ReadAtom();

            // Depois de um operador, relação ou seta sem chaves, "^" e "_" são índices à esquerda do símbolo
            // seguinte (+ ^{4}_{2}He), não do operador.
            if (token.Value != "{" && original is SymbolNode { Role: SymbolRole.Operator or SymbolRole.Relation or SymbolRole.Arrow }
                && Current.Value is "^" or "_")
            {
                return new Atom(original);
            }

            MathNode scripted = ReadScripts(original, end);
            return new Atom(scripted, token.Value == "{" && ReferenceEquals(original, scripted) ? original : null);
        }

        private MathNode ReadScripts(MathNode node, int end)
        {
            if (Current.Value is not ("^" or "_"))
            {
                return node;
            }

            var previous = node as ScriptNode;
            MathNode? superscript = previous?.Superscript;
            MathNode? subscript = previous?.Subscript;
            while (Current.Value is "^" or "_")
            {
                Token marker = _tokens[_index++];
                if (_index >= end)
                {
                    throw Error(Current.Position, "Esperava um átomo após o marcador de expoente ou índice");
                }

                if (marker.Value == "^")
                {
                    if (superscript is not null)
                    {
                        throw Error(marker.Position, "O átomo já tem um expoente");
                    }

                    superscript = ReadAtom();
                }
                else
                {
                    if (subscript is not null)
                    {
                        throw Error(marker.Position, "O átomo já tem um índice");
                    }

                    subscript = ReadAtom();
                }
            }

            return new ScriptNode(previous?.Base ?? node, superscript, subscript);
        }

        private MathNode ReadAtom()
        {
            Token token = Current;
            switch (token.Value)
            {
                case "{" when token.ClosingIndex == _index + 1 && _tokens[_index + 2].Value is "^" or "_":
                    // {}^{14}_{6}C: índices à esquerda do símbolo seguinte.
                    _index += 2;
                    return ReadPrescript();
                case "{":
                    return ReadGroup();
                case @"\frac":
                    _index++;
                    return new FractionNode(ReadGroup(), ReadGroup(), []);
                case @"\binom":
                    _index++;
                    return new BinomialNode(ReadGroup(), ReadGroup(), [], []);
                case @"\sqrt" or "√" or "∛" or "∜":
                    return ReadRoot();
                case @"\xrightarrow" or @"\xleftarrow" or @"\xrightleftharpoons":
                    return ReadConditionArrow();
                case @"\{" or @"\}":
                    _index++;
                    return Symbol(token.Value[1..]);
                case string environment when environment.StartsWith(@"\begin{", StringComparison.Ordinal):
                    return ReadEnvironment();
                case CellBreak or RowBreak:
                    throw Error(token.Position, "Separador de célula ou de linha fora de uma matriz ou de um sistema");
                case string environment when environment.StartsWith(@"\end{", StringComparison.Ordinal):
                    throw Error(token.Position, "Fim de ambiente sem o começo");
                case @"\overset":
                {
                    _index++;
                    MathNode over = ReadGroup();
                    MathNode below = ReadGroup();
                    return below is StackNode { Over: null } stack ? stack with { Over = over } : new StackNode(below, over, null);
                }

                case @"\underset":
                {
                    _index++;
                    MathNode under = ReadGroup();
                    MathNode above = ReadGroup();
                    return above is StackNode { Under: null } stack ? stack with { Under = under } : new StackNode(above, null, under);
                }

                case string command when AccentOf(command) is { } kind:
                    _index++;
                    return new AccentNode(Current.Value == "{" ? ReadGroup() : ReadAtom(), kind, []);
                case "^" or "_":
                    return ReadPrescript();
                case "/":
                    throw Error(token.Position, "Barra de fração inesperada");
                case "}" or "":
                    throw Error(token.Position, "Esperava um átomo");
                default:
                    _index++;
                    MathNode atom = Symbol(token.Value);

                    // Marca combinante colada (F⃗, x̄, colados de outro lugar): vira o acento.
                    while (Current.Value is CombiningArrow or CombiningMacron or CombiningOverline)
                    {
                        AccentKind kind = Current.Value == CombiningArrow ? AccentKind.Arrow : AccentKind.Bar;
                        _index++;
                        atom = new AccentNode(atom, kind, []);
                    }

                    return atom;
            }
        }

        /// <summary>
        /// Raiz: <c>\sqrt{x}</c>, <c>\sqrt[3]{x}</c> ou, digitada direto, <c>√x</c>, <c>√25</c>, <c>√(x+1)</c>,
        /// <c>∛8</c> e <c>∜16</c>. Os parênteses logo depois do sinal só delimitam o radicando.
        /// </summary>
        private RootNode ReadRoot()
        {
            Token sign = _tokens[_index++];
            MathNode? index = sign.Value switch
            {
                "∛" => Symbol("3"),
                "∜" => Symbol("4"),
                _ => null,
            };
            if (sign.Value == @"\sqrt" && Current.Value == "[" && Current.ClosingIndex >= 0)
            {
                int closing = Current.ClosingIndex;
                _index++;
                index = ReadRow(closing) ?? throw Error(Current.Position, "Esperava o índice da raiz");
                _index++;
            }

            return new RootNode(ReadRadicand(), index, []);
        }

        private MathNode ReadRadicand()
        {
            Token token = Current;
            if (token.Value == "{")
            {
                return ReadGroup();
            }

            if (token.Value == "(" && token.ClosingIndex >= 0)
            {
                _index++;
                MathNode content = ReadRow(token.ClosingIndex) ?? throw Error(Current.Position, "Esperava o radicando");
                _index++;
                return content;
            }

            if (token.Value.All(char.IsAsciiDigit) && token.Value.Length > 0)
            {
                // Um número inteiro fica todo sob a raiz (√25, não √2 seguido de 5).
                var digits = new List<MathNode>();
                while (Current.Value.Length > 0 && Current.Value.All(char.IsAsciiDigit))
                {
                    digits.Add(Symbol(_tokens[_index++].Value));
                }

                return MakeRow(digits);
            }

            if (token.Value is "}" or ")" or "]" or "" or "^" or "_" or "/")
            {
                throw Error(token.Position, "Esperava o radicando");
            }

            return ReadAtom();
        }

        /// <summary>
        /// Ambiente: <c>\begin{cases}</c> vira sistema (as células de uma linha, separadas por <c>&amp;</c>, ficam
        /// juntas); <c>matrix</c>, <c>pmatrix</c>, <c>bmatrix</c> e <c>vmatrix</c> viram matriz, com todas as linhas
        /// do mesmo tamanho. Linhas separadas por <c>\\</c>; um <c>\\</c> antes do fim é aceito.
        /// </summary>
        private MathNode ReadEnvironment()
        {
            Token begin = _tokens[_index++];
            string name = begin.Value[7..^1];
            string end = $@"\end{{{name}}}";
            var rows = new List<List<MathNode>> { new() };
            while (true)
            {
                int stop = CellEnd();
                if (stop < 0)
                {
                    throw Error(begin.Position, $"Esperava {end}");
                }

                MathNode? cell = ReadRow(stop);
                Token separator = _tokens[_index++];
                bool closing = separator.Value.StartsWith(@"\end{", StringComparison.Ordinal);
                if (closing && separator.Value != end)
                {
                    throw Error(separator.Position, $"Esperava {end}");
                }

                if (cell is not null)
                {
                    rows[^1].Add(cell);
                }
                else if (!(closing && rows[^1].Count == 0 && rows.Count > 1))
                {
                    throw Error(separator.Position, "Célula vazia");
                }

                if (closing)
                {
                    break;
                }

                if (separator.Value == RowBreak)
                {
                    rows.Add([]);
                }
            }

            rows.RemoveAll(r => r.Count == 0);
            if (name == "cases")
            {
                return new SystemNode([.. rows.Select(r => r.Count == 1 ? r[0] : MakeRow(r))], []);
            }

            if (rows.Any(r => r.Count != rows[0].Count))
            {
                throw Error(begin.Position, "As linhas da matriz têm tamanhos diferentes");
            }

            MatrixDelimiter delimiter = name switch
            {
                "pmatrix" => MatrixDelimiter.Parentheses,
                "bmatrix" => MatrixDelimiter.Brackets,
                "vmatrix" => MatrixDelimiter.Bars,
                _ => MatrixDelimiter.None,
            };
            return new MatrixNode([.. rows.Select(r => (ImmutableArray<MathNode>)[.. r])], delimiter, [], []);
        }

        /// <summary>Índice do separador que fecha a célula atual (&amp;, \\ ou o fim do ambiente), ou −1.</summary>
        private int CellEnd()
        {
            int depth = 0;
            for (int k = _index; k < _tokens.Count - 1; k++)
            {
                string value = _tokens[k].Value;
                if (value.StartsWith(@"\begin{", StringComparison.Ordinal))
                {
                    depth++;
                }
                else if (value.StartsWith(@"\end{", StringComparison.Ordinal))
                {
                    if (depth == 0)
                    {
                        return k;
                    }

                    depth--;
                }
                else if (depth == 0 && value is CellBreak or RowBreak)
                {
                    return k;
                }
                else if (value is "{" or "(" or "[" && _tokens[k].ClosingIndex > k)
                {
                    k = _tokens[k].ClosingIndex;
                }
            }

            return -1;
        }

        /// <summary>Índices à esquerda (<c>^{14}_{6}C</c>): primeiro os índices, depois o símbolo que os recebe.</summary>
        private PrescriptNode ReadPrescript()
        {
            MathNode? superscript = null, subscript = null;
            while (Current.Value is "^" or "_")
            {
                Token marker = _tokens[_index++];
                if (Current.Value is "" or "}" or ")" or "]" or "^" or "_")
                {
                    throw Error(Current.Position, "Esperava um átomo após o marcador de expoente ou índice");
                }

                MathNode script = ReadAtom();
                if (marker.Value == "^")
                {
                    superscript = superscript is null ? script : throw Error(marker.Position, "O símbolo já tem um índice em cima");
                }
                else
                {
                    subscript = subscript is null ? script : throw Error(marker.Position, "O símbolo já tem um índice embaixo");
                }
            }

            if (Current.Value is "" or "}" or ")" or "]" or "/")
            {
                throw Error(Current.Position, "Esperava o símbolo depois dos índices");
            }

            return new PrescriptNode(ReadAtom(), superscript, subscript);
        }

        /// <summary>Seta com condições: <c>\xrightarrow[embaixo]{em cima}</c> (o de cima pode ficar vazio).</summary>
        private MathNode ReadConditionArrow()
        {
            string arrow = _tokens[_index++].Value switch
            {
                @"\xrightarrow" => "→",
                @"\xleftarrow" => "←",
                _ => "⇌",
            };
            MathNode? under = null;
            if (Current.Value == "[" && Current.ClosingIndex >= 0)
            {
                int closing = Current.ClosingIndex;
                _index++;
                under = ReadRow(closing);
                _index++;
            }

            MathNode? over;
            if (Current.Value == "{" && Current.ClosingIndex == _index + 1)
            {
                _index += 2;
                over = null;
            }
            else
            {
                over = ReadGroup();
            }

            SymbolNode symbol = Symbol(arrow);
            return over is null && under is null ? symbol : new StackNode(symbol, over, under);
        }

        private MathNode ReadGroup()
        {
            Token opening = Current;
            if (opening.Value != "{")
            {
                throw Error(opening.Position, "Esperava '{' para iniciar um grupo");
            }

            if (opening.ClosingIndex < 0)
            {
                throw Error(_tokens[^1].Position, "Esperava '}' para fechar o grupo");
            }

            _index++;
            MathNode content = ReadRow(opening.ClosingIndex)
                ?? throw Error(Current.Position, "Esperava uma expressão dentro do grupo");
            _index++;
            return content;
        }
    }
}