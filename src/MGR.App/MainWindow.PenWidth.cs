using System.Globalization;

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;

using MGR.App.Board;

namespace MGR.App;

/// <summary>
/// Espessura por número: depois dos atalhos fina, média e grossa, um botão com o valor atual abre um controle
/// deslizante e uma caixa numérica. As teclas [ e ] diminuem e aumentam um passo.
/// </summary>
public partial class MainWindow
{
    /// <summary>Faixa e passo da caneta (e do que estiver selecionado).</summary>
    internal const double PenWidthMin = 0.5, PenWidthMax = 20, PenWidthStep = 0.5;

    /// <summary>Faixa e passo do marca-texto, que é bem mais largo.</summary>
    internal const double HighlighterWidthMin = 4, HighlighterWidthMax = 60, HighlighterWidthStep = 2;

    private Button? _widthButton;
    private TextBlock? _widthText;
    private Slider? _widthSlider;
    private NumericUpDown? _widthBox;
    private bool _syncingWidth;

    /// <summary>Botão com o número da espessura (exposto para os testes de interface).</summary>
    internal Button WidthButton => _widthButton!;

    internal Slider WidthSlider => _widthSlider!;

    internal NumericUpDown WidthBox => _widthBox!;

    private bool EditingHighlighter => Board.Tool == BoardTool.Highlighter;

    private void SetUpPenWidthControl()
    {
        _widthText = new TextBlock { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, MinWidth = 22, TextAlignment = Avalonia.Media.TextAlignment.Center };
        _widthSlider = new Slider { Width = 180, SmallChange = PenWidthStep, LargeChange = 1, IsSnapToTickEnabled = true, TickFrequency = PenWidthStep };
        _widthBox = new NumericUpDown { Width = 116, Increment = (decimal)PenWidthStep, FormatString = "0.#", AllowSpin = true };
        _widthSlider.ValueChanged += (_, e) => ApplyWidth(e.NewValue);
        _widthBox.ValueChanged += (_, e) =>
        {
            if (e.NewValue is decimal value)
            {
                ApplyWidth((double)value);
            }
        };

        _widthButton = new Button
        {
            Content = _widthText,
            Padding = new Avalonia.Thickness(6, 0),
            Flyout = new Flyout
            {
                Placement = PlacementMode.Top,
                Content = new StackPanel
                {
                    Spacing = 8,
                    Margin = new Avalonia.Thickness(4),
                    Children =
                    {
                        new TextBlock { Text = Text("Pen.Width.Custom"), FontWeight = Avalonia.Media.FontWeight.SemiBold },
                        new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _widthSlider, _widthBox } },
                        new TextBlock { Text = Text("Pen.Width.Keys"), FontSize = 12, Opacity = 0.7 },
                    },
                },
            },
        };
        _widthButton.Classes.Add("tool");
        ToolTip.SetTip(_widthButton, Text("Pen.Width.Custom"));
        PenWidths.Children.Add(_widthButton);
        UpdateWidthControl();
    }

    /// <summary>A espessura que o painel mostra agora: a do marca-texto ou a da caneta.</summary>
    private double CurrentWidth => EditingHighlighter ? Board.HighlighterStyle.Width : Board.PenStyle.Width;

    /// <summary>Mostra o número atual e ajusta a faixa do controle à ferramenta.</summary>
    private void UpdateWidthControl()
    {
        if (_widthText is null || _widthSlider is null || _widthBox is null)
        {
            return;
        }

        _syncingWidth = true;
        try
        {
            bool highlighter = EditingHighlighter;
            double width = CurrentWidth;
            _widthSlider.Minimum = highlighter ? HighlighterWidthMin : PenWidthMin;
            _widthSlider.Maximum = highlighter ? HighlighterWidthMax : PenWidthMax;
            _widthSlider.TickFrequency = _widthSlider.SmallChange = highlighter ? HighlighterWidthStep : PenWidthStep;
            _widthSlider.Value = width;
            _widthBox.Minimum = (decimal)_widthSlider.Minimum;
            _widthBox.Maximum = (decimal)_widthSlider.Maximum;
            _widthBox.Increment = (decimal)_widthSlider.SmallChange;
            _widthBox.Value = (decimal)width;
            _widthText.Text = WidthLabel(width);
        }
        finally
        {
            _syncingWidth = false;
        }
    }

    private static string WidthLabel(double width) => width.ToString("0.#", CultureInfo.CurrentCulture);

    /// <summary>Aplica a espessura escolhida pelo número (exposto para os testes de interface).</summary>
    internal void ApplyWidth(double width)
    {
        if (_syncingWidth || !double.IsFinite(width))
        {
            return;
        }

        if (EditingHighlighter)
        {
            width = Math.Clamp(width, HighlighterWidthMin, HighlighterWidthMax);
            SetHighlighterStyle(Board.HighlighterStyle with { Width = width });
        }
        else
        {
            width = Math.Clamp(Math.Round(width / PenWidthStep) * PenWidthStep, PenWidthMin, PenWidthMax);
            ChoosePenWidth(width);
        }

        UpdateWidthControl();
    }

    /// <summary>[ e ]: um passo a menos ou a mais, com o valor num aviso rápido.</summary>
    private bool HandleWidthKey(KeyEventArgs e)
    {
        int direction = e.KeySymbol switch { "[" => -1, "]" => 1, _ => 0 };
        if (direction == 0 || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift) || !StyleRow.IsVisible || !PenWidths.IsVisible)
        {
            return false;
        }

        double step = EditingHighlighter ? HighlighterWidthStep : PenWidthStep;
        ApplyWidth(CurrentWidth + (direction * step));
        StatusText.Text = Format("Pen.Width.Now", WidthLabel(CurrentWidth));
        return true;
    }
}
