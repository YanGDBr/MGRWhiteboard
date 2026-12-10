namespace MGR.Recognition.Geometry;

/// <summary>Formas editáveis reconhecidas a partir de traços livres.</summary>
public enum GeometricShapeKind
{
    Line,
    Arrow,
    Ellipse,
    Rectangle,
    Triangle,

    /// <summary>Outros polígonos de 4 a 6 lados (losango, paralelogramo, trapézio, pentágono, hexágono).</summary>
    Polygon,
}