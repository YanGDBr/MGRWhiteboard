namespace MGR.Recognition.Shapes;

/// <summary>Significados possíveis de cada classe de forma, para a lista "Outras leituras".</summary>
public static class ShapeMeanings
{
    public static IReadOnlyList<string> For(string shapeClass) => shapeClass switch
    {
        ShapeClasses.X => ["x", "×"],
        ShapeClasses.HorizontalLine => ["−"],
        ShapeClasses.EqualsSign => ["="],
        ShapeClasses.Plus => ["+"],
        ShapeClasses.ArrowRight => ["→"],
        ShapeClasses.ArrowLeft => ["←"],
        ShapeClasses.HarpoonRight => ["⇀"],
        ShapeClasses.HarpoonLeft => ["↽"],
        ShapeClasses.Dot => ["·"],
        _ when ShapeClasses.IsDigit(shapeClass) => [shapeClass],
        _ => [],
    };

    /// <summary>Classe de forma que desenha um significado (o inverso de <see cref="For"/>), se houver.</summary>
    public static string? ShapeOf(string meaning) => meaning switch
    {
        "x" or "×" => ShapeClasses.X,
        "−" => ShapeClasses.HorizontalLine,
        "=" => ShapeClasses.EqualsSign,
        "+" => ShapeClasses.Plus,
        "→" => ShapeClasses.ArrowRight,
        "←" => ShapeClasses.ArrowLeft,
        "⇀" => ShapeClasses.HarpoonRight,
        "↽" => ShapeClasses.HarpoonLeft,
        "·" => ShapeClasses.Dot,
        { Length: 1 } d when ShapeClasses.IsDigit(d) => d,
        _ => null,
    };
}
