namespace MGR.Core.Ink;

/// <summary>Aparência do traço manuscrito.</summary>
/// <param name="ColorArgb">Cor no formato 0xAARRGGBB.</param>
/// <param name="Width">Espessura em unidades da lousa.</param>
public readonly record struct StrokeStyle(uint ColorArgb, double Width)
{
    public static StrokeStyle Default { get; } = new(0xFF1F2430, 2.5);
}
