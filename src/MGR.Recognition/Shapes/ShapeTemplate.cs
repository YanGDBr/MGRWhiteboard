using MGR.Core.Geometry;

namespace MGR.Recognition.Shapes;

/// <summary>De onde veio um exemplo de forma.</summary>
public enum TemplateSource
{
    /// <summary>Exemplo padrão que acompanha o aplicativo.</summary>
    Default,

    /// <summary>Exemplo cadastrado pela pessoa em "Minha caligrafia" ou por "Ensinar este símbolo".</summary>
    Personal,
}

/// <summary>Exemplo rotulado de uma classe de forma (ex.: "x", "2", "hline").</summary>
public sealed class ShapeTemplate
{
    public ShapeTemplate(string shapeClass, IReadOnlyList<IReadOnlyList<InkPoint>> strokes, TemplateSource source)
    {
        ArgumentException.ThrowIfNullOrEmpty(shapeClass);
        ArgumentNullException.ThrowIfNull(strokes);
        Id = Guid.NewGuid();
        ShapeClass = shapeClass;
        Source = source;
        Strokes = strokes;
        Cloud = PointCloud.FromStrokes(strokes);
    }

    public Guid Id { get; }

    public string ShapeClass { get; }

    public TemplateSource Source { get; }

    /// <summary>Traços originais, guardados para salvar o perfil e mostrar a prévia.</summary>
    public IReadOnlyList<IReadOnlyList<InkPoint>> Strokes { get; }

    public PointCloud Cloud { get; }
}
