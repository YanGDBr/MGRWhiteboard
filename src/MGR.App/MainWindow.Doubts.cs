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
            .Prepend(current)
            .Distinct(StringComparer.Ordinal)
            .Take(3);

        var options = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        options.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = CloseDoubtPanel();
            }
        }, RoutingStrategies.Tunnel);

        foreach (string reading in readings)
        {
            bool confirm = reading == current;
            Button button = AddOption(options, reading, () => ApplyDoubtReading(target, reading));
            if (confirm)
            {
                button.Classes.Add("accent");
                string label = Format("Doubt.Confirm", reading);
                AutomationProperties.SetName(button, label);
                ToolTip.SetTip(button, label);
            }
        }

        AddOption(options, Text("Doubt.Other"), () =>
        {
            CloseDoubtPanel();
            if (IsPending(target))
            {
                ShowSymbolMenu(new SymbolContextEventArgs(target.Symbol, null));
            }
        });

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

        if (reading == target.Symbol.Text)
        {
            _recognition.ConfirmDoubt(target.Symbol.Expression, target.Hypothesis);
        }
        else
        {
            ChooseReading([target.Symbol], reading);
        }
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
