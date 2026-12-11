using System.Collections.Immutable;

using MGR.Core.Ink;

namespace MGR.Core.Items;

/// <summary>Desenho pronto que a pessoa insere na lousa e depois edita como qualquer forma.</summary>
public enum Diagram
{
    // Matemática
    CartesianPlane,
    NumberLine,
    Interval,
    TrigCircle,
    Venn2,
    Venn3,
    ProbabilityTree,

    // Física
    ConvergingLens,
    DivergingLens,
    ConcaveMirror,
    ConvexMirror,
    Reflection,
    Refraction,
    Prism,
    Wave,
    Pendulum,
    MassSpring,
    AtwoodPulley,
    TablePulley,
    Lever,
    LiquidContainer,
    HydraulicPress,
    PositiveCharge,
    NegativeCharge,
    Dipole,
    BarMagnet,
    WireField,
    Solenoid,
    PressureVolume,
    HeatingCurve,
    KinematicsGraphs,

    // Química
    LewisWater,
    MolecularGeometries,
    Exothermic,
    Endothermic,
    ActivationEnergy,
    Glassware,
    Titration,
    DaniellCell,
    Electrolysis,
    ChiralCarbon,
    CisTrans,
    BohrAtom,
    PaulingDiagram,

    // Consulta
    TrigValues,
    Constants,
    SiPrefixes,
    KinematicsFormulas,
    DynamicsFormulas,
    ElectricityFormulas,
    AreaFormulas,
    ChemistryFormulas,
    ReductionPotentials,
}

/// <summary>Matéria do desenho pronto, para o menu.</summary>
public enum DiagramSubject
{
    Mathematics,
    Physics,
    Chemistry,
    Reference,
}

/// <summary>Como o rótulo se apoia no ponto: centrado, à direita do ponto, à esquerda, acima ou abaixo.</summary>
public enum LabelAnchor
{
    Center,
    Left,
    Right,
    Above,
    Below,
}

/// <summary>Tipo de rótulo: fórmula digitada, chave de um texto da interface ou texto da própria pessoa (dados de tabela).</summary>
public enum LabelKind
{
    Formula,
    Key,
    Text,
}

/// <summary>
/// Rótulo de um desenho pronto, no ponto (<see cref="X"/>, <see cref="Y"/>) da lousa. Fórmula é escrita como a
/// fórmula digitada (x, π/2, λ, F_1); palavra é a chave do texto da interface (os textos ficam nos recursos).
/// </summary>
public sealed record DiagramLabel(string Text, LabelKind Kind, double X, double Y, double FontSize, LabelAnchor Anchor)
{
    public bool IsFormula => Kind == LabelKind.Formula;
}

/// <summary>Formas e rótulos de um desenho pronto, já na posição da lousa.</summary>
public sealed record DiagramSketch(ImmutableArray<BoardItem> Items, ImmutableArray<DiagramLabel> Labels);

/// <summary>
/// Desenhos prontos de matemática, física e química, feitos das formas comuns da lousa (retas, setas, elipses,
/// curvas e polígonos) e de rótulos. Depois de inseridos, são formas como as outras: dá para mover, mudar a cor,
/// apagar uma parte.
/// </summary>
public static partial class Diagrams
{
    /// <summary>Cor de destaque (trecho do intervalo, raios notáveis, nível de energia).</summary>
    public const uint AccentColor = 0xFF2F6FDE;

    /// <summary>Lado de um quadradinho do plano cartesiano (uma unidade), em pontos da lousa.</summary>
    public const double CartesianUnit = 30;

    /// <summary>Unidades de cada lado da origem no plano cartesiano.</summary>
    public const int CartesianHalf = 6;

    public static DiagramSubject SubjectOf(Diagram diagram) => diagram switch
    {
        >= Diagram.ConvergingLens and <= Diagram.KinematicsGraphs => DiagramSubject.Physics,
        >= Diagram.TrigValues => DiagramSubject.Reference,
        >= Diagram.LewisWater => DiagramSubject.Chemistry,
        _ => DiagramSubject.Mathematics,
    };

    /// <summary>Monta o desenho com o canto de cima à esquerda em <paramref name="origin"/>.</summary>
    public static DiagramSketch Build(Diagram diagram, (double X, double Y) origin, StrokeStyle style)
    {
        var sketch = new Sketch(origin, style);
        switch (diagram)
        {
            case Diagram.CartesianPlane:
                CartesianPlane(sketch);
                break;
            case Diagram.NumberLine:
                NumberLine(sketch, interval: false);
                break;
            case Diagram.Interval:
                NumberLine(sketch, interval: true);
                break;
            case Diagram.TrigCircle:
                TrigCircle(sketch);
                break;
            case Diagram.Venn2:
                Venn(sketch, three: false);
                break;
            case Diagram.Venn3:
                Venn(sketch, three: true);
                break;
            case Diagram.ProbabilityTree:
                ProbabilityTree(sketch);
                break;
            default:
                if (!BuildPhysics(diagram, sketch) && !BuildChemistry(diagram, sketch) && !BuildReference(diagram, sketch))
                {
                    throw new ArgumentOutOfRangeException(nameof(diagram), diagram, "Desenho desconhecido.");
                }

                break;
        }

        return sketch.Build();
    }

    /// <summary>
    /// Gráfico de uma função de x num plano cartesiano novo, de −6 a 6 nos dois eixos, na cor de destaque. A curva
    /// é calculada a cada 1/16 de unidade e se parte onde a função não tem valor, sai do plano ou salta (assíntota,
    /// como em 1/x), para não ligar pedaços que não se tocam.
    /// </summary>
    public static DiagramSketch FunctionGraph(Func<double, double?> function, (double X, double Y) origin, StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(function);
        var sketch = new Sketch(origin, style);
        CartesianPlane(sketch);
        double u = CartesianUnit, c = CartesianHalf * u, limit = CartesianHalf + 0.5;
        var piece = new List<(double X, double Y)>();
        double? previous = null;
        void Flush()
        {
            if (piece.Count >= 2)
            {
                sketch.Curve(piece, sketch.Accent);
            }

            piece = [];
        }

        for (int i = 0; i <= 16 * 2 * CartesianHalf; i++)
        {
            double x = -CartesianHalf + (i / 16.0);
            double? y = function(x);
            if (y is not { } value || Math.Abs(value) > limit || (previous is { } before && Math.Abs(value - before) > 3))
            {
                Flush();
                previous = y is { } v && Math.Abs(v) <= limit ? v : null;
                if (previous is { } start)
                {
                    piece.Add((c + (x * u), c - (start * u)));
                }

                continue;
            }

            piece.Add((c + (x * u), c - (value * u)));
            previous = value;
        }

        Flush();
        return sketch.Build();
    }

    /// <summary>
    /// Plano cartesiano: eixos com seta, marcas e números de −5 a 5, os nomes x e y e a origem O. O centro fica
    /// em (<see cref="CartesianHalf"/>, <see cref="CartesianHalf"/>) unidades a partir do canto.
    /// </summary>
    private static void CartesianPlane(Sketch s)
    {
        double u = CartesianUnit, size = 2 * CartesianHalf * u, c = CartesianHalf * u;
        s.Arrow(0, c, size, c);
        s.Arrow(c, size, c, 0);
        for (int k = -CartesianHalf + 1; k < CartesianHalf; k++)
        {
            if (k == 0)
            {
                continue;
            }

            double p = c + (k * u);
            s.Line(p, c - 4, p, c + 4, s.Thin);
            s.Line(c - 4, size - p, c + 4, size - p, s.Thin);
            s.Formula(k.ToString(System.Globalization.CultureInfo.InvariantCulture), p, c + 8, LabelAnchor.Below, 11);
            s.Formula(k.ToString(System.Globalization.CultureInfo.InvariantCulture), c - 8, size - p, LabelAnchor.Right, 11);
        }

        s.Formula("x", size, c + 8, LabelAnchor.Below);
        s.Formula("y", c + 10, 0, LabelAnchor.Left);
        s.Formula("O", c - 6, c + 6, LabelAnchor.Right, 13);
    }

    /// <summary>Reta numérica de −6 a 6; no intervalo, o trecho de 1 a 4 em destaque, fechado em 1 e aberto em 4.</summary>
    private static void NumberLine(Sketch s, bool interval)
    {
        double u = CartesianUnit, y = 30, zero = 6.5 * u;
        s.Arrow(0, y, 13.5 * u, y);
        for (int k = -6; k <= 6; k++)
        {
            double x = zero + (k * u);
            s.Line(x, y - 5, x, y + 5, s.Thin);
            s.Formula(k.ToString(System.Globalization.CultureInfo.InvariantCulture), x, y + 10, LabelAnchor.Below, 11);
        }

        if (interval)
        {
            double from = zero + u, to = zero + (4 * u);
            s.Line(from, y, to, y, s.Accent);
            s.Dot(from, y, 5, filled: true, s.Accent);
            s.Dot(to, y, 5, filled: false, s.Accent);
            s.Formula("[1,4[", (from + to) / 2, y - 12, LabelAnchor.Above);
        }
    }

    /// <summary>
    /// Ciclo trigonométrico: circunferência de raio 1, eixos do cosseno (horizontal), do seno (vertical) e da
    /// tangente (vertical, tocando o círculo em 0), quadrantes e os arcos notáveis marcados.
    /// </summary>
    private static void TrigCircle(Sketch s)
    {
        double r = 130, c = 180;
        s.Arrow(c - r - 40, c, c + r + 50, c);
        s.Arrow(c, c + r + 40, c, c - r - 50);
        s.Line(c + r, c + r + 30, c + r, c - r - 30, s.Thin);
        s.Ellipse(c, c, r, r);
        s.Formula(@"\cos", c + r + 50, c + 8, LabelAnchor.Below, 14);
        s.Formula(@"\sin", c + 8, c - r - 50, LabelAnchor.Left, 14);
        s.Formula(@"\tan", c + r + 6, c - r - 30, LabelAnchor.Left, 14);
        (double Degrees, string Label)[] notable =
        [
            (30, @"\frac{π}{6}"), (45, @"\frac{π}{4}"), (60, @"\frac{π}{3}"), (90, @"\frac{π}{2}"),
            (120, @"\frac{2π}{3}"), (135, @"\frac{3π}{4}"), (150, @"\frac{5π}{6}"), (180, "π"),
            (210, @"\frac{7π}{6}"), (225, @"\frac{5π}{4}"), (240, @"\frac{4π}{3}"), (270, @"\frac{3π}{2}"),
            (300, @"\frac{5π}{3}"), (315, @"\frac{7π}{4}"), (330, @"\frac{11π}{6}"), (0, "0"),
        ];
        foreach ((double degrees, string label) in notable)
        {
            double a = degrees * Math.PI / 180, x = c + (r * Math.Cos(a)), y = c - (r * Math.Sin(a));
            s.Dot(x, y, 3, filled: true);
            double lx = c + ((r + 28) * Math.Cos(a)), ly = c - ((r + 28) * Math.Sin(a));
            s.Formula(label, lx, ly, LabelAnchor.Center, 11);
        }

        s.Formula("I", c + 50, c - 50, LabelAnchor.Center, 13);
        s.Formula("II", c - 50, c - 50, LabelAnchor.Center, 13);
        s.Formula("III", c - 50, c + 50, LabelAnchor.Center, 13);
        s.Formula("IV", c + 50, c + 50, LabelAnchor.Center, 13);
    }

    /// <summary>Diagrama de Venn: o universo U e dois (A, B) ou três (A, B, C) conjuntos que se cruzam.</summary>
    private static void Venn(Sketch s, bool three)
    {
        double width = 380, height = three ? 330 : 240;
        s.Rectangle(0, 0, width, height);
        s.Formula("U", 12, 10, LabelAnchor.Left, 16);
        double r = 85, y = three ? 130 : height / 2;
        s.Ellipse(140, y, r, r);
        s.Ellipse(240, y, r, r);
        s.Formula("A", 105, y - r + 18, LabelAnchor.Center);
        s.Formula("B", 275, y - r + 18, LabelAnchor.Center);
        if (three)
        {
            s.Ellipse(190, y + 85, r, r);
            s.Formula("C", 190, y + 85 + r - 18, LabelAnchor.Center);
        }
    }

    /// <summary>Árvore de probabilidades: A e Ā no primeiro nível, B e B̄ no segundo, com a probabilidade de cada ramo.</summary>
    private static void ProbabilityTree(Sketch s)
    {
        (double X, double Y) root = (10, 150);
        s.Dot(root.X, root.Y, 4, filled: true);
        (double X, double Y)[] first = [(160, 70), (160, 230)];
        string[] firstNames = ["A", @"\overline{A}"];
        string[] firstProbabilities = ["p", "1−p"];
        for (int i = 0; i < 2; i++)
        {
            s.Line(root.X, root.Y, first[i].X - 14, first[i].Y);
            s.Formula(firstNames[i], first[i].X, first[i].Y, LabelAnchor.Center);
            s.Formula(firstProbabilities[i], (root.X + first[i].X) / 2, ((root.Y + first[i].Y) / 2) + (i == 0 ? -14 : 14), i == 0 ? LabelAnchor.Above : LabelAnchor.Below, 13);
            for (int j = 0; j < 2; j++)
            {
                (double X, double Y) leaf = (320, first[i].Y + (j == 0 ? -40 : 40));
                s.Line(first[i].X + 14, first[i].Y, leaf.X - 14, leaf.Y);
                s.Formula(j == 0 ? "B" : @"\overline{B}", leaf.X, leaf.Y, LabelAnchor.Center);
                s.Formula(j == 0 ? "q" : "1−q", (first[i].X + leaf.X) / 2, ((first[i].Y + leaf.Y) / 2) + (j == 0 ? -10 : 10), j == 0 ? LabelAnchor.Above : LabelAnchor.Below, 12);
            }
        }
    }

    /// <summary>Monta as formas e os rótulos com coordenadas relativas ao canto do desenho.</summary>
    internal sealed class Sketch((double X, double Y) origin, StrokeStyle style)
    {
        private readonly List<BoardItem> _items = [];
        private readonly List<DiagramLabel> _labels = [];

        public StrokeStyle Style => style;

        /// <summary>Traço fino (marcas, eixos auxiliares).</summary>
        public StrokeStyle Thin => style with { Width = Math.Max(1, style.Width * 0.6) };

        /// <summary>Traço de destaque, mais grosso e na cor de destaque.</summary>
        public StrokeStyle Accent => new(AccentColor, style.Width * 1.6);

        public (double X, double Y) At(double x, double y) => (origin.X + x, origin.Y + y);

        public void Line(double x1, double y1, double x2, double y2, StrokeStyle? stroke = null) =>
            _items.Add(new ShapeItem(ItemId.New(), ShapeKind.Line, [At(x1, y1), At(x2, y2)], stroke ?? style));

        public void Arrow(double x1, double y1, double x2, double y2, StrokeStyle? stroke = null) =>
            _items.Add(new ShapeItem(ItemId.New(), ShapeKind.Arrow, [At(x1, y1), At(x2, y2)], stroke ?? style));

        public void Ellipse(double cx, double cy, double rx, double ry, FillStyle fill = FillStyle.None, StrokeStyle? stroke = null) =>
            _items.Add(new ShapeItem(ItemId.New(), ShapeKind.Ellipse, [At(cx, cy), At(cx + rx, cy), At(cx, cy + ry)], stroke ?? style, fill: fill));

        public void Dot(double cx, double cy, double radius, bool filled, StrokeStyle? stroke = null) =>
            Ellipse(cx, cy, radius, radius, filled ? FillStyle.Solid : FillStyle.None, stroke);

        public void Rectangle(double left, double top, double right, double bottom, FillStyle fill = FillStyle.None, StrokeStyle? stroke = null) =>
            _items.Add(new ShapeItem(ItemId.New(), ShapeKind.Rectangle, [At(left, top), At(right, top), At(right, bottom), At(left, bottom)], stroke ?? style, fill: fill));

        public void Polygon(IEnumerable<(double X, double Y)> points, FillStyle fill = FillStyle.None, StrokeStyle? stroke = null) =>
            _items.Add(new ShapeItem(ItemId.New(), ShapeKind.Polygon, [.. points.Select(p => At(p.X, p.Y))], stroke ?? style, fill: fill));

        public void Curve(IEnumerable<(double X, double Y)> points, StrokeStyle? stroke = null) =>
            _items.Add(new ShapeItem(ItemId.New(), ShapeKind.Curve, [.. points.Select(p => At(p.X, p.Y))], stroke ?? style));

        public void Item(BoardItem item) => _items.Add(item);

        public void Formula(string text, double x, double y, LabelAnchor anchor, double size = 16)
        {
            (double ax, double ay) = At(x, y);
            _labels.Add(new DiagramLabel(text, LabelKind.Formula, ax, ay, size, anchor));
        }

        /// <summary>Palavra: <paramref name="key"/> é a chave do texto, sem o prefixo "Diagram.Label.".</summary>
        public void Word(string key, double x, double y, LabelAnchor anchor, double size = 14)
        {
            (double ax, double ay) = At(x, y);
            _labels.Add(new DiagramLabel($"Diagram.Label.{key}", LabelKind.Key, ax, ay, size, anchor));
        }

        public void Label(string text, LabelKind kind, double x, double y, LabelAnchor anchor, double size)
        {
            (double ax, double ay) = At(x, y);
            _labels.Add(new DiagramLabel(text, kind, ax, ay, size, anchor));
        }

        /// <summary>Texto como a pessoa escreveu (o nome de uma categoria da tabela).</summary>
        public void Text(string text, double x, double y, LabelAnchor anchor, double size = 13)
        {
            (double ax, double ay) = At(x, y);
            _labels.Add(new DiagramLabel(text, LabelKind.Text, ax, ay, size, anchor));
        }

        public DiagramSketch Build() => new([.. _items], [.. _labels]);
    }
}
