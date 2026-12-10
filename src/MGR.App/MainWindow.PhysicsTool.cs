using Avalonia.Controls;
using Avalonia.Controls.Primitives;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>
/// Ferramenta Física (vetor, ângulo e plano inclinado, que saíram das Formas) e o seletor de tamanho dos
/// desenhos de física, química e circuitos: vale para os novos e, com o laço, muda os selecionados.
/// </summary>
public partial class MainWindow
{
    private readonly List<(ToggleButton Button, PhysicsChoice Choice)> _physicsButtons = [];
    private readonly List<(ToggleButton Button, DiagramSize Size)> _sizeButtons = [];

    /// <summary>Formas que agora ficam na ferramenta Física.</summary>
    internal static bool IsPhysicsPreset(ShapePreset preset) =>
        preset is ShapePreset.Vector or ShapePreset.Angle or ShapePreset.InclinedPlane;

    private void SetUpPhysicsTool()
    {
        foreach (PhysicsChoice choice in Enum.GetValues<PhysicsChoice>())
        {
            ShapePreset preset = choice switch
            {
                PhysicsChoice.Angle => ShapePreset.Angle,
                PhysicsChoice.InclinedPlane => ShapePreset.InclinedPlane,
                _ => ShapePreset.Vector,
            };
            var button = new ToggleButton { Content = new ShapePresetIcon { Preset = preset, Width = 22, Height = 22 } };
            button.Classes.Add("tool");
            ToolTip.SetTip(button, Text($"Physics.{choice}"));
            button.Click += (_, _) => SetPhysicsChoice(choice);
            PhysicsOptions.Children.Add(button);
            _physicsButtons.Add((button, choice));
        }

        DiagramSizeOptions.Children.Add(new TextBlock { Text = Text("DiagramSize.Label"), Classes = { "toolText" }, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, Margin = new Avalonia.Thickness(4, 0, 6, 0) });
        foreach (DiagramSize size in Enum.GetValues<DiagramSize>())
        {
            var button = new ToggleButton { Content = new TextBlock { Text = Text($"DiagramSize.{size}"), Classes = { "toolText" } } };
            button.Classes.Add("tool");
            ToolTip.SetTip(button, Text("DiagramSize.Hint"));
            button.Click += (_, _) => ChooseDiagramSize(size);
            DiagramSizeOptions.Children.Add(button);
            _sizeButtons.Add((button, size));
        }

        DiagramSizeOptions.Children.Add(new Border { Classes = { "separator" } });

        UpdatePhysicsButtons();
    }

    internal void SetPhysicsChoice(PhysicsChoice choice)
    {
        Board.PhysicsChoice = choice;
        if (Board.Tool != BoardTool.Physics)
        {
            SelectTool(BoardTool.Physics);
        }

        UpdatePhysicsButtons();
    }

    /// <summary>Com algo selecionado, muda o tamanho dos desenhos selecionados; senão, o dos próximos.</summary>
    internal void ChooseDiagramSize(DiagramSize size)
    {
        List<BoardItem> selected = [.. SelectedDiagrams()];
        if (RestylingSelection && selected.Count > 0)
        {
            ResizeDiagrams(selected, BoardCanvas.FactorOf(size));
        }
        else
        {
            Board.DiagramSize = size;
            UpdateSettings(_settings with { DiagramSize = size });
        }

        UpdatePhysicsButtons();
    }

    /// <summary>Vetores, ângulos, moléculas e circuitos da seleção.</summary>
    private IEnumerable<BoardItem> SelectedDiagrams() =>
        Board.SelectedItems.Select(_history.Document.FindItem).OfType<BoardItem>()
            .Where(i => i is VectorItem or AngleItem or MoleculeItem or CircuitItem);

    /// <summary>Cada desenho cresce ou encolhe em volta do próprio centro até o tamanho pedido.</summary>
    private void ResizeDiagrams(IEnumerable<BoardItem> items, double factor)
    {
        List<BoardItem> resized = [];
        foreach (BoardItem item in items)
        {
            double current = item switch
            {
                VectorItem vector => vector.Size,
                AngleItem angle => angle.Size,
                MoleculeItem molecule => molecule.BondLength / MoleculeItem.DefaultBondLength,
                CircuitItem circuit => circuit.Size / CircuitItem.DefaultSize,
                _ => 1,
            };
            double ratio = factor / current;
            if (Math.Abs(ratio - 1) > 1e-6)
            {
                Bounds b = item.Bounds;
                resized.Add(item.Transform(Transform2D.ScaleAbout(b.CenterX, b.CenterY, ratio, ratio)));
            }
        }

        if (resized.Count > 0)
        {
            _history.Execute(DocumentCommands.ReplaceEach(_history.Document, resized, "Mudar o tamanho"));
        }
    }

    private void UpdatePhysicsButtons()
    {
        foreach ((ToggleButton button, PhysicsChoice choice) in _physicsButtons)
        {
            button.IsChecked = choice == Board.PhysicsChoice;
        }

        foreach ((ToggleButton button, DiagramSize size) in _sizeButtons)
        {
            button.IsChecked = size == Board.DiagramSize;
        }
    }
}
