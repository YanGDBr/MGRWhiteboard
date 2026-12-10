using Avalonia.Controls;
using Avalonia.Controls.Primitives;

using MGR.Core.Commands;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Agrupar, desagrupar, travar e destravar (menu da seleção, paleta e atalhos).</summary>
public partial class MainWindow
{
    private void SetUpGroups() => Board.LockedItemContextRequested += (_, id) => ShowLockedItemMenu(id);

    /// <summary>Agrupa a seleção (pelo menos dois traços ou itens).</summary>
    internal bool GroupSelection()
    {
        if (Board.Selection.Count + Board.SelectedItems.Count < 2)
        {
            StatusText.Text = LassoMessage("Group.Nothing");
            return false;
        }

        _history.Execute(DocumentCommands.Group(_history.Document, Board.Selection, Board.SelectedItems));
        StatusText.Text = Text("Group.Done");
        return true;
    }

    internal void UngroupSelection()
    {
        DocumentCommand command = DocumentCommands.Ungroup(_history.Document, Board.Selection, Board.SelectedItems);
        if (command.IsEmpty)
        {
            StatusText.Text = Text("Group.NoneToUndo");
            return;
        }

        _history.Execute(command);
        StatusText.Text = Text("Group.Undone");
    }

    /// <summary>Trava os itens da seleção (traços não travam) e desfaz a seleção.</summary>
    internal bool LockSelection()
    {
        if (Board.SelectedItems.Count == 0)
        {
            StatusText.Text = LassoMessage("Lock.Nothing");
            return false;
        }

        _history.Execute(DocumentCommands.SetLocked(_history.Document, Board.SelectedItems, locked: true));
        Board.ClearSelection();
        StatusText.Text = Text("Lock.Done");
        return true;
    }

    internal void UnlockItems(IEnumerable<ItemId> items)
    {
        DocumentCommand command = DocumentCommands.SetLocked(_history.Document, items, locked: false);
        if (!command.IsEmpty)
        {
            _history.Execute(command);
            StatusText.Text = Text("Lock.Undone");
        }
    }

    private void ShowLockedItemMenu(ItemId id)
    {
        var menu = new ContextMenu
        {
            ItemsSource = new List<MenuItem> { Item(Text("Command.Unlock"), () => UnlockItems([id])) },
            Placement = PlacementMode.Pointer,
        };
        menu.Open(Board);
    }
}
