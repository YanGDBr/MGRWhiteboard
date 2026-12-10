using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Platform.Storage;

using MGR.Core.Commands;
using MGR.Core.Documents;

namespace MGR.App;

/// <summary>
/// Lugares marcados ("Exercício 3") e ligações: marcar a seleção ou a vista (Ctrl+M), ir a um lugar pelo
/// menu ou pela paleta, e ligar a seleção a um lugar ou a outra lousa.
/// </summary>
public partial class MainWindow
{
    private void SetUpPlaces()
    {
        Board.LinkFollowed += (_, link) => FollowLink(link);
        Board.LinkContextRequested += (_, link) =>
        {
            var menu = new ContextMenu
            {
                ItemsSource = new List<MenuItem> { Item(Text("Link.Remove"), () => _history.Execute(DocumentCommands.Unlink(_history.Document, link.Id))) },
                Placement = PlacementMode.Pointer,
            };
            menu.Open(Board);
        };
        if (MenuButton.Flyout is MenuFlyout flyout)
        {
            flyout.Opening += (_, _) => UpdatePlacesMenu();
        }

        UpdatePlacesMenu();
    }

    /// <summary>Pede o nome e marca a seleção (ou a área visível) como lugar.</summary>
    internal void MarkPlace()
    {
        string suggestion = Format("Place.DefaultName", _history.Document.Places.Count + 1);
        var box = new TextBox { Text = suggestion, Width = 200 };
        var flyout = new Flyout { Content = box, Placement = PlacementMode.Pointer };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                MarkPlace(string.IsNullOrWhiteSpace(box.Text) ? suggestion : box.Text.Trim());
                flyout.Hide();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                flyout.Hide();
                e.Handled = true;
            }
        };
        flyout.Opened += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        flyout.ShowAt(Board, showAtPointer: true);
    }

    /// <summary>Marca o lugar com o nome dado (exposto para os testes).</summary>
    internal BoardPlace MarkPlace(string name)
    {
        MGR.Core.Geometry.Bounds area = Board.HasAnySelection ? Board.SelectionArea.Inflate(20) : Board.VisibleArea;
        var place = BoardPlace.Create(name, area);
        _history.Execute(DocumentCommands.PutPlace(place));
        StatusText.Text = Format("Place.Marked", name);
        UpdatePlacesMenu();
        return place;
    }

    /// <summary>Liga a seleção a um lugar desta lousa.</summary>
    internal bool LinkSelectionToPlace(BoardPlace place)
    {
        if (!Board.HasAnySelection)
        {
            StatusText.Text = LassoMessage("Link.Nothing");
            return false;
        }

        _history.Execute(DocumentCommands.Link(_history.Document, BoardLink.ToPlace(Board.Selection, Board.SelectedItems, place.Id)));
        StatusText.Text = Format("Link.Done", place.Name);
        return true;
    }

    private async Task LinkSelectionToBoardAsync()
    {
        if (!Board.HasAnySelection)
        {
            StatusText.Text = LassoMessage("Link.Nothing");
            return;
        }

        List<Core.Ink.StrokeId> strokes = [.. Board.Selection];
        List<Core.Items.ItemId> items = [.. Board.SelectedItems];
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Text("Link.PickBoard"),
            AllowMultiple = false,
            FileTypeFilter = [BoardFileType],
        });
        if (files.Count == 1 && files[0].TryGetLocalPath() is { } path)
        {
            _history.Execute(DocumentCommands.Link(_history.Document, BoardLink.ToBoard(strokes, items, path)));
            StatusText.Text = Format("Link.Done", Path.GetFileNameWithoutExtension(path));
        }
    }

    internal void FollowLink(BoardLink link)
    {
        if (link.PlaceId is Guid id && _history.Document.FindPlace(id) is { } place)
        {
            Board.GoToPlace(place);
            StatusText.Text = Format("Place.Went", place.Name);
        }
        else if (link.BoardPath is { } path)
        {
            _ = OpenRecentAsync(path);
        }
        else
        {
            StatusText.Text = Text("Link.Broken");
        }

        ShowToast();
    }

    /// <summary>Itens do menu da seleção: ligar a um dos lugares ou a outra lousa.</summary>
    private MenuItem LinkMenu()
    {
        var link = new MenuItem { Header = Text("Link.Menu") };
        link.ItemsSource = _history.Document.Places
            .Select(p => Item(p.Name, () => LinkSelectionToPlace(p)))
            .Append(Item(Text("Link.OtherBoard"), () => _ = LinkSelectionToBoardAsync()))
            .ToList();
        return link;
    }

    private void UpdatePlacesMenu()
    {
        var items = new List<object> { Item(Text("Place.Mark"), MarkPlace) };
        if (_history.Document.Places.Count > 0)
        {
            items.Add(new Separator());
            items.AddRange(_history.Document.Places.Select(p => Item(Format("Place.GoTo", p.Name), () => Board.GoToPlace(p))));
        }

        PlacesMenuItem.ItemsSource = items;
    }

    /// <summary>Comandos da paleta: marcar, ir e tirar lugares.</summary>
    private IEnumerable<AppCommand> PlaceCommands() =>
    [
        new(Text("Place.Mark"), "Ctrl+M", MarkPlace),
        .. _history.Document.Places.Select(p => new AppCommand(Format("Place.GoTo", p.Name), string.Empty, () => Board.GoToPlace(p))),
        .. _history.Document.Places.Select(p => new AppCommand(Format("Place.Remove", p.Name), string.Empty,
            () => _history.Execute(DocumentCommands.RemovePlace(_history.Document, p.Id)))),
    ];
}
