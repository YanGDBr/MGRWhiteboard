namespace MGR.App.Board;

/// <summary>Cores e espessuras do marca-texto: tons claros e translúcidos, que deixam a escrita aparecer.</summary>
internal static class HighlighterDefaults
{
    /// <summary>Amarelo, com 40% de opacidade.</summary>
    public const uint Color = 0x66FFD43B;

    public const double Width = 16;

    public static readonly (string Key, uint Argb)[] Colors =
    [
        ("Highlighter.Color.Yellow", Color),
        ("Highlighter.Color.Green", 0x6669DB7C),
        ("Highlighter.Color.Pink", 0x66FF8CC6),
        ("Highlighter.Color.Blue", 0x6674C0FC),
        ("Highlighter.Color.Orange", 0x66FFA94D),
    ];

    public static readonly (string Key, double Width)[] Widths =
    [
        ("Pen.Width.Thin", 10),
        ("Pen.Width.Medium", Width),
        ("Pen.Width.Thick", 26),
    ];
}
