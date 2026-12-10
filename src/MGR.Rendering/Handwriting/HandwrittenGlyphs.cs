using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace MGR.Rendering.Handwriting;

/// <summary>
/// Traçado de um símbolo da escrita caprichada, em unidades de em: a linha de base fica em y = 0
/// e y cresce para baixo. Cada traço é uma polilinha densa, na ordem em que a caneta passa.
/// </summary>
public sealed record HandwrittenGlyph(string Symbol, double Advance, ImmutableArray<ImmutableArray<(double X, double Y)>> Strokes)
{
    /// <summary>Traço de um ponto só (o pingo do i, o ponto da multiplicação).</summary>
    public static bool IsDot(ImmutableArray<(double X, double Y)> stroke) => stroke.Length == 1;
}

/// <summary>
/// Os traçados da escrita à mão caprichada, lidos de Glyphs.txt (embutido no assembly). O arquivo é
/// a fonte única: o app e a prévia (tools/handwriting/preview.py) leem o mesmo texto.
/// </summary>
public sealed class HandwrittenGlyphs
{
    private const double SampleStep = 0.008;

    private static readonly Lazy<HandwrittenGlyphs> LazyDefault = new(() => Parse(ReadResource()));

    private readonly FrozenDictionary<string, HandwrittenGlyph> _glyphs;

    private HandwrittenGlyphs(Dictionary<string, HandwrittenGlyph> glyphs) =>
        _glyphs = glyphs.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Traçados que acompanham o app.</summary>
    public static HandwrittenGlyphs Default => LazyDefault.Value;

    public IEnumerable<string> Symbols => _glyphs.Keys;

    public bool TryGet(string symbol, [NotNullWhen(true)] out HandwrittenGlyph? glyph) => _glyphs.TryGetValue(symbol, out glyph);

    /// <summary>Todos os caracteres do texto têm traçado (um texto de várias letras é escrito letra a letra).</summary>
    public bool CanWrite(string text) => !string.IsNullOrEmpty(text) && Characters(text).All(_glyphs.ContainsKey);

    /// <summary>Largura do texto escrito, em em.</summary>
    public double AdvanceOf(string text) => Characters(text).Sum(c => _glyphs[c].Advance);

    /// <summary>Caracteres do texto, juntando pares substitutos.</summary>
    public static IEnumerable<string> Characters(string text)
    {
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            yield return elements.GetTextElement();
        }
    }

    /// <summary>Lê o formato de Glyphs.txt. Lança <see cref="FormatException"/> com o número da linha se algo estiver errado.</summary>
    public static HandwrittenGlyphs Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var glyphs = new Dictionary<string, HandwrittenGlyph>(StringComparer.Ordinal);
        string[] lines = text.Split('\n');
        for (int n = 0; n < lines.Length; n++)
        {
            string line = lines[n].Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            try
            {
                HandwrittenGlyph glyph = ParseLine(line);
                if (!glyphs.TryAdd(glyph.Symbol, glyph))
                {
                    throw new FormatException($"símbolo repetido \"{glyph.Symbol}\"");
                }
            }
            catch (Exception ex) when (ex is FormatException or IndexOutOfRangeException or ArgumentException)
            {
                throw new FormatException($"Glyphs.txt, linha {n + 1}: {ex.Message}", ex);
            }
        }

        return new HandwrittenGlyphs(glyphs);
    }

    private static HandwrittenGlyph ParseLine(string line)
    {
        string[] parts = line.Split('|');
        string[] head = parts[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (head.Length != 2)
        {
            throw new FormatException("esperado \"símbolo avanço\" antes do primeiro traço");
        }

        string symbol = head[0].StartsWith("U+", StringComparison.Ordinal)
            ? char.ConvertFromUtf32(int.Parse(head[0].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            : head[0];
        double advance = Number(head[1]);
        ImmutableArray<ImmutableArray<(double X, double Y)>> strokes = [.. parts.Skip(1).Select(ParseStroke)];
        if (strokes.IsEmpty)
        {
            throw new FormatException($"\"{symbol}\" não tem traços");
        }

        return new HandwrittenGlyph(symbol, advance, strokes);
    }

    private static ImmutableArray<(double X, double Y)> ParseStroke(string text)
    {
        string[] tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var points = new List<(double X, double Y)>();
        int i = 0;
        double N(int k) => Number(tokens[i + k]);
        while (i < tokens.Length)
        {
            switch (tokens[i])
            {
                case "M":
                case "L":
                    Line(points, (N(1), N(2)));
                    i += 3;
                    break;
                case "D":
                    if (points.Count > 0 || i + 3 < tokens.Length)
                    {
                        throw new FormatException("o ponto (D) é um traço sozinho");
                    }

                    points.Add((N(1), N(2)));
                    i += 3;
                    break;
                case "Q":
                {
                    (double X, double Y) p0 = Last(points), c = (N(1), N(2)), p1 = (N(3), N(4));
                    Curve(points, t => Quadratic(p0, c, p1, t));
                    i += 5;
                    break;
                }

                case "C":
                {
                    (double X, double Y) p0 = Last(points), c1 = (N(1), N(2)), c2 = (N(3), N(4)), p1 = (N(5), N(6));
                    Curve(points, t => Cubic(p0, c1, c2, p1, t));
                    i += 7;
                    break;
                }

                case "E":
                    Arc(points, N(1), N(2), N(3), N(4), N(5), N(6));
                    i += 7;
                    break;
                default:
                    throw new FormatException($"comando desconhecido \"{tokens[i]}\"");
            }
        }

        if (points.Count == 0)
        {
            throw new FormatException("traço vazio");
        }

        return [.. points];
    }

    private static (double X, double Y) Last(List<(double X, double Y)> points) =>
        points.Count > 0 ? points[^1] : throw new FormatException("curva sem ponto inicial (comece o traço com M)");

    /// <summary>Reta amostrada a cada <see cref="SampleStep"/>, para a caneta ter pontos ao longo dela.</summary>
    private static void Line(List<(double X, double Y)> points, (double X, double Y) to)
    {
        if (points.Count == 0)
        {
            points.Add(to);
            return;
        }

        (double X, double Y) from = points[^1];
        double length = Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
        int steps = Math.Max(1, (int)Math.Ceiling(length / SampleStep));
        for (int k = 1; k <= steps; k++)
        {
            double t = (double)k / steps;
            points.Add((from.X + ((to.X - from.X) * t), from.Y + ((to.Y - from.Y) * t)));
        }
    }

    private static void Curve(List<(double X, double Y)> points, Func<double, (double X, double Y)> at)
    {
        // Comprimento aproximado pela poligonal grossa, para amostrar curvas longas com mais pontos.
        double length = 0;
        (double X, double Y) previous = at(0);
        for (int k = 1; k <= 16; k++)
        {
            (double X, double Y) p = at(k / 16.0);
            length += Math.Sqrt(((p.X - previous.X) * (p.X - previous.X)) + ((p.Y - previous.Y) * (p.Y - previous.Y)));
            previous = p;
        }

        int steps = Math.Max(4, (int)Math.Ceiling(length / SampleStep));
        for (int k = 1; k <= steps; k++)
        {
            points.Add(at((double)k / steps));
        }
    }

    private static void Arc(List<(double X, double Y)> points, double cx, double cy, double rx, double ry, double from, double to)
    {
        (double X, double Y) At(double degrees)
        {
            double a = degrees * Math.PI / 180;
            return (cx + (rx * Math.Cos(a)), cy + (ry * Math.Sin(a)));
        }

        // Um arco no meio do traço começa onde a caneta está: liga com uma reta se houver distância.
        Line(points, At(from));
        double length = Math.Abs(to - from) * Math.PI / 180 * Math.Max(rx, ry);
        int steps = Math.Max(8, (int)Math.Ceiling(length / SampleStep));
        for (int k = 1; k <= steps; k++)
        {
            points.Add(At(from + ((to - from) * k / steps)));
        }
    }

    private static (double X, double Y) Quadratic((double X, double Y) p0, (double X, double Y) c, (double X, double Y) p1, double t)
    {
        double u = 1 - t;
        return ((u * u * p0.X) + (2 * u * t * c.X) + (t * t * p1.X), (u * u * p0.Y) + (2 * u * t * c.Y) + (t * t * p1.Y));
    }

    private static (double X, double Y) Cubic((double X, double Y) p0, (double X, double Y) c1, (double X, double Y) c2, (double X, double Y) p1, double t)
    {
        double u = 1 - t;
        double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
        return ((a * p0.X) + (b * c1.X) + (c * c2.X) + (d * p1.X), (a * p0.Y) + (b * c1.Y) + (c * c2.Y) + (d * p1.Y));
    }

    private static double Number(string token) =>
        double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value)
            ? value
            : throw new FormatException($"número inválido \"{token}\"");

    private static string ReadResource()
    {
        using Stream stream = typeof(HandwrittenGlyphs).Assembly.GetManifestResourceStream("MGR.Rendering.Handwriting.Glyphs.txt")
            ?? throw new InvalidOperationException("Glyphs.txt não está embutido em MGR.Rendering.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
