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
    private readonly List<(ToggleButton Button, MGR.Core.Items.ShapePreset Preset)> _shapeButtons = [];
    private readonly List<(ToggleButton Button, MGR.Core.Items.FillStyle Fill)> _fillButtons = [];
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
            swatch.Click += (_, _) => ChoosePenWidth(width);
            PenWidths.Children.Add(swatch);
            _widthSwatches.Add((swatch, dot, width));
        }

        foreach ((string key, uint argb) in PenColorChoices)
        {
            var dot = new Ellipse { Width = 16, Height = 16 };
            var swatch = new Button { Content = dot };
            swatch.Classes.Add("swatch");
            ToolTip.SetTip(swatch, Text(key));
            swatch.Click += (_, _) => ChoosePenColor(argb);
            PenColors.Children.Add(swatch);
            _colorSwatches.Add((swatch, dot, argb));
        }

        SetUpMoreColors();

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

        // O número da espessura vem depois dos atalhos da caneta e do marca-texto.
        SetUpPenWidthControl();
        SetUpEraserOptions();
        SetUpSolidOptions();
        SetUpShapeOptions();
        SetUpFillOptions();
        Board.SelectionChanged += (_, _) => UpdatePenPanel(Board.Tool);
        ActualThemeVariantChanged += (_, _) => UpdatePenSwatches();
        Board.PenStyle = new StrokeStyle(_settings.PenColor, _settings.PenWidth);
        Board.EraserMode = _settings.EraserMode;
        Board.SolidKind = _settings.SolidKind;
        Board.ShapePreset = _settings.ShapePreset;
        Board.ShapeFill = _settings.ShapeFill;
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
    }

    /// <summary>Formas: o desenho livre (reconhecido) e as formas prontas, cada uma com a sua miniatura.</summary>
    private void SetUpShapeOptions()
    {
        foreach (MGR.Core.Items.ShapePreset preset in Enum.GetValues<MGR.Core.Items.ShapePreset>().Where(p => !IsPhysicsPreset(p)))
        {
            Control icon = preset == MGR.Core.Items.ShapePreset.Freehand
                ? new Avalonia.Controls.Shapes.Path { Data = (Geometry)this.FindResource("Icon.Shapes")!, Classes = { "icon" } }
                : new ShapePresetIcon { Preset = preset, Width = 22, Height = 22 };
            var button = new ToggleButton { Content = icon };
            button.Classes.Add("tool");
            ToolTip.SetTip(button, Text($"ShapePreset.{preset}"));
            button.Click += (_, _) => SetShapePreset(preset);
            ShapeOptions.Children.Add(button);
            _shapeButtons.Add((button, preset));
        }
    }

    /// <summary>Preenchimento: só o contorno, claro (translúcido) ou cheio.</summary>
    private void SetUpFillOptions()
    {
        foreach (MGR.Core.Items.FillStyle fill in Enum.GetValues<MGR.Core.Items.FillStyle>())
        {
            var button = new ToggleButton { Content = new FillIcon { Fill = fill, Width = 20, Height = 20 } };
            button.Classes.Add("tool");
            ToolTip.SetTip(button, Text($"Fill.{fill}"));
            button.Click += (_, _) => SetShapeFill(fill);
            FillOptions.Children.Add(button);
            _fillButtons.Add((button, fill));
        }

        FillOptions.Children.Add(new Border { Classes = { "separator" } });
    }

    /// <summary>Com o laço e algo selecionado, o painel muda a seleção em vez da caneta.</summary>
    private bool RestylingSelection => Board.Tool.IsSelecting() && Board.HasAnySelection;

    private void ChoosePenColor(uint argb)
    {
        if (RestylingSelection)
        {
            RestyleSelection(argb, null, null);
            return;
        }

        SetPenStyle(Board.PenStyle with { ColorArgb = argb });
    }

    private void ChoosePenWidth(double width)
    {
        if (RestylingSelection)
        {
            RestyleSelection(null, width, null);
            return;
        }

        SetPenStyle(Board.PenStyle with { Width = width });
    }

    /// <summary>Troca cor, espessura ou preenchimento do que está selecionado, num passo de desfazer.</summary>
    internal void RestyleSelection(uint? color, double? width, MGR.Core.Items.FillStyle? fill)
    {
        _history.Execute(MGR.Core.Commands.DocumentCommands.Restyle(_history.Document, Board.Selection, Board.SelectedItems, color, width, fill));
        Board.InvalidateVisual();
        GuidePen(color, width);
    }

    /// <summary>Escolhe a forma da ferramenta Formas (exposto para os testes de interface).</summary>
    internal void SetShapePreset(MGR.Core.Items.ShapePreset preset)
    {
        Board.ShapePreset = preset;
        UpdatePenSwatches();
        UpdateSettings(_settings with { ShapePreset = preset });
    }

    /// <summary>Escolhe o preenchimento das próximas formas, ou muda o da seleção (exposto para os testes de interface).</summary>
    internal void SetShapeFill(MGR.Core.Items.FillStyle fill)
    {
        if (RestylingSelection)
        {
            RestyleSelection(null, null, fill);
            return;
        }

        Board.ShapeFill = fill;
        UpdatePenSwatches();
        UpdateSettings(_settings with { ShapeFill = fill });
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
        StrokeStyle previous = Board.PenStyle;
        Board.PenStyle = style;
        UpdatePenSwatches();
        UpdateSettings(_settings with { PenColor = style.ColorArgb, PenWidth = style.Width });
        GuidePen(previous.ColorArgb != style.ColorArgb ? style.ColorArgb : null, previous.Width != style.Width ? style.Width : null);
    }

    /// <summary>
    /// O painel aparece com as ferramentas que desenham (canetas, marca-texto, formas, sólidos e borracha) e
    /// com o laço quando há algo selecionado, para mudar cor, espessura e preenchimento da seleção.
    /// </summary>
    private void UpdatePenPanel(BoardTool tool)
    {
        bool selection = tool.IsSelecting() && Board.HasAnySelection;
        // Linha de estilo (cor, espessura, preenchimento) só com o que desenha; as variantes do grupo, sempre.
        bool styles = selection || tool is BoardTool.FreePen or BoardTool.FormulaPen or BoardTool.ShapePen or BoardTool.Shapes or BoardTool.Highlighter or BoardTool.Eraser or BoardTool.Solids or BoardTool.Circuit or BoardTool.Chemistry or BoardTool.Physics;
        PhysicsOptions.IsVisible = tool == BoardTool.Physics;
        DiagramSizeOptions.IsVisible = tool is BoardTool.Physics or BoardTool.Chemistry or BoardTool.Circuit || (selection && SelectedDiagrams().Any());
        StyleRow.IsVisible = styles;
        PenPanel.IsVisible = styles || GroupOf(tool) is not null;
        CircuitOptions.IsVisible = tool == BoardTool.Circuit;
        ChemistryOptions.IsVisible = tool == BoardTool.Chemistry;
        SolidOptions.IsVisible = tool == BoardTool.Solids;
        ShapeOptions.IsVisible = tool == BoardTool.Shapes;
        FillOptions.IsVisible = selection || tool is BoardTool.Shapes or BoardTool.ShapePen or BoardTool.Solids;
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

        if (_moreColorsButton is not null)
        {
            _moreColorsButton.IsVisible = !highlighter;
        }

        foreach ((Button button, _, _) in _widthSwatches.Concat(_highlighterWidthSwatches))
        {
            button.IsVisible = _highlighterWidthSwatches.Any(s => s.Button == button) == highlighter;
        }

        UpdateWidthControl();
    }

    private void UpdatePenSwatches()
    {
        StrokeStyle pen = Board.PenStyle;
        foreach ((Button button, Shape dot, uint argb) in _colorSwatches)
        {
            dot.Fill = SwatchBrush(argb);
            button.Classes.Set("selected", argb == pen.ColorArgb);
        }

        UpdateMoreColorsSwatch(pen.ColorArgb);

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

        foreach ((ToggleButton button, MGR.Core.Items.ShapePreset preset) in _shapeButtons)
        {
            button.IsChecked = preset == Board.ShapePreset;
        }

        foreach ((ToggleButton button, MGR.Core.Items.FillStyle fill) in _fillButtons)
        {
            button.IsChecked = fill == Board.ShapeFill;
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

        UpdateWidthControl();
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
