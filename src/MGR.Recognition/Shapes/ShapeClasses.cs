namespace MGR.Recognition.Shapes;

/// <summary>
/// Classes de forma reconhecidas pelo $Q. Uma classe é um desenho, não um significado:
/// "x" pode ser a variável x ou o operador ×, e "hline" pode ser um menos ou a barra de uma fração.
/// O significado é decidido pelo analisador espacial.
/// </summary>
public static class ShapeClasses
{
    public const string X = "x";
    public const string HorizontalLine = "hline";
    public const string EqualsSign = "equals";
    public const string Plus = "plus";
    public const string ArrowRight = "arrow-right";
    public const string ArrowLeft = "arrow-left";
    public const string HarpoonRight = "harpoon-right";
    public const string HarpoonLeft = "harpoon-left";

    /// <summary>Ponto pequeno, decidido pelo tamanho (não pelo $Q): multiplicação "·".</summary>
    public const string Dot = "dot";

    public static string Digit(int value) =>
        value is >= 0 and <= 9 ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : throw new ArgumentOutOfRangeException(nameof(value));

    public static bool IsDigit(string shapeClass) => shapeClass is { Length: 1 } && char.IsAsciiDigit(shapeClass[0]);
}
