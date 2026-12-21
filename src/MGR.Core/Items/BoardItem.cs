using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Core.Items;

/// <summary>Identificador estável de um item da lousa (imagem, texto ou forma).</summary>
public readonly record struct ItemId(Guid Value)
{
    public static ItemId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("N")[..8];
}

/// <summary>
/// Elemento da lousa que não é escrita à mão. Imutável, como os traços: mover, redimensionar ou
/// editar gera uma nova instância com o mesmo <see cref="Id"/> e <see cref="Version"/> maior.
/// </summary>
public abstract class BoardItem
{
    protected BoardItem(ItemId id, int version)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(version, 1);
        Id = id;
        Version = version;
    }

    public ItemId Id { get; }

    public int Version { get; }

    public abstract Bounds Bounds { get; }

    public abstract BoardItem Transform(Transform2D transform);

    /// <summary>O mesmo conteúdo com outro identificador, na versão 1 (uma cópia colada).</summary>
    public abstract BoardItem WithId(ItemId id);
}

/// <summary>Imagem colada na lousa. Os bytes ficam no documento, identificados por <see cref="ImageKey"/>.</summary>
public sealed class ImageItem : BoardItem
{
    public ImageItem(ItemId id, string imageKey, Bounds placement, int version = 1)
        : base(id, version)
    {
        ArgumentException.ThrowIfNullOrEmpty(imageKey);
        if (placement.IsEmpty || placement.Width <= 0 || placement.Height <= 0)
        {
            throw new ArgumentException("A imagem precisa de uma área com largura e altura.", nameof(placement));
        }

        ImageKey = imageKey;
        Placement = placement;
    }

    /// <summary>Chave estável para um conteúdo de imagem: hash SHA-256 (32 dígitos) + extensão.</summary>
    public static string KeyFor(byte[] content, string extension)
    {
        ArgumentNullException.ThrowIfNull(content);
        string ext = extension.TrimStart('.').ToLowerInvariant();
        string hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content))[..32];
        return $"{hash}.{ext}";
    }

    /// <summary>Chave do conteúdo (hash + extensão), também usada como nome do arquivo dentro do .mgrwb.</summary>
    public string ImageKey { get; }

    public Bounds Placement { get; }

    public override Bounds Bounds => Placement;

    public override BoardItem Transform(Transform2D transform) => new ImageItem(Id, ImageKey, transform.Apply(Placement), Version + 1);

    public override BoardItem WithId(ItemId id) => new ImageItem(id, ImageKey, Placement);
}

/// <summary>
/// Cartão que esconde uma região da lousa (a resposta de um exercício, para refazer e conferir depois).
/// Só cobre: o que está embaixo continua intacto. Mostrar ou esconder é estado da tela, não do documento.
/// </summary>
public sealed class CoverItem : BoardItem
{
    public CoverItem(ItemId id, Bounds placement, int version = 1)
        : base(id, version)
    {
        if (placement.IsEmpty || placement.Width <= 0 || placement.Height <= 0)
        {
            throw new ArgumentException("O cartão precisa de uma área com largura e altura.", nameof(placement));
        }

        Placement = placement;
    }

    public Bounds Placement { get; }

    public override Bounds Bounds => Placement;

    public override BoardItem Transform(Transform2D transform) => new CoverItem(Id, transform.Apply(Placement), Version + 1);

    public override BoardItem WithId(ItemId id) => new CoverItem(id, Placement);
}

/// <summary>
/// Tabela: grade de linhas e colunas iguais (tabela de valores, dados de laboratório). A escrita dentro
/// das células é escrita comum; as linhas da tabela separam as expressões de células vizinhas no
/// reconhecimento. A primeira linha é o cabeçalho, marcado com um traço mais grosso.
/// </summary>
public sealed class TableItem : BoardItem
{
    public TableItem(ItemId id, Bounds placement, int rows, int columns, StrokeStyle style, int version = 1)
        : base(id, version)
    {
        if (placement.IsEmpty || placement.Width <= 0 || placement.Height <= 0)
        {
            throw new ArgumentException("A tabela precisa de uma área com largura e altura.", nameof(placement));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        Placement = placement;
        Rows = rows;
        Columns = columns;
        Style = style;
    }

    public Bounds Placement { get; }

    public int Rows { get; }

    public int Columns { get; }

    public StrokeStyle Style { get; }

    public double CellWidth => Placement.Width / Columns;

    public double CellHeight => Placement.Height / Rows;

    public override Bounds Bounds => Placement;

    /// <summary>Todas as linhas da grade: a borda e as divisões entre células.</summary>
    public IEnumerable<Segment> Lines
    {
        get
        {
            Bounds p = Placement;
            for (int r = 0; r <= Rows; r++)
            {
                double y = p.Top + (r * CellHeight);
                yield return new Segment(p.Left, y, p.Right, y);
            }

            for (int c = 0; c <= Columns; c++)
            {
                double x = p.Left + (c * CellWidth);
                yield return new Segment(x, p.Top, x, p.Bottom);
            }
        }
    }

    /// <summary>Com uma linha ou coluna a mais ou a menos (a área cresce ou encolhe uma célula).</summary>
    public TableItem Resize(int rowDelta, int columnDelta)
    {
        int rows = Math.Max(1, Rows + rowDelta), columns = Math.Max(1, Columns + columnDelta);
        var placement = new Bounds(
            Placement.Left, Placement.Top, Placement.Left + (CellWidth * columns), Placement.Top + (CellHeight * rows));
        return new TableItem(Id, placement, rows, columns, Style, Version + 1);
    }

    public TableItem Restyle(StrokeStyle style) => new(Id, Placement, Rows, Columns, style, Version + 1);

    public override BoardItem Transform(Transform2D transform) =>
        new TableItem(Id, transform.Apply(Placement), Rows, Columns, Style, Version + 1);

    public override BoardItem WithId(ItemId id) => new TableItem(id, Placement, Rows, Columns, Style);
}

/// <summary>Texto digitado. A área é medida pela interface ao criar ou editar.</summary>
public sealed class TextItem : BoardItem
{
    public TextItem(ItemId id, string text, Bounds placement, double fontSize, uint colorArgb, int version = 1, bool isFormula = false)
        : base(id, version)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(fontSize);
        Text = text;
        Placement = placement;
        FontSize = fontSize;
        ColorArgb = colorArgb;
        IsFormula = isFormula;
    }

    public string Text { get; }

    /// <summary>
    /// Fórmula digitada ("x^2 + 2x = 3"): o texto é a fonte e é desenhado como notação matemática.
    /// Guardar a fonte, e não a árvore, deixa a pessoa editar o que digitou.
    /// </summary>
    public bool IsFormula { get; }

    public Bounds Placement { get; }

    public double FontSize { get; }

    public uint ColorArgb { get; }

    public override Bounds Bounds => Placement;

    /// <summary>Redimensionar escala o tamanho da fonte pela escala vertical.</summary>
    public override BoardItem Transform(Transform2D transform) =>
        new TextItem(Id, Text, transform.Apply(Placement), FontSize * Math.Abs(transform.ScaleY), ColorArgb, Version + 1, IsFormula);

    public TextItem WithText(string text, Bounds placement) => new(Id, text, placement, FontSize, ColorArgb, Version + 1, IsFormula);

    public TextItem WithColor(uint colorArgb) => new(Id, Text, Placement, FontSize, colorArgb, Version + 1, IsFormula);

    public override BoardItem WithId(ItemId id) => new TextItem(id, Text, Placement, FontSize, ColorArgb, 1, IsFormula);
}

/// <summary>Como o interior de uma forma ou sólido é pintado, na cor da forma.</summary>
public enum FillStyle
{
    /// <summary>Só o contorno.</summary>
    None,

    /// <summary>Cor clara (translúcida): a escrita por baixo continua aparecendo.</summary>
    Light,

    /// <summary>Cor cheia.</summary>
    Solid,
}

/// <summary>Tipos de forma geométrica editável.</summary>
public enum ShapeKind
{
    Line,
    Arrow,
    Ellipse,
    Rectangle,
    Triangle,

    /// <summary>Polígono de 3 ou mais vértices (losango, paralelogramo, trapézio, pentágono, hexágono).</summary>
    Polygon,

    /// <summary>Linha aberta de 2 ou mais pontos (onda, parábola, gráfico, curva de energia), sem interior.</summary>
    Curve,
}

/// <summary>
/// Forma geométrica regular produzida pela ferramenta Formas. Pontos de controle:
/// reta e seta, início e fim (a ponta da seta no fim); elipse, o centro e as extremidades dos
/// dois semieixos (permite elipse inclinada); retângulo e triângulo, os vértices em ordem.
/// </summary>
public sealed class ShapeItem : BoardItem
{
    public ShapeItem(ItemId id, ShapeKind kind, ImmutableArray<(double X, double Y)> points, StrokeStyle style, int version = 1, FillStyle fill = FillStyle.None,
        ImmutableArray<Stroke> originalInk = default)
        : base(id, version)
    {
        OriginalInk = originalInk.IsDefault ? [] : originalInk;
        int expected = kind switch
        {
            ShapeKind.Rectangle => 4,
            ShapeKind.Triangle or ShapeKind.Ellipse => 3,
            ShapeKind.Polygon => Math.Max(3, points.IsDefault ? 0 : points.Length),
            ShapeKind.Curve => Math.Max(2, points.IsDefault ? 0 : points.Length),
            _ => 2,
        };
        if (points.IsDefault || points.Length != expected)
        {
            throw new ArgumentException($"A forma {kind} precisa de {expected} pontos.", nameof(points));
        }

        Kind = kind;
        Points = points;
        Style = style;
        // Reta e seta não têm interior para preencher.
        Fill = kind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.Curve ? FillStyle.None : fill;
        Bounds = (kind == ShapeKind.Ellipse ? EllipseBounds(points) : points.Aggregate(Bounds.Empty, (b, p) => b.Include(p.X, p.Y)))
            .Inflate(style.Width / 2);
    }

    public ShapeKind Kind { get; }

    /// <summary>Traços originais na posição atual da forma. Formas prontas não têm manuscrito.</summary>
    public ImmutableArray<Stroke> OriginalInk { get; }

    public ImmutableArray<(double X, double Y)> Points { get; }

    public StrokeStyle Style { get; }

    /// <summary>Contorno só, preenchimento claro (translúcido) ou cheio.</summary>
    public FillStyle Fill { get; }

    public override Bounds Bounds { get; }

    public override BoardItem Transform(Transform2D transform) =>
        new ShapeItem(Id, Kind, [.. Points.Select(p => transform.Apply(p.X, p.Y))], Style, Version + 1, Fill,
            [.. OriginalInk.Select(s => s.Transform(transform))]);

    public override BoardItem WithId(ItemId id) => new ShapeItem(id, Kind, Points, Style, 1, Fill, OriginalInk);

    public ShapeItem Restyle(StrokeStyle style, FillStyle fill) => new(Id, Kind, Points, style, Version + 1, fill, OriginalInk);

    /// <summary>A forma girada em volta do centro (ângulo em radianos, horário na tela).</summary>
    public ShapeItem Rotate(double centerX, double centerY, double angle) =>
        new(Id, Kind, [.. Points.Select(p => Transform2D.Rotate(p.X, p.Y, centerX, centerY, angle))], Style, Version + 1, Fill,
            [.. OriginalInk.Select(s => s.Rotate(centerX, centerY, angle))]);

    /// <summary>Caixa exata da elipse c + a·cos t + b·sin t.</summary>
    private static Bounds EllipseBounds(ImmutableArray<(double X, double Y)> points)
    {
        (double cx, double cy) = points[0];
        double ax = points[1].X - cx, ay = points[1].Y - cy;
        double bx = points[2].X - cx, by = points[2].Y - cy;
        double hx = Math.Sqrt((ax * ax) + (bx * bx));
        double hy = Math.Sqrt((ay * ay) + (by * by));
        return new Bounds(cx - hx, cy - hy, cx + hx, cy + hy);
    }
}

/// <summary>Sólidos geométricos que a ferramenta Sólidos 3D desenha.</summary>
public enum SolidKind
{
    Cube,

    /// <summary>Paralelepípedo (bloco retangular).</summary>
    Box,

    TriangularPrism,

    /// <summary>Pirâmide de base quadrada.</summary>
    Pyramid,

    Cylinder,
    Cone,
    Sphere,
}

/// <summary>
/// Sólido geométrico desenhado em perspectiva (como nos livros: frente de face, profundidade em diagonal
/// e arestas escondidas tracejadas) dentro de <see cref="Placement"/>. O desenho é calculado na hora a
/// partir do tipo e da área; o documento guarda só isso.
/// </summary>
public sealed class SolidItem : BoardItem
{
    public SolidItem(ItemId id, SolidKind kind, Bounds placement, StrokeStyle style, int version = 1, FillStyle fill = FillStyle.None)
        : base(id, version)
    {
        if (placement.IsEmpty || placement.Width <= 0 || placement.Height <= 0)
        {
            throw new ArgumentException("O sólido precisa de uma área.", nameof(placement));
        }

        Kind = kind;
        Placement = placement;
        Style = style;
        Fill = fill;
    }

    public SolidKind Kind { get; }

    public Bounds Placement { get; }

    public StrokeStyle Style { get; }

    /// <summary>Contorno só, faces com cor clara (translúcida) ou faces cheias, sombreadas.</summary>
    public FillStyle Fill { get; }

    public override Bounds Bounds => Placement.Inflate(Style.Width / 2);

    public override BoardItem Transform(Transform2D transform) => new SolidItem(Id, Kind, transform.Apply(Placement), Style, Version + 1, Fill);

    public override BoardItem WithId(ItemId id) => new SolidItem(id, Kind, Placement, Style, 1, Fill);

    public SolidItem Restyle(StrokeStyle style, FillStyle fill) => new(Id, Kind, Placement, style, Version + 1, fill);
}
