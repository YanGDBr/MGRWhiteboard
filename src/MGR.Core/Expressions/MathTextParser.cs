using System.Runtime.CompilerServices;
using System.Text;

namespace MGR.Core.Expressions;

/// <summary>Converte uma fórmula digitada em uma árvore semântica sem traços de origem.</summary>
public static class MathTextParser
{
    /// <exception cref="FormatException">A fórmula é inválida. A mensagem indica a posição do erro, a partir de 1.</exception>
    public static MathNode Parse(string text) => new Parser(text ?? string.Empty).Read();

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

    private static FormatException Error(int position, string message) =>
        new($"{message} (posição {position + 1}).");

    private static SymbolNode Symbol(string value) => new(value, SymbolRoles.Of(value), []);

    private static MathNode MakeRow(List<MathNode> children)
    {
        // Grupos sem vínculo estrutural perdem as chaves na formatação. Reconhece uma relação
        // que ficaria contígua no texto formatado, inclusive se o último símbolo tiver índice ou expoente.
        int count = 0;
        for (int i = 0; i < children.Count; i++)
        {
            MathNode child = children[i];
            if (child is SymbolNode first && first.Value is ("<" or ">" or "!" or "=") && i + 1 < children.Count)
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
        @"\infty" => "∞",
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
            while (position < text.Length && char.IsAsciiLetter(text[position]))
            {
                position++;
            }

            string command = text[start..position];
            return command == @"\frac" ? command : CommandSymbol(command)
                ?? throw Error(start, $"Comando desconhecido '{command}'");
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
            // Os estilos têm também letras legadas no bloco de símbolos semelhantes a letras.
            >= 0x1D400 and <= 0x1D7FF or >= 0x1EE00 and <= 0x1EEBB
                or 'ℼ' or 'ℽ' or 'ℾ' or 'ℿ' or 'ⅅ' or 'ⅆ' or 'ⅇ' or 'ⅈ' or 'ⅉ'
                or 'ℂ' or 'ℊ' or 'ℋ' or 'ℌ' or 'ℍ' or 'ℎ' or 'ℐ' or 'ℑ'
                or 'ℒ' or 'ℓ' or 'ℕ' or 'ℙ' or 'ℚ' or 'ℛ' or 'ℜ' or 'ℝ' or 'ℤ' or 'ℨ' or 'ℬ' or 'ℭ'
                or 'ℯ' or 'ℰ' or 'ℱ' or 'ℳ' or 'ℴ' => Unstyle(rune, start),
            _ => rune.ToString(),
        };
    }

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
            "{" or @"\frac" => true,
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
                case "{":
                    return ReadGroup();
                case @"\frac":
                    _index++;
                    return new FractionNode(ReadGroup(), ReadGroup(), []);
                case "^" or "_":
                    throw Error(token.Position, "Marcador de expoente ou índice inesperado");
                case "/":
                    throw Error(token.Position, "Barra de fração inesperada");
                case "}" or "":
                    throw Error(token.Position, "Esperava um átomo");
                default:
                    _index++;
                    return Symbol(token.Value);
            }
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