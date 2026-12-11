using System.Globalization;

namespace MGR.Core.Expressions;

/// <summary>
/// Calcula o valor de uma expressão para desenhar o gráfico de uma função (só calcula; não resolve equações).
/// Entende números (com vírgula decimal), variáveis, π e e, as quatro operações com multiplicação implícita
/// (2x, 3(x + 1)), potências, frações, raízes, módulo, fatorial e as funções sen, cos, tg, cotg, sec, cossec,
/// log (com base no índice: log₂ 8) e ln. O que não entende deixa sem valor.
/// </summary>
public static class MathEvaluator
{
    /// <summary>Valor da expressão, ou nulo se não der para calcular (símbolo desconhecido, divisão por zero...).</summary>
    public static double? Evaluate(MathNode node, IReadOnlyDictionary<string, double> variables)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(variables);
        try
        {
            double value = new Evaluator(variables).Node(node);
            return double.IsFinite(value) ? value : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// A função de x de uma fórmula: o lado direito de "y = …" ou "f(x) = …" (ou o esquerdo de "… = y"), ou a
    /// própria expressão se ela tiver x e nenhum "=". Nulo se a fórmula não for uma função de x que dê para calcular.
    /// </summary>
    public static Func<double, double?>? FunctionOfX(MathNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        MathNode? expression = ExpressionOfX(root);
        if (expression is null || !expression.Mentions("x"))
        {
            return null;
        }

        double? At(double x) => Evaluate(expression, new Dictionary<string, double>(StringComparer.Ordinal) { ["x"] = x });
        return new[] { -2.3, -0.7, 0.37, 1.1, 2.9 }.Any(x => At(x) is not null) ? At : null;
    }

    private static MathNode? ExpressionOfX(MathNode root)
    {
        IReadOnlyList<MathNode> children = root is RowNode row ? row.Children : [root];
        int equals = children.ToList().FindIndex(c => c is SymbolNode { Value: "=" });
        if (equals < 0)
        {
            return root;
        }

        if (children.Skip(equals + 1).Any(c => c is SymbolNode { Value: "=" }))
        {
            return null;
        }

        static MathNode Side(IEnumerable<MathNode> nodes)
        {
            List<MathNode> list = [.. nodes];
            return list.Count == 1 ? list[0] : new RowNode([.. list]);
        }

        List<MathNode> left = [.. children.Take(equals)], right = [.. children.Skip(equals + 1)];
        if (left.Count == 0 || right.Count == 0)
        {
            return null;
        }

        static bool IsY(List<MathNode> side) => side is [SymbolNode { Value: "y" }]
            || side is [SymbolNode { Role: SymbolRole.Identifier }, SymbolNode { Value: "(" }, SymbolNode { Value: "x" }, SymbolNode { Value: ")" }];
        return IsY(left) ? Side(right) : IsY(right) ? Side(left) : null;
    }

    private static bool Mentions(this MathNode node, string variable) => node switch
    {
        SymbolNode symbol => symbol.Value == variable && symbol.Role == SymbolRole.Identifier,
        RowNode row => row.Children.Any(c => c.Mentions(variable)),
        ScriptNode script => script.Base.Mentions(variable) || (script.Superscript?.Mentions(variable) ?? false) || (script.Subscript?.Mentions(variable) ?? false),
        FractionNode fraction => fraction.Numerator.Mentions(variable) || fraction.Denominator.Mentions(variable),
        RootNode root => root.Radicand.Mentions(variable) || (root.Index?.Mentions(variable) ?? false),
        _ => false,
    };

    private sealed class Evaluator(IReadOnlyDictionary<string, double> variables)
    {
        public double Node(MathNode node) => node switch
        {
            RowNode row => new RowReader(this, row.Children).Read(),
            SymbolNode symbol => Symbol(symbol),
            ScriptNode { Subscript: null, Superscript: { } power } script => Math.Pow(Node(script.Base), Node(power)),
            FractionNode fraction => Divide(Node(fraction.Numerator), Node(fraction.Denominator)),
            RootNode root => Root(Node(root.Radicand), root.Index is null ? 2 : Node(root.Index)),
            _ => throw new FormatException(),
        };

        public double Symbol(SymbolNode symbol) => symbol switch
        {
            { Role: SymbolRole.Digit } => double.Parse(symbol.Value, CultureInfo.InvariantCulture),
            { Role: SymbolRole.Identifier } when variables.TryGetValue(symbol.Value, out double value) => value,
            { Value: "π" } => Math.PI,
            { Value: "e" } => Math.E,
            _ => throw new FormatException(),
        };

        public static double Divide(double numerator, double denominator) =>
            Math.Abs(denominator) < 1e-12 ? throw new FormatException() : numerator / denominator;

        public static double Root(double radicand, double index)
        {
            if (radicand >= 0)
            {
                return Math.Pow(radicand, 1 / index);
            }

            // Raiz ímpar de negativo existe (∛−8 = −2); par, não.
            return Math.Abs(index % 2) == 1 ? -Math.Pow(-radicand, 1 / index) : throw new FormatException();
        }

        public static double Function(string name, double argument, double? logBase) => name switch
        {
            "sin" => Math.Sin(argument),
            "cos" => Math.Cos(argument),
            "tan" => Math.Abs(Math.Cos(argument)) < 1e-12 ? throw new FormatException() : Math.Tan(argument),
            "cot" => Divide(Math.Cos(argument), Math.Sin(argument)),
            "sec" => Divide(1, Math.Cos(argument)),
            "csc" => Divide(1, Math.Sin(argument)),
            "log" when argument > 0 => Math.Log(argument) / Math.Log(logBase ?? 10),
            "ln" when argument > 0 => Math.Log(argument),
            _ => throw new FormatException(),
        };
    }

    /// <summary>Lê uma linha da árvore com a precedência de sempre: soma, produto (também implícito), sinal, potência.</summary>
    private sealed class RowReader(Evaluator evaluator, IReadOnlyList<MathNode> items)
    {
        private int _index;

        public double Read()
        {
            double value = Sum();
            return _index == items.Count ? value : throw new FormatException();
        }

        private MathNode? Current => _index < items.Count ? items[_index] : null;

        private double Sum()
        {
            double value = Product();
            while (Current is SymbolNode { Value: "+" or "−" } sign)
            {
                _index++;
                double next = Product();
                value = sign.Value == "+" ? value + next : value - next;
            }

            return value;
        }

        private double Product()
        {
            double value = Signed();
            while (true)
            {
                if (Current is SymbolNode { Value: "·" or "×" or "/" or ":" } operation)
                {
                    _index++;
                    double next = Signed();
                    value = operation.Value is "/" or ":" ? Evaluator.Divide(value, next) : value * next;
                }
                else if (StartsFactor())
                {
                    value *= Signed();
                }
                else
                {
                    return value;
                }
            }
        }

        private bool StartsFactor() => Current switch
        {
            null => false,
            SymbolNode { Value: "+" or "−" or "·" or "×" or "/" or ":" or ")" or "=" or "!" } => false,
            SymbolNode { Value: "|" } => !InsideBars,
            ScriptNode { Base: SymbolNode { Value: ")" or "|" } } => false,
            _ => true,
        };

        private bool InsideBars => items.Take(_index).Count(i => i is SymbolNode { Value: "|" } or ScriptNode { Base: SymbolNode { Value: "|" } }) % 2 == 1;

        private double Signed()
        {
            if (Current is SymbolNode { Value: "−" or "+" } sign)
            {
                _index++;
                double value = Signed();
                return sign.Value == "−" ? -value : value;
            }

            double result = Primary();
            while (Current is SymbolNode { Value: "!" })
            {
                _index++;
                result = Factorial(result);
            }

            return result;
        }

        private double Primary()
        {
            MathNode node = Current ?? throw new FormatException();
            switch (node)
            {
                case SymbolNode { Role: SymbolRole.Digit }:
                    return Number();
                case SymbolNode { Value: "(" or "[" }:
                {
                    _index++;
                    double inner = Sum();
                    return Closing(inner, ")", "]");
                }

                case SymbolNode { Value: "|" }:
                {
                    _index++;
                    double inner = Math.Abs(Sum());
                    return Closing(inner, "|");
                }

                case SymbolNode { Role: SymbolRole.Function } function:
                    _index++;
                    return Evaluator.Function(function.Value, Argument(), null);
                case ScriptNode { Base: SymbolNode { Role: SymbolRole.Function } function } script:
                {
                    // sen²x é (sen x)²; log₂ 8 é o log na base 2.
                    _index++;
                    double? logBase = script.Subscript is null ? null : evaluator.Node(script.Subscript);
                    double value = Evaluator.Function(function.Value, Argument(), logBase);
                    return script.Superscript is null ? value : Math.Pow(value, evaluator.Node(script.Superscript));
                }

                default:
                    _index++;
                    return evaluator.Node(node);
            }
        }

        /// <summary>Argumento de uma função: o que está entre parênteses, ou o produto que vem logo depois (sen 2x).</summary>
        private double Argument()
        {
            if (Current is SymbolNode { Value: "(" })
            {
                return Signed();
            }

            double value = Signed();
            while (StartsFactor() && Current is not SymbolNode { Role: SymbolRole.Function })
            {
                value *= Signed();
            }

            return value;
        }

        /// <summary>Fecha um parêntese ou um módulo; o expoente preso ao fechamento vale para o grupo inteiro.</summary>
        private double Closing(double inner, params string[] closings)
        {
            switch (Current)
            {
                case SymbolNode symbol when closings.Contains(symbol.Value):
                    _index++;
                    return inner;
                case ScriptNode { Base: SymbolNode symbol, Subscript: null, Superscript: { } power } when closings.Contains(symbol.Value):
                    _index++;
                    return Math.Pow(inner, evaluator.Node(power));
                default:
                    throw new FormatException();
            }
        }

        /// <summary>Algarismos seguidos (e uma vírgula decimal entre eles) formam um número.</summary>
        private double Number()
        {
            var text = new System.Text.StringBuilder();
            MathNode? exponent = null;
            while (Current is SymbolNode { Role: SymbolRole.Digit } or SymbolNode { Value: "," } or ScriptNode { Base: SymbolNode { Role: SymbolRole.Digit }, Subscript: null })
            {
                if (Current is SymbolNode { Value: "," })
                {
                    if (_index + 1 >= items.Count || items[_index + 1] is not (SymbolNode { Role: SymbolRole.Digit } or ScriptNode { Base: SymbolNode { Role: SymbolRole.Digit } }))
                    {
                        break;
                    }

                    text.Append('.');
                }
                else if (Current is ScriptNode { Base: SymbolNode digit } script)
                {
                    // O expoente fica no último algarismo: 10² é (10)².
                    text.Append(digit.Value);
                    exponent = script.Superscript;
                    _index++;
                    break;
                }
                else
                {
                    text.Append(((SymbolNode)Current!).Value);
                }

                _index++;
            }

            double value = double.Parse(text.ToString(), CultureInfo.InvariantCulture);
            return exponent is null ? value : Math.Pow(value, evaluator.Node(exponent));
        }

        private static double Factorial(double value)
        {
            if (value < 0 || value > 170 || Math.Abs(value - Math.Round(value)) > 1e-9)
            {
                throw new FormatException();
            }

            double result = 1;
            for (int k = 2; k <= (int)Math.Round(value); k++)
            {
                result *= k;
            }

            return result;
        }
    }
}
