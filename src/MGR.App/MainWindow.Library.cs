using System.Diagnostics;

using Avalonia;
using Avalonia.Controls;
using IconPath = Avalonia.Controls.Shapes.Path;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

using MGR.Core.Documents;
using MGR.Core.Persistence;

using IOPath = System.IO.Path;

namespace MGR.App;

/// <summary>
/// Biblioteca de lousas na barra lateral (U5): busca, nova lousa, favoritos, recentes e as pastas da biblioteca
/// (<c>Documentos\MGRWhiteboard</c>). Clique abre; clique direito renomeia, move, duplica, favorita, mostra no
/// Explorador ou manda para a Lixeira; arrastar uma lousa para uma pasta a move. Ctrl+\ recolhe o painel.
/// </summary>
public partial class MainWindow
{
    /// <summary>Distância (em pixels) que o mouse anda com o botão apertado antes de virar arrasto.</summary>
    private const double DragThreshold = 6;

    private BoardLibrary _library = null!;

    /// <summary>Linhas que aceitam uma lousa arrastada, com a pasta de destino de cada uma.</summary>
    private readonly List<(Control Row, string Folder)> _dropTargets = [];

    private (string Path, Point Start, bool Dragging)? _drag;

    /// <summary>Biblioteca em uso (exposta para os testes de interface).</summary>
    internal BoardLibrary Library => _library;

    /// <summary>Manda um arquivo ou pasta para a Lixeira do Windows (os testes trocam por apagar de vez).</summary>
    internal Action<string> SendToRecycleBin { get; set; } = MoveToRecycleBin;

    /// <summary>Mostra o arquivo selecionado no Explorador (os testes trocam por nada).</summary>
    internal Action<string> RevealInExplorer { get; set; } = path =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

    private void SetUpLibrary(string root)
    {
        _library = new BoardLibrary(root);
        NewBoardButton.Click += (_, _) => _ = NewBoardInLibraryAsync();
        NewFolderButton.Click += (_, _) => NewFolder(null);
        CollapseLibraryButton.Click += (_, _) => SetLibraryOpen(false);
        LibraryButton.Click += (_, _) => SetLibraryOpen(true);
        LibrarySearch.TextChanged += (_, _) => RefreshLibrary();
        LibrarySearch.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                LibrarySearch.Text = string.Empty;
                Board.Focus();
                e.Handled = true;
            }
        };
        UpdateLibraryVisibility();
        RefreshLibrary();
    }

    internal bool IsLibraryOpen => _settings.LibraryOpen;

    /// <summary>Abre ou recolhe a barra lateral; o estado fica nas preferências.</summary>
    internal void SetLibraryOpen(bool open)
    {
        if (open != _settings.LibraryOpen)
        {
            UpdateSettings(_settings with { LibraryOpen = open });
        }

        UpdateLibraryVisibility();
        if (open)
        {
            AdvanceLesson(9);
        }
    }

    /// <summary>A tela cheia mantém a biblioteca. Só a apresentação oculta também o botão.</summary>
    private void UpdateLibraryVisibility()
    {
        LibraryPanel.IsVisible = _settings.LibraryOpen && !Presenting;
        LibraryButton.IsVisible = !_settings.LibraryOpen && !Presenting;
    }

    /// <summary>Ctrl+\ (no teclado ABNT2 a tecla fica ao lado do Shift esquerdo).</summary>
    private static bool IsLibraryShortcut(KeyEventArgs e) =>
        e.KeyModifiers.HasFlag(KeyModifiers.Control)
        && (e.Key is Key.OemBackslash or Key.Oem5 || e.KeySymbol is "\\" or "\u001c");

    /// <summary>Remonta a lista: resultados da busca, ou favoritos, recentes e a árvore de pastas.</summary>
    internal void RefreshLibrary()
    {
        LibraryList.Children.Clear();
        _dropTargets.Clear();
        string query = LibrarySearch.Text ?? string.Empty;
        if (BoardLibrary.Normalize(query).Length > 0)
        {
            Section("Library.Results");
            List<LibraryBoard> results = [.. _library.Search(query)];
            foreach (LibraryBoard board in results)
            {
                LibraryList.Children.Add(BoardRow(board.Path, board.Name, 0, "Icon.Page"));
            }

            if (results.Count == 0)
            {
                LibraryList.Children.Add(Hint("Library.NoResults"));
            }

            return;
        }

        IReadOnlyList<string> favorites = _library.Favorites;
        if (favorites.Count > 0)
        {
            Section("Library.Favorites");
            foreach (string path in favorites)
            {
                LibraryList.Children.Add(BoardRow(path, IOPath.GetFileNameWithoutExtension(path), 0, "Icon.Star"));
            }
        }

        List<string> recent = [.. _recent.Paths.Where(File.Exists).Take(5)];
        if (recent.Count > 0)
        {
            Section("Library.Recent");
            foreach (string path in recent)
            {
                LibraryList.Children.Add(BoardRow(path, IOPath.GetFileNameWithoutExtension(path), 0, "Icon.Clock"));
            }
        }

        TextBlock folders = Section("Library.Folders");
        LibraryFolder tree = _library.Scan();
        AddFolderContents(tree, 0);
        if (tree.Folders.Count == 0 && tree.Boards.Count == 0)
        {
            LibraryList.Children.Add(Hint("Library.Empty"));
        }

        // Soltar uma lousa no título "Pastas" a leva para a raiz da biblioteca.
        _dropTargets.Add((folders, _library.Root));
    }

    private void AddFolderContents(LibraryFolder folder, int depth)
    {
        foreach (LibraryFolder child in folder.Folders)
        {
            bool collapsed = _library.IsCollapsed(child.Path);
            LibraryList.Children.Add(FolderRow(child, depth, collapsed));
            if (!collapsed)
            {
                AddFolderContents(child, depth + 1);
            }
        }

        foreach (LibraryBoard board in folder.Boards)
        {
            LibraryList.Children.Add(BoardRow(board.Path, board.Name, depth, "Icon.Page", inTree: true));
        }
    }

    private TextBlock Section(string key)
    {
        var title = new TextBlock { Text = Text(key), Classes = { "librarySection" } };
        LibraryList.Children.Add(title);
        return title;
    }

    private static TextBlock Hint(string key) =>
        new() { Text = Text(key), Classes = { "hint" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 4) };

    private static Button Row(string name, string icon, int depth, Control? leading = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(depth * 14, 0, 0, 0) };
        if (leading is not null)
        {
            content.Children.Add(leading);
        }

        content.Children.Add(new IconPath { Classes = { "icon", "small" }, Data = (Geometry)Application.Current!.FindResource(icon)! });
        content.Children.Add(new TextBlock { Text = name, Classes = { "toolText" }, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 190 - (depth * 14) });
        return new Button { Classes = { "libraryRow" }, Content = content, Tag = name };
    }

    private Button FolderRow(LibraryFolder folder, int depth, bool collapsed)
    {
        var chevron = new IconPath
        {
            Classes = { "icon", "small" },
            Data = (Geometry)Application.Current!.FindResource(collapsed ? "Icon.ChevronRight" : "Icon.ChevronDown")!,
        };
        Button row = Row(folder.Name, "Icon.Folder", depth, chevron);
        row.Click += (_, _) =>
        {
            _library.SetCollapsed(folder.Path, !collapsed);
            RefreshLibrary();
        };
        row.ContextMenu = new ContextMenu
        {
            ItemsSource = new object[]
            {
                MenuEntry("Library.NewBoardHere", () => _ = NewBoardInLibraryAsync(folder.Path)),
                MenuEntry("Library.NewFolderHere", () => NewFolder(folder.Path)),
                new Separator(),
                MenuEntry("Library.Rename", () => BeginRename(row, folder.Path, folder.Name)),
                MenuEntry("Library.Reveal", () => RevealInExplorer(folder.Path)),
                new Separator(),
                MenuEntry("Library.Delete", () => DeleteEntry(folder.Path, folder.Name)),
            },
        };
        _dropTargets.Add((row, folder.Path));
        return row;
    }

    /// <summary>Linha de uma lousa; na árvore de pastas ganha o espaço da setinha, para alinhar com as pastas.</summary>
    private Button BoardRow(string path, string name, int depth, string icon, bool inTree = false)
    {
        Button row = Row(name, icon, depth, inTree ? new Border { Width = 16 } : null);
        bool inside = _library.Contains(path);
        row.Classes.Set("current", SamePath(path, _session.CurrentPath));
        ToolTip.SetTip(row, inside ? name : Format("Library.Outside", path));
        row.Click += (_, _) => _ = OpenFromLibraryAsync(path);

        var entries = new List<object>();
        if (inside)
        {
            entries.Add(MenuEntry("Library.Rename", () => BeginRename(row, path, name)));
            entries.Add(new MenuItem { Header = Text("Library.MoveTo"), ItemsSource = MoveTargets(path) });
            entries.Add(MenuEntry("Library.Duplicate", () => Duplicate(path)));
            bool favorite = _library.IsFavorite(path);
            entries.Add(MenuEntry(favorite ? "Library.Unfavorite" : "Library.Favorite", () =>
            {
                _library.SetFavorite(path, !favorite);
                RefreshLibrary();
            }));
        }
        else
        {
            entries.Add(MenuEntry("Library.BringIn", () => BringIntoLibrary(path)));
        }

        entries.Add(MenuEntry("Library.Reveal", () => RevealInExplorer(path)));
        if (inside)
        {
            entries.Add(new Separator());
            entries.Add(MenuEntry("Library.Delete", () => DeleteEntry(path, name)));

            // Arrastar para uma pasta move a lousa (o botão captura o mouse, então os eventos chegam aqui).
            row.AddHandler(PointerPressedEvent, (_, e) =>
            {
                if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
                {
                    _drag = (path, e.GetPosition(this), false);
                }
            }, RoutingStrategies.Tunnel, handledEventsToo: true);
            row.AddHandler(PointerMovedEvent, (_, e) => DragOver(e.GetPosition(this)), RoutingStrategies.Bubble, handledEventsToo: true);
            row.AddHandler(PointerReleasedEvent, (_, e) => Drop(e.GetPosition(this)), RoutingStrategies.Bubble, handledEventsToo: true);
        }

        row.ContextMenu = new ContextMenu { ItemsSource = entries };
        return row;
    }

    private static MenuItem MenuEntry(string key, Action action)
    {
        var item = new MenuItem { Header = Text(key) };
        item.Click += (_, _) => action();
        return item;
    }

    /// <summary>Pastas para onde a lousa pode ir (menos a pasta em que ela já está).</summary>
    private List<MenuItem> MoveTargets(string path)
    {
        string current = IOPath.GetDirectoryName(path)!;
        var targets = new List<(string Folder, string Label)> { (_library.Root, Text("Library.Root")) };
        void Add(LibraryFolder folder, string prefix)
        {
            foreach (LibraryFolder child in folder.Folders)
            {
                string label = prefix.Length == 0 ? child.Name : $"{prefix} › {child.Name}";
                targets.Add((child.Path, label));
                Add(child, label);
            }
        }

        Add(_library.Scan(), string.Empty);
        return [.. targets.Where(t => !SamePath(t.Folder, current)).Select(t => MenuEntry(t.Label, () => MoveEntry(path, t.Folder, t.Label)))];
    }

    private void DragOver(Point position)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        if (!drag.Dragging && Point.Distance(position, drag.Start) < DragThreshold)
        {
            return;
        }

        _drag = drag with { Dragging = true };
        Control? target = DropTargetAt(position)?.Row;
        foreach ((Control row, _) in _dropTargets)
        {
            row.Classes.Set("dropTarget", ReferenceEquals(row, target));
        }
    }

    private void Drop(Point position)
    {
        if (_drag is not { } drag)
        {
            return;
        }

        _drag = null;
        if (!drag.Dragging)
        {
            return;
        }

        if (DropTargetAt(position) is { } target)
        {
            MoveEntry(drag.Path, target.Folder, target.Folder == _library.Root ? Text("Library.Root") : IOPath.GetFileName(target.Folder));
        }
        else
        {
            RefreshLibrary();
        }
    }

    private (Control Row, string Folder)? DropTargetAt(Point position)
    {
        foreach ((Control row, string folder) in _dropTargets)
        {
            if (row.TranslatePoint(default, this) is { } origin && new Rect(origin, row.Bounds.Size).Contains(position))
            {
                return (row, folder);
            }
        }

        return null;
    }

    /// <summary>Simula o arrasto de uma lousa até a linha de uma pasta (para os testes).</summary>
    internal void DragBoardForTests(string path, Control target)
    {
        UpdateLayout();
        Point start = default;
        Point end = target.TranslatePoint(new Point(10, 5), this) ?? throw new InvalidOperationException("Linha fora da janela.");
        _drag = (path, start, false);
        DragOver(end);
        Drop(end);
    }

    /// <summary>Linha da biblioteca com o nome dado (para os testes).</summary>
    internal Button? LibraryRow(string name) =>
        LibraryList.Children.OfType<Button>().FirstOrDefault(b => b.Tag as string == name);

    /// <summary>Abre uma lousa da biblioteca (ou dos recentes); a aberta não é reaberta.</summary>
    internal async Task OpenFromLibraryAsync(string path)
    {
        if (SamePath(path, _session.CurrentPath))
        {
            return;
        }

        await OpenRecentAsync(path);
        RefreshLibrary();
    }

    /// <summary>Lousa nova já com casa na biblioteca: "Sem título N", na pasta dada ou na raiz.</summary>
    internal async Task NewBoardInLibraryAsync(string? folder = null)
    {
        if (!await ConfirmUnsavedAsync())
        {
            return;
        }

        string path = _library.NewBoardPath(Text("Library.NewBoardName"), folder);
        try
        {
            var document = new BoardDocument();
            BoardFile.Save(document, path);
            UseDocument(document, path);
            _recent.Add(path);
            UpdateRecentMenu();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = Format("Library.Failed", ex.Message);
        }

        RefreshLibrary();
        Board.Focus();
    }

    private void NewFolder(string? parent)
    {
        if (Try(() => _library.CreateFolder(Text("Library.NewFolder"), parent)) is not { } folder)
        {
            return;
        }

        if (parent is not null)
        {
            _library.SetCollapsed(parent, false);
        }

        RefreshLibrary();
        if (LibraryList.Children.OfType<Button>().FirstOrDefault(b => b.Tag as string == IOPath.GetFileName(folder)) is { } row)
        {
            BeginRename(row, folder, IOPath.GetFileName(folder));
        }
    }

    /// <summary>Troca o nome da linha por uma caixa de texto; Enter (ou sair da caixa) confirma e Esc cancela.</summary>
    internal TextBox BeginRename(Button row, string path, string name)
    {
        var box = new TextBox { Text = name, MinWidth = 160 };
        bool done = false;
        void Finish(bool accept)
        {
            if (done)
            {
                return;
            }

            done = true;
            if (accept && box.Text is { } text && text.Trim() != name)
            {
                if (Try(() => _library.Rename(path, text)) is { } renamed)
                {
                    Relocate(path, renamed);
                }
            }

            RefreshLibrary();
        }

        box.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Escape)
            {
                Finish(e.Key == Key.Enter);
                e.Handled = true;
            }
        };
        box.LostFocus += (_, _) => Finish(true);
        row.Content = box;
        box.AttachedToVisualTree += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return box;
    }

    private void MoveEntry(string path, string folder, string label)
    {
        if (Try(() => _library.Move(path, folder)) is { } moved)
        {
            Relocate(path, moved);
            if (!SamePath(path, moved))
            {
                StatusText.Text = Format("Library.Moved", IOPath.GetFileNameWithoutExtension(path), label);
            }
        }

        RefreshLibrary();
    }

    private void Duplicate(string path)
    {
        Try(() => BoardLibrary.Duplicate(path, Text("Library.CopySuffix")));
        RefreshLibrary();
    }

    /// <summary>Copia uma lousa de fora para a raiz da biblioteca e abre a cópia (o original fica onde está).</summary>
    private void BringIntoLibrary(string path)
    {
        string? copy = Try(() =>
        {
            string target = _library.NewBoardPath(IOPath.GetFileNameWithoutExtension(path));
            File.Copy(path, target);
            return target;
        });
        if (copy is not null)
        {
            _ = OpenFromLibraryAsync(copy);
        }
    }

    /// <summary>Manda para a Lixeira; se for a lousa aberta (ou a pasta dela), a janela fica com uma lousa vazia.</summary>
    internal void DeleteEntry(string path, string name)
    {
        if (_session.CurrentPath is { } current && (SamePath(current, path) || IsInside(current, path)))
        {
            _session.DiscardRecovery();
            UseDocument(new BoardDocument(), path: null);
        }

        if (Try(() =>
        {
            SendToRecycleBin(path);
            return path;
        }) is not null)
        {
            _library.Forget(path);
            foreach (string gone in _recent.Paths.Where(p => SamePath(p, path) || IsInside(p, path)).ToList())
            {
                _recent.Remove(gone);
            }

            UpdateRecentMenu();
            StatusText.Text = Format("Library.Deleted", name);
        }

        RefreshLibrary();
    }

    /// <summary>Um arquivo ou pasta mudou de lugar: a lousa aberta e os recentes acompanham.</summary>
    private void Relocate(string from, string to)
    {
        if (_session.CurrentPath is { } current)
        {
            if (SamePath(current, from))
            {
                _session.Relocated(to);
            }
            else if (IsInside(current, from))
            {
                _session.Relocated(to + IOPath.GetFullPath(current)[IOPath.GetFullPath(from).Length..]);
            }
        }

        _recent.Relocate(from, to);
        UpdateRecentMenu();
        UpdateTitle();
    }

    /// <summary>Executa uma operação de arquivo; um erro vira aviso e devolve nulo.</summary>
    private T? Try<T>(Func<T> operation)
        where T : class
    {
        try
        {
            return operation();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText.Text = Format("Library.Failed", ex.Message);
            return null;
        }
    }

    private static bool SamePath(string? a, string? b) =>
        a is not null && b is not null && string.Equals(IOPath.GetFullPath(a), IOPath.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static bool IsInside(string path, string folder) =>
        IOPath.GetFullPath(path).StartsWith(IOPath.GetFullPath(folder) + IOPath.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static void MoveToRecycleBin(string path)
    {
        if (File.Exists(path))
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
        else
        {
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        }
    }
}
