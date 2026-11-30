using System.Globalization;

using Avalonia.Media;

using MGR.Core.Geometry;

namespace MGR.App.Board;

/// <summary>Formata e mede os textos digitados da lousa (fonte da interface).</summary>
public static class TextLayout
{
    private static readonly Typeface Typeface = new(FontFamily.Default);

    public static FormattedText Format(string text, double fontSize, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Typeface, fontSize, brush);

    /// <summary>Área ocupada pelo texto com o canto superior esquerdo em (<paramref name="left"/>, <paramref name="top"/>).</summary>
    public static Bounds Measure(string text, double fontSize, double left, double top)
    {
        FormattedText formatted = Format(text.Length == 0 ? " " : text, fontSize, Brushes.Black);
        return new Bounds(left, top, left + Math.Max(formatted.WidthIncludingTrailingWhitespace, fontSize * 0.5), top + formatted.Height);
    }
}
