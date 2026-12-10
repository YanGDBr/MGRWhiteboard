using System.Collections.Immutable;
using System.Globalization;

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace MGR.App;

/// <summary>
/// Cor personalizada: o botão "Mais cores", no fim das cores da caneta, abre um painel com 40 cores em
/// tons, as últimas cores usadas e uma caixa para digitar o código da cor (#1E90FF). Como as outras
/// bolinhas, muda a seleção quando há algo selecionado com o laço.
/// </summary>
public partial class MainWindow
{
    /// <summary>Quantas cores recentes ficam guardadas.</summary>
    internal const int RecentColorCount = 8;

    /// <summary>Tons claros, médios e escuros de dez matizes e uma linha de cinzas e terras.</summary>
    internal static readonly uint[] MoreColors =
    [
        0xFFFCA5A5, 0xFFFDBA74, 0xFFFDE047, 0xFF86EFAC, 0xFF5EEAD4, 0xFF67E8F9, 0xFF93C5FD, 0xFFA5B4FC, 0xFFD8B4FE, 0xFFF9A8D4,
        0xFFEF4444, 0xFFF97316, 0xFFEAB308, 0xFF22C55E, 0xFF14B8A6, 0xFF06B6D4, 0xFF3B82F6, 0xFF6366F1, 0xFFA855F7, 0xFFEC4899,
        0xFF991B1B, 0xFF9A3412, 0xFF854D0E, 0xFF166534, 0xFF115E59, 0xFF155E75, 0xFF1E40AF, 0xFF3730A3, 0xFF6B21A8, 0xFF9D174D,
        0xFF000000, 0xFF1F2937, 0xFF4B5563, 0xFF9CA3AF, 0xFFD1D5DB, 0xFFFFFFFF, 0xFF78350F, 0xFFA16207, 0xFF65A30D, 0xFF0E7490,
    ];

    private Button? _moreColorsButton;
    private Ellipse? _moreColorsDot;
    private Flyout? _moreColorsFlyout;
    private WrapPanel? _recentColorsPanel;
    private TextBox? _hexBox;
    private TextBlock? _hexError;

    /// <summary>Botão das cores personalizadas (para os testes).</summary>
    internal Button MoreColorsButton => _moreColorsButton ?? throw new InvalidOperationException("Painel de cores não montado.");

    private void SetUpMoreColors()
    {
        _moreColorsDot = new Ellipse { Width = 16, Height = 16, StrokeThickness = 1.5 };
        _moreColorsButton = new Button { Content = _moreColorsDot };
        _moreColorsButton.Classes.Add("swatch");
        ToolTip.SetTip(_moreColorsButton, Text("Pen.Color.More"));

        var grid = new UniformGrid { Columns = 10 };
        foreach (uint argb in MoreColors)
        {
            grid.Children.Add(ColorChip(argb));
        }

        _recentColorsPanel = new WrapPanel();
        _hexBox = new TextBox { PlaceholderText = "#1E90FF", Width = 120, MaxLength = 9 };
        _hexBox.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter)
            {
                ApplyHexColor(_hexBox.Text);
                e.Handled = true;
            }
        };
        var use = new Button { Content = Text("Pen.Color.Use") };
        use.Click += (_, _) => ApplyHexColor(_hexBox.Text);
        _hexError = new TextBlock { Text = Text("Pen.Color.Invalid"), Classes = { "hint" }, IsVisible = false };

        _moreColorsFlyout = new Flyout
        {
            Placement = PlacementMode.Top,
            Content = new StackPanel
            {
                Spacing = 8,
                Width = 300,
                Children =
                {
                    new TextBlock { Text = Text("Pen.Color.More"), FontWeight = FontWeight.SemiBold },
                    grid,
                    new TextBlock { Text = Text("Pen.Color.Recent"), Classes = { "hint" } },
                    _recentColorsPanel,
                    new TextBlock { Text = Text("Pen.Color.Hex"), Classes = { "hint" } },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _hexBox, use } },
                    _hexError,
                },
            },
        };
        _moreColorsButton.Flyout = _moreColorsFlyout;
        PenColors.Children.Add(_moreColorsButton);
        UpdateRecentColors();
    }

    private Button ColorChip(uint argb)
    {
        var chip = new Button
        {
            Width = 26,
            Height = 26,
            Padding = new Avalonia.Thickness(0),
            Margin = new Avalonia.Thickness(1),
            CornerRadius = new Avalonia.CornerRadius(13),
            Background = new SolidColorBrush(Color.FromUInt32(argb)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0x80, 0x80, 0x80)),
            BorderThickness = new Avalonia.Thickness(1),
        };
        ToolTip.SetTip(chip, HexOf(argb));
        chip.Click += (_, _) => ChooseCustomColor(argb);
        return chip;
    }

    /// <summary>Usa a cor escolhida no painel e a guarda entre as recentes.</summary>
    internal void ChooseCustomColor(uint argb)
    {
        argb |= 0xFF000000;
        _moreColorsFlyout?.Hide();
        ChoosePenColor(argb);
        if (PenColorChoices.All(c => c.Argb != argb))
        {
            ImmutableArray<uint> recent = [argb, .. _settings.RecentColors.Where(c => c != argb).Take(RecentColorCount - 1)];
            UpdateSettings(_settings with { RecentColors = recent });
        }

        UpdateRecentColors();
        UpdatePenSwatches();
    }

    /// <summary>Lê o código digitado (#RRGGBB, RRGGBB ou #RGB); mostra o erro se não for uma cor.</summary>
    internal bool ApplyHexColor(string? text)
    {
        string code = (text ?? "").Trim();
        if (!code.StartsWith('#'))
        {
            code = "#" + code;
        }

        Color parsed = default;
        bool valid = code.Length is 4 or 7 && Color.TryParse(code, out parsed);
        if (_hexError is not null)
        {
            _hexError.IsVisible = !valid;
        }

        if (!valid)
        {
            return false;
        }

        ChooseCustomColor(parsed.ToUInt32());
        return true;
    }

    private void UpdateRecentColors()
    {
        if (_recentColorsPanel is null)
        {
            return;
        }

        _recentColorsPanel.Children.Clear();
        foreach (uint argb in _settings.RecentColors)
        {
            _recentColorsPanel.Children.Add(ColorChip(argb));
        }
    }

    /// <summary>O botão mostra a cor da caneta quando ela não é uma das bolinhas fixas (e fica marcado).</summary>
    private void UpdateMoreColorsSwatch(uint penColor)
    {
        if (_moreColorsButton is null || _moreColorsDot is null)
        {
            return;
        }

        bool custom = PenColorChoices.All(c => c.Argb != penColor);
        _moreColorsDot.Fill = custom
            ? new SolidColorBrush(Color.FromUInt32(penColor))
            : new ConicGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(Color.FromRgb(0xEF, 0x44, 0x44), 0), new GradientStop(Color.FromRgb(0xEA, 0xB3, 0x08), 0.25),
                    new GradientStop(Color.FromRgb(0x22, 0xC5, 0x5E), 0.5), new GradientStop(Color.FromRgb(0x3B, 0x82, 0xF6), 0.75),
                    new GradientStop(Color.FromRgb(0xEF, 0x44, 0x44), 1),
                },
            };
        _moreColorsButton.Classes.Set("selected", custom);
    }

    private static string HexOf(uint argb) => "#" + (argb & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);
}
