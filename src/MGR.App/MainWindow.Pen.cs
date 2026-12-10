using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

using MGR.App.Board;
using MGR.Core.Ink;

namespace MGR.App;

/// <summary>
/// Painel de caneta (acima da barra de ferramentas, visível com as canetas, o marca-texto e as formas):
/// espessuras como bolinhas de tamanho crescente e cores como bolinhas; a escolhida ganha um anel. Com o
/// marca-texto, o painel mostra as cores e espessuras dele.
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
    private readonly List<(Button Button, Shape Dot, uint Argb)> _highlighterColorSwatches = [];
    private readonly List<(Button Button, Shape Dot, double Width)> _highlighterWidthSwatches = [];
    private readonly List<(ToggleButton Button, EraserMode Mode)> _eraserModeButtons = [];
    private readonly List<(ToggleButton Button, MGR.Core.Items.SolidKind Kind)> _solidButtons = [];
    private readonly List<(Button Button, Shape Dot, double Size)> _eraserSizeSwatches = [];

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

        foreach ((string key, double width) in HighlighterDefaults.Widths)
        {
            double diameter = 4 + (width * 0.6);
            var dot = new Ellipse { Width = diameter, Height = diameter };
            var swatch = new Button { Content = dot, IsVisible = false };
            swatch.Classes.Add("swatch");
            ToolTip.SetTip(swatch, Text(key));
            swatch.Click += (_, _) => SetHighlighterStyle(Board.HighlighterStyle with { Width = width });
            PenWidths.Children.Add(swatch);
            _highlighterWidthSwatches.Add((swatch, dot, width));
        }

        foreach ((string key, uint argb) in HighlighterDefaults.Colors)
        {
            var dot = new Ellipse { Width = 16, Height = 16, Fill = new SolidColorBrush(Color.FromUInt32(argb | 0xFF000000)) };
            var swatch = new Button { Content = dot, IsVisible = false };
            swatch.Classes.Add("swatch");
            ToolTip.SetTip(swatch, Text(key));
            swatch.Click += (_, _) => SetHighlighterStyle(Board.HighlighterStyle with { ColorArgb = argb });
            PenColors.Children.Add(swatch);
            _highlighterColorSwatches.Add((swatch, dot, argb));
        }

        SetUpEraserOptions();
        SetUpSolidOptions();
        ActualThemeVariantChanged += (_, _) => UpdatePenSwatches();
        Board.PenStyle = new StrokeStyle(_settings.PenColor, _settings.PenWidth);
        Board.EraserMode = _settings.EraserMode;
        Board.SolidKind = _settings.SolidKind;
        Board.EraserSize = _settings.EraserSize;
        Board.HighlighterStyle = new StrokeStyle(_settings.HighlighterColor, _settings.HighlighterWidth);
        UpdatePenSwatches();
    }

    /// <summary>Borracha: dois modos em texto (traço inteiro, só o pedaço) e três tamanhos como bolinhas.</summary>
    private void SetUpEraserOptions()
    {
        foreach (EraserMode mode in new[] { EraserMode.Stroke, EraserMode.Partial })
        {
            var button = new ToggleButton { Content = new TextBlock { Text = Text($"Eraser.{mode}"), Classes = { "toolText" } } };
            button.Classes.Add("tool");
            ToolTip.SetTip(button, Text($"Eraser.{mode}.Hint"));
            button.Click += (_, _) => SetEraser(mode, Board.EraserSize);
            EraserOptions.Children.Add(button);
            _eraserModeButtons.Add((button, mode));
        }

        EraserOptions.Children.Add(new Border { Classes = { "separator" } });
        foreach ((string key, double size) in EraserDefaults.Sizes)
        {
            double diameter = 4 + (size * 0.7);
            var dot = new Ellipse { Width = diameter, Height = diameter, StrokeThickness = 1.5 };
            var swatch = new Button { Content = dot };
            swatch.Classes.Add("swatch");
            ToolTip.SetTip(swatch, Text(key));
            swatch.Click += (_, _) => SetEraser(Board.EraserMode, size);
            EraserOptions.Children.Add(swatch);
            _eraserSizeSwatches.Add((swatch, dot, size));
        }
    }

    /// <summary>Sólidos 3D: um botão com a miniatura de cada sólido.</summary>
    private void SetUpSolidOptions()
    {
        foreach (MGR.Core.Items.SolidKind kind in Enum.GetValues<MGR.Core.Items.SolidKind>())
        {
            var button = new ToggleButton { Content = new SolidIcon { Kind = kind, Width = 22, Height = 22 } };
            button.Classes.Add("tool");
            ToolTip.SetTip(button, Text($"Solid.{kind}"));
            button.Click += (_, _) => SetSolidKind(kind);
            SolidOptions.Children.Add(button);
            _solidButtons.Add((button, kind));
        }

        SolidOptions.Children.Add(new Border { Classes = { "separator" } });
    }

    /// <summary>Escolhe o sólido da ferramenta Sólidos 3D (exposto para os testes de interface).</summary>
    internal void SetSolidKind(MGR.Core.Items.SolidKind kind)
    {
        Board.SolidKind = kind;
        UpdatePenSwatches();
        UpdateSettings(_settings with { SolidKind = kind });
    }

    /// <summary>Muda o modo e o tamanho da borracha (exposto para os testes de interface).</summary>
    internal void SetEraser(EraserMode mode, double size)
    {
        Board.EraserMode = mode;
        Board.EraserSize = size;
        UpdatePenSwatches();
        UpdateSettings(_settings with { EraserMode = mode, EraserSize = size });
    }

    /// <summary>Muda o marca-texto (exposto para os testes de interface).</summary>
    internal void SetHighlighterStyle(StrokeStyle style)
    {
        Board.HighlighterStyle = style;
        UpdatePenSwatches();
        UpdateSettings(_settings with { HighlighterColor = style.ColorArgb, HighlighterWidth = style.Width });
    }

    /// <summary>Muda a caneta (exposto para os testes de interface).</summary>
    internal void SetPenStyle(StrokeStyle style)
    {
        Board.PenStyle = style;
        UpdatePenSwatches();
        UpdateSettings(_settings with { PenColor = style.ColorArgb, PenWidth = style.Width });
    }

    /// <summary>O painel só aparece com as ferramentas que desenham: canetas, marca-texto e formas.</summary>
    private void UpdatePenPanel(BoardTool tool)
    {
        PenPanel.IsVisible = tool is BoardTool.FreePen or BoardTool.FormulaPen or BoardTool.Shapes or BoardTool.Highlighter or BoardTool.Eraser or BoardTool.Solids;
        SolidOptions.IsVisible = tool == BoardTool.Solids;
        bool eraser = tool == BoardTool.Eraser;
        PenWidths.IsVisible = !eraser;
        PenSeparator.IsVisible = !eraser;
        PenColors.IsVisible = !eraser;
        EraserOptions.IsVisible = eraser;
        bool highlighter = tool == BoardTool.Highlighter;
        foreach ((Button button, _, _) in _colorSwatches.Concat(_highlighterColorSwatches.Select(s => (s.Button, s.Dot, s.Argb))))
        {
            button.IsVisible = _highlighterColorSwatches.Any(s => s.Button == button) == highlighter;
        }

        foreach ((Button button, _, _) in _widthSwatches.Concat(_highlighterWidthSwatches))
        {
            button.IsVisible = _highlighterWidthSwatches.Any(s => s.Button == button) == highlighter;
        }
    }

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

        foreach ((ToggleButton button, MGR.Core.Items.SolidKind kind) in _solidButtons)
        {
            button.IsChecked = kind == Board.SolidKind;
        }

        foreach ((ToggleButton button, EraserMode mode) in _eraserModeButtons)
        {
            button.IsChecked = mode == Board.EraserMode;
        }

        foreach ((Button button, Shape dot, double size) in _eraserSizeSwatches)
        {
            dot.Stroke = SwatchBrush(StrokeStyle.Default.ColorArgb);
            button.Classes.Set("selected", Math.Abs(size - Board.EraserSize) < 0.01);
        }

        StrokeStyle highlighter = Board.HighlighterStyle;
        foreach ((Button button, _, uint argb) in _highlighterColorSwatches)
        {
            button.Classes.Set("selected", argb == highlighter.ColorArgb);
        }

        foreach ((Button button, Shape dot, double width) in _highlighterWidthSwatches)
        {
            dot.Fill = new SolidColorBrush(Color.FromUInt32(highlighter.ColorArgb | 0xFF000000));
            button.Classes.Set("selected", Math.Abs(width - highlighter.Width) < 0.01);
        }
    }

    /// <summary>A tinta é mostrada na cor do tema atual; as outras cores, como são.</summary>
    private SolidColorBrush SwatchBrush(uint argb) =>
        argb == StrokeStyle.Default.ColorArgb
            ? new SolidColorBrush(ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? Color.FromRgb(0xE8, 0xEB, 0xF2) : Color.FromRgb(0x1F, 0x24, 0x30))
            : new SolidColorBrush(Color.FromUInt32(argb));
}
