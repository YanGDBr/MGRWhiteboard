using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Recognition.Shapes;

namespace MGR.App;

public partial class MainWindow
{
    private BoardCanvas.DoubtTarget? _openDoubt;

    private bool ShouldConvertWithDoubt => _settings.MarkDoubtfulSymbols && _settings.Conversion == ConversionMode.Direct;

    private bool IsPending(BoardCanvas.DoubtTarget target) =>
        _recognition.DoubtsFor(target.Symbol.Expression)?.Pending.Contains(target.Hypothesis) == true;

    private void ShowDoubtPanel(BoardCanvas.DoubtTarget target)
    {
        CloseDoubtPanel();
        _openDoubt = target;
        string current = target.Symbol.Text;
        IEnumerable<string> readings = target.Hypothesis.Candidates
            .Where(c => !c.IsJunk)
            .OrderByDescending(c => c.Probability)
            .SelectMany(c => c.HasProbability ? [c.ShapeClass] : ShapeMeanings.For(c.ShapeClass))
            .Where(r => r != current)
            .Distinct(StringComparer.Ordinal)
            .Take(2);

        var options = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        options.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = CloseDoubtPanel();
            }
            else if (e.Key == Key.Enter)
            {
                // Enter diz que a leitura atual está certa.
                ApplyDoubtReading(target, current);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        // Primeiro, um "está certo" claro: a leitura atual com um ✓.
        Button confirm = AddOption(options, Format("Doubt.Correct", current), () => ApplyDoubtReading(target, current));
        confirm.Classes.Add("accent");
        string label = Format("Doubt.Confirm", current);
        AutomationProperties.SetName(confirm, label);
        ToolTip.SetTip(confirm, label);

        foreach (string reading in readings)
        {
            Button button = AddOption(options, reading, () => ApplyDoubtReading(target, reading));
            ToolTip.SetTip(button, Format("Menu.ReadAs", reading));
        }

        AddOption(options, Text("Doubt.Other"), () =>
        {
            CloseDoubtPanel();
            if (IsPending(target))
            {
                ShowSymbolMenu(new SymbolContextEventArgs(target.Symbol, null));
            }
        });

        if (_recognition.DoubtsFor(target.Symbol.Expression) is { Pending.Count: > 1 })
        {
            Button all = AddOption(options, Text("Doubt.AllCorrect"), () => ConfirmAllDoubts(target.Symbol.Expression));
            all.FontSize = 14;
        }

        var panel = new Border { Child = options };
        panel.Classes.Add("floating");
        DoubtPopup.Child = panel;
        DoubtPopup.PlacementTarget = Board;
        DoubtPopup.PlacementRect = target.Anchor;
        DoubtPopup.IsOpen = true;
    }

    private static Button AddOption(Panel options, string text, Action onClick)
    {
        var button = new Button
        {
            Content = text,
            MinHeight = 40,
            MinWidth = 44,
            FontSize = 17,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        button.Click += (_, _) => onClick();
        options.Children.Add(button);
        return button;
    }

    private void ApplyDoubtReading(BoardCanvas.DoubtTarget target, string reading)
    {
        CloseDoubtPanel();
        if (!IsPending(target))
        {
            return;
        }

        AdvanceLesson(4);
        if (reading == target.Symbol.Text)
        {
            _recognition.ConfirmDoubt(target.Symbol.Expression, target.Hypothesis);
        }
        else
        {
            ChooseReading([target.Symbol], reading);
        }
    }

    /// <summary>"Está tudo certo nesta fórmula": tira todas as marcas da expressão.</summary>
    internal void ConfirmAllDoubts(MGR.Core.Expressions.ConvertedExpression expression)
    {
        CloseDoubtPanel();
        _recognition.ConfirmAllDoubts(expression);
        AdvanceLesson(4);
    }

    /// <summary>Itens do clique direito para um símbolo com dúvida: "está certo" e "tudo certo nesta fórmula".</summary>
    private List<MenuItem> DoubtMenuItems(BoardCanvas.SymbolTarget symbol)
    {
        var items = new List<MenuItem>();
        if (_recognition.PendingDoubtOf(symbol.Expression, [.. symbol.Strokes]) is { } doubt)
        {
            items.Add(Item(Format("Doubt.Correct", symbol.Text), () => ApplyDoubtReading(
                new BoardCanvas.DoubtTarget(symbol, doubt, default), symbol.Text)));
        }

        // "Tudo certo" quando sobra alguma dúvida além da deste símbolo.
        int pending = _recognition.DoubtsFor(symbol.Expression)?.Pending.Count ?? 0;
        if (pending > items.Count)
        {
            items.Add(Item(Text("Doubt.AllCorrect"), () => ConfirmAllDoubts(symbol.Expression)));
        }

        return items;
    }

    /// <summary>Na primeira vez que aparece uma dúvida, explica o sublinhado e como confirmar.</summary>
    private void ExplainDoubtsOnce()
    {
        if (_settings.DoubtHintShown || _recognition.PendingDoubtCount == 0)
        {
            return;
        }

        UpdateSettings(_settings with { DoubtHintShown = true });
        StatusText.Text = Text("Doubt.Hint");
    }

    private bool CloseDoubtPanel()
    {
        _openDoubt = null;
        if (!DoubtPopup.IsOpen)
        {
            return false;
        }

        DoubtPopup.IsOpen = false;
        return true;
    }

    private void CloseStaleDoubtPanel()
    {
        if (_openDoubt is { } target && !IsPending(target))
        {
            CloseDoubtPanel();
        }
    }
}
