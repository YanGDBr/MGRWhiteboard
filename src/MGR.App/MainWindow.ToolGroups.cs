using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

using MGR.App.Board;

namespace MGR.App;

/// <summary>
/// Barra de ferramentas enxuta: ferramentas do mesmo tipo ficam num botão só (Mão, Canetas, Desenhar e
/// Inserir). O botão mostra a última ferramenta usada do grupo e a escolhe com um clique; as outras do
/// grupo aparecem, com nome, na primeira linha do painel acima da barra. As teclas continuam escolhendo
/// qualquer ferramenta direto.
/// </summary>
public partial class MainWindow
{
    /// <summary>Grupos da barra, na ordem, com a ferramenta que cada um mostra no começo.</summary>
    internal static readonly (string Key, BoardTool[] Tools)[] ToolGroups =
    [
        ("Nav", [BoardTool.Select, BoardTool.Hand, BoardTool.Laser]),
        ("Pens", [BoardTool.FormulaPen, BoardTool.FreePen, BoardTool.ShapePen, BoardTool.Highlighter]),
        ("Draw", [BoardTool.Shapes, BoardTool.Solids, BoardTool.Physics, BoardTool.Chemistry, BoardTool.Circuit]),
        ("Insert", [BoardTool.TypedFormula, BoardTool.Text]),
    ];

    private readonly Dictionary<string, BoardTool> _groupTool = ToolGroups.ToDictionary(g => g.Key, g => g.Tools[0]);

    private void SetUpToolGroups()
    {
        foreach ((string key, _) in ToolGroups)
        {
            GroupButton(key).Click += (_, _) => SelectTool(_groupTool[key]);
        }

        UpdateToolGroups(Board.Tool);
    }

    /// <summary>Grupo da ferramenta, se ela estiver em um.</summary>
    internal static string? GroupOf(BoardTool tool) => ToolGroups.FirstOrDefault(g => g.Tools.Contains(tool)).Key;

    internal ToggleButton GroupButton(string key) => key switch
    {
        "Nav" => NavGroupButton,
        "Pens" => PenGroupButton,
        "Draw" => DrawGroupButton,
        _ => InsertGroupButton,
    };

    private Avalonia.Controls.Shapes.Path GroupIcon(string key) => key switch
    {
        "Nav" => NavGroupIcon,
        "Pens" => PenGroupIcon,
        "Draw" => DrawGroupIcon,
        _ => InsertGroupIcon,
    };

    private StackPanel GroupVariants(string key) => key switch
    {
        "Nav" => NavVariants,
        "Pens" => PenVariants,
        "Draw" => DrawVariants,
        _ => InsertVariants,
    };

    private static string IconOf(BoardTool tool) => tool switch
    {
        BoardTool.Select => "Icon.Select",
        BoardTool.Hand => "Icon.Hand",
        BoardTool.Laser => "Icon.Laser",
        BoardTool.FormulaPen => "Icon.PenFormula",
        BoardTool.FreePen => "Icon.PenFree",
        BoardTool.ShapePen => "Icon.Shapes",
        BoardTool.Highlighter => "Icon.Highlighter",
        BoardTool.Shapes => "Icon.Shapes",
        BoardTool.Solids => "Icon.Solids",
        BoardTool.Chemistry => "Icon.Chemistry",
        BoardTool.Physics => "Icon.Physics",
        BoardTool.Circuit => "Icon.Circuit",
        BoardTool.TypedFormula => "Icon.TypedFormula",
        _ => "Icon.Text",
    };

    /// <summary>O grupo da ferramenta ativa lembra dela, fica marcado e mostra as variantes no painel.</summary>
    private void UpdateToolGroups(BoardTool tool)
    {
        if (GroupOf(tool) is { } active)
        {
            _groupTool[active] = tool;
        }

        foreach ((string key, BoardTool[] tools) in ToolGroups)
        {
            GroupButton(key).IsChecked = tools.Contains(tool);
            if (this.TryFindResource(IconOf(_groupTool[key]), out object? icon) && icon is Geometry geometry)
            {
                GroupIcon(key).Data = geometry;
            }

            GroupVariants(key).IsVisible = key == GroupOf(tool);
        }
    }

    /// <summary>Dica do botão do grupo: o nome e as ferramentas com as teclas de cada uma.</summary>
    private void UpdateGroupToolTips()
    {
        foreach ((string key, BoardTool[] tools) in ToolGroups)
        {
            string members = string.Join(", ", tools.Select(t => Text($"Command.{t}") + KeyHint(t)));
            ToolTip.SetTip(GroupButton(key), $"{Text($"ToolGroup.{key}")}: {members}");
        }
    }
}
