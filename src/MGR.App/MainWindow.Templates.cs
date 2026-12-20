using Avalonia;
using Avalonia.Controls;

using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Inserir um modelo de página (menu e paleta): no meio da área visível, agrupado e selecionado.</summary>
public partial class MainWindow
{
    private void SetUpTemplates()
    {
        TemplateMenuItem.ItemsSource = Enum.GetValues<PageTemplate>()
            .Select(t => Item(Text($"Template.{t}"), () => InsertTemplate(t)))
            .ToList();
        TemplateMenuItem.IsVisible = FeatureFlags.PageTemplates;
    }

    /// <summary>Comandos da paleta para os modelos de página (nenhum enquanto estiverem desligados).</summary>
    private IEnumerable<AppCommand> TemplateCommands() => !FeatureFlags.PageTemplates ? [] :
        Enum.GetValues<PageTemplate>()
            .Select(t => new AppCommand(Format("Command.Template", Text($"Template.{t}")), string.Empty, () => InsertTemplate(t)));

    /// <summary>Insere o modelo num passo só de desfazer e seleciona o grupo, para poder movê-lo.</summary>
    internal List<BoardItem> InsertTemplate(PageTemplate template)
    {
        MGR.Core.Geometry.Bounds visible = Board.VisibleArea;
        var origin = new Point(visible.CenterX - (PageTemplates.Width / 2), Math.Max(visible.Top + 20, visible.CenterY - 350));
        List<BoardItem> items = PageTemplates.Build(template, origin, Text);
        _history.Execute(DocumentCommands.AddItems(items, "Inserir modelo", group: true));
        Board.Select([], items.Select(i => i.Id));
        Board.EnsureVisible(items.Aggregate(MGR.Core.Geometry.Bounds.Empty, (b, i) => b.Union(i.Bounds)));
        return items;
    }
}
