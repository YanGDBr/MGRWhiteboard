using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

using MGR.Core.Ink;

namespace MGR.App;

/// <summary>Escolha de cor e espessura da caneta (vale para as canetas e para as formas).</summary>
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

    private readonly List<Shape> _themedSwatches = [];

    private void SetUpPen()
    {
        foreach ((string key, uint argb) in PenColorChoices)
        {
            var dot = new Ellipse { Width = 18, Height = 18, Tag = argb };
            var swatch = new Button
            {
                Padding = new Avalonia.Thickness(4),
                Margin = new Avalonia.Thickness(0, 0, 4, 4),
                Content = dot,
            };
            ToolTip.SetTip(swatch, Text(key));
            swatch.Click += (_, _) => SetPenStyle(Board.PenStyle with { ColorArgb = argb });
            PenColors.Children.Add(swatch);
            _themedSwatches.Add(dot);
        }

        foreach ((string key, double width) in PenWidthChoices)
        {
            var line = new Rectangle
            {
                Width = 32,
                Height = width,
                RadiusX = width / 2,
                RadiusY = width / 2,
                Tag = StrokeStyle.Default.ColorArgb,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var choice = new Button
            {
                Padding = new Avalonia.Thickness(8, 6),
                Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        line,
                        new TextBlock { Text = Text(key), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center },
                    },
                },
            };
            choice.Click += (_, _) => SetPenStyle(Board.PenStyle with { Width = width });
            PenWidths.Children.Add(choice);
            _themedSwatches.Add(line);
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

    private void UpdatePenSwatches()
    {
        foreach (Shape swatch in _themedSwatches)
        {
            swatch.Fill = SwatchBrush((uint)swatch.Tag!);
        }

        // A bolinha da barra mostra a cor e cresce com a espessura escolhida.
        PenSwatch.Fill = SwatchBrush(Board.PenStyle.ColorArgb);
        double size = 8 + (Board.PenStyle.Width * 2);
        PenSwatch.Width = size;
        PenSwatch.Height = size;
    }

    /// <summary>A tinta é mostrada na cor do tema atual; as outras cores, como são.</summary>
    private SolidColorBrush SwatchBrush(uint argb) =>
        argb == StrokeStyle.Default.ColorArgb
            ? new SolidColorBrush(ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Color.FromRgb(0xE8, 0xEB, 0xF2) : Color.FromRgb(0x1F, 0x24, 0x30))
            : new SolidColorBrush(Color.FromUInt32(argb));
}
