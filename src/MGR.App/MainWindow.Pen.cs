using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

using MGR.App.Board;
using MGR.Core.Ink;

namespace MGR.App;

/// <summary>
/// Painel de caneta (acima da barra de ferramentas, visível com as canetas e as formas): espessuras como
/// bolinhas de tamanho crescente e cores como bolinhas; a escolhida ganha um anel.
/// </summary>
public partial class MainWindow
{
    /// <summary>Cores oferecidas: a tinta do tema e cores que aparecem bem nos dois temas.</summary>
    internal static readonly (string Key, uint Argb)[] PenColorChoices =
    [
        ("Pen.Color.Ink", StrokeStyle.Default.ColorArgb),
        ("Pen.Color.Blue", 0xFF2F6FDB),
        ("Pen.Color.Red", 0xFFD93B3B),
        ("Pen.Color.Green", 0xFF2E9E5B),
        ("Pen.Color.Orange", 0xFFE8862A),
        ("Pen.Color.Purple", 0xFF8A4FD6),
    ];

    internal static readonly (string Key, double Width)[] PenWidthChoices =
    [
        ("Pen.Width.Thin", 1.5),
        ("Pen.Width.Medium", StrokeStyle.Default.Width),
        ("Pen.Width.Thick", 4.5),
    ];

    private readonly List<(Button Button, Shape Dot, uint Argb)> _colorSwatches = [];
    private readonly List<(Button Button, Shape Dot, double Width)> _widthSwatches = [];

    private void SetUpPen()
    {
        foreach ((string key, double width) in PenWidthChoices)
        {
            double diameter = 4 + (width * 1.6);
            var dot = new Ellipse { Width = diameter, Height = diameter };
            var swatch = new Button { Content = dot };
            swatch.Classes.Add("swatch");
            ToolTip.SetTip(swatch, Text(key));
            swatch.Click += (_, _) => SetPenStyle(Board.PenStyle with { Width = width });
            PenWidths.Children.Add(swatch);
            _widthSwatches.Add((swatch, dot, width));
        }

        foreach ((string key, uint argb) in PenColorChoices)
        {
            var dot = new Ellipse { Width = 16, Height = 16 };
            var swatch = new Button { Content = dot };
            swatch.Classes.Add("swatch");
            ToolTip.SetTip(swatch, Text(key));
            swatch.Click += (_, _) => SetPenStyle(Board.PenStyle with { ColorArgb = argb });
            PenColors.Children.Add(swatch);
            _colorSwatches.Add((swatch, dot, argb));
        }

        ActualThemeVariantChanged += (_, _) => UpdatePenSwatches();
        Board.PenStyle = new StrokeStyle(_settings.PenColor, _settings.PenWidth);
        UpdatePenSwatches();
    }

    /// <summary>Muda a caneta (exposto para os testes de interface).</summary>
    internal void SetPenStyle(StrokeStyle style)
    {
        Board.PenStyle = style;
        UpdatePenSwatches();
        UpdateSettings(_settings with { PenColor = style.ColorArgb, PenWidth = style.Width });
    }

    /// <summary>O painel só aparece com as ferramentas que desenham: canetas e formas.</summary>
    private void UpdatePenPanel(BoardTool tool) =>
        PenPanel.IsVisible = tool is BoardTool.FreePen or BoardTool.FormulaPen or BoardTool.Shapes;

    private void UpdatePenSwatches()
    {
        StrokeStyle pen = Board.PenStyle;
        foreach ((Button button, Shape dot, uint argb) in _colorSwatches)
        {
            dot.Fill = SwatchBrush(argb);
            button.Classes.Set("selected", argb == pen.ColorArgb);
        }

        // As espessuras aparecem na cor escolhida.
        foreach ((Button button, Shape dot, double width) in _widthSwatches)
        {
            dot.Fill = SwatchBrush(pen.ColorArgb);
            button.Classes.Set("selected", Math.Abs(width - pen.Width) < 0.01);
        }
    }

    /// <summary>A tinta é mostrada na cor do tema atual; as outras cores, como são.</summary>
    private SolidColorBrush SwatchBrush(uint argb) =>
        argb == StrokeStyle.Default.ColorArgb
            ? new SolidColorBrush(ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Color.FromRgb(0xE8, 0xEB, 0xF2) : Color.FromRgb(0x1F, 0x24, 0x30))
            : new SolidColorBrush(Color.FromUInt32(argb));
}
