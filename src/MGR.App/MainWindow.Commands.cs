using Avalonia.Input;

using MGR.App.Board;

namespace MGR.App;

/// <summary>
/// Paleta de comandos (Ctrl+K ou F1): todas as ações do app com os atalhos delas, buscáveis pelo nome.
/// Também serve de lista de atalhos: os gestos de mouse aparecem no fim, só para consulta.
/// </summary>
public partial class MainWindow
{
    private IReadOnlyList<AppCommand> _allCommands = [];

    private void SetUpCommands()
    {
        CommandsMenuItem.Click += (_, _) => OpenCommandPalette();
        FullScreenMenuItem.Click += (_, _) => ToggleFullScreen();
        CommandsButton.Click += (_, _) => OpenCommandPalette();
        PaletteSearch.TextChanged += (_, _) => FilterCommands();
        PaletteList.Tapped += (_, _) => RunSelectedCommand();
    }

    /// <summary>Todas as ações, na ordem em que aparecem na paleta.</summary>
    internal IReadOnlyList<AppCommand> BuildCommands()
    {
        var commands = new List<AppCommand>
        {
            new(Text("Command.Select"), KeyLabel(BoardTool.Select), () => SelectTool(BoardTool.Select)),
            new(Text("Command.Hand"), string.Join(" · ", new[] { KeyLabel(BoardTool.Hand), Text("Command.Hand.Keys") }.Where(k => k.Length > 0)), () => SelectTool(BoardTool.Hand)),
            new(Text("Command.Laser"), KeyLabel(BoardTool.Laser), () => SelectTool(BoardTool.Laser)),
            new(Text("Command.Circuit"), KeyLabel(BoardTool.Circuit), () => SelectTool(BoardTool.Circuit)),
            new(Text("Command.Chemistry"), KeyLabel(BoardTool.Chemistry), () => SelectTool(BoardTool.Chemistry)),
            new(Text("Command.Physics"), KeyLabel(BoardTool.Physics), () => SelectTool(BoardTool.Physics)),
            new(Text("Command.Presentation"), "F5", () => SetPresenting(!Presenting)),
            new(Text("Command.FullScreen"), "F11", ToggleFullScreen),
            new(Text("Command.FormulaPen"), KeyLabel(BoardTool.FormulaPen), () => SelectTool(BoardTool.FormulaPen)),
            new(Text("Command.FreePen"), KeyLabel(BoardTool.FreePen), () => SelectTool(BoardTool.FreePen)),
            new(Text("Command.ShapePen"), KeyLabel(BoardTool.ShapePen), () => SelectTool(BoardTool.ShapePen)),
            new(Text("Command.Highlighter"), KeyLabel(BoardTool.Highlighter), () => SelectTool(BoardTool.Highlighter)),
            new(Text("Command.Shapes"), KeyLabel(BoardTool.Shapes), () => SelectTool(BoardTool.Shapes)),
            new(Text("Command.Solids"), KeyLabel(BoardTool.Solids), () => SelectTool(BoardTool.Solids)),
            new(Text("Command.Eraser"), KeyLabel(BoardTool.Eraser), () => SelectTool(BoardTool.Eraser)),
            new(Text("Command.EraserStroke"), string.Empty, () =>
            {
                SelectTool(BoardTool.Eraser);
                SetEraser(EraserMode.Stroke, Board.EraserSize);
            }),
            new(Text("Command.EraserPartial"), string.Empty, () =>
            {
                SelectTool(BoardTool.Eraser);
                SetEraser(EraserMode.Partial, Board.EraserSize);
            }),
            new(Text("Command.Lasso"), KeyLabel(BoardTool.Lasso), () => SelectTool(BoardTool.Lasso)),
            new(Text("Command.Text"), KeyLabel(BoardTool.Text), () => SelectTool(BoardTool.Text)),
            new(Text("Command.TypedFormula"), KeyLabel(BoardTool.TypedFormula), () => SelectTool(BoardTool.TypedFormula)),
            new(Text("Command.ConvertNow"), "Enter", () => _recognition.ConvertNow()),
            new(Text("Command.Search"), "Ctrl+F", OpenSearch),
            new(Text("Command.InsertDocument"), string.Empty, () => _ = InsertDocumentAsync()),
            new(Text("Command.Undo"), "Ctrl+Z", Undo),
            new(Text("Command.Redo"), "Ctrl+Y", Redo),
            new(Text("Command.Copy"), "Ctrl+C", () => _ = CopyAsync()),
            new(Text("Command.Cut"), "Ctrl+X", () => _ = CopyAsync(cut: true)),
            new(Text("Command.Paste"), "Ctrl+V", () => _ = PasteAnythingAsync()),
            new(Text("Command.Duplicate"), "Ctrl+D", () => Duplicate()),
            new(Text("Command.SelectAll"), "Ctrl+A", SelectAllOnBoard),
            new(Text("Command.FrameBox"), "Ctrl+B", () => FrameSelection(MGR.Rendering.Handwriting.FrameKind.Box)),
            new(Text("Command.BraceLeft"), "Ctrl+Shift+B", () => FrameSelection(MGR.Rendering.Handwriting.FrameKind.BraceLeft)),
            new(Text("Command.BraceRight"), string.Empty, () => FrameSelection(MGR.Rendering.Handwriting.FrameKind.BraceRight)),
            new(Text("Command.Cover"), "Ctrl+H", () => CoverSelection()),
            new(Text("Command.Replay"), string.Empty, () => StartReplay()),
            new(Text("Command.Group"), "Ctrl+G", () => GroupSelection()),
            new(Text("Command.Ungroup"), "Ctrl+Shift+G", UngroupSelection),
            new(Text("Command.Lock"), "Ctrl+Shift+L", () => LockSelection()),
            new(Text("Command.UnlockAll"), string.Empty, () => UnlockItems([.. _history.Document.LockedItems])),
            new(Text("Command.ShowAllCovers"), string.Empty, () => Board.SetAllCovers(revealed: true)),
            new(Text("Command.HideAllCovers"), string.Empty, () => Board.SetAllCovers(revealed: false)),
            new(Text("Command.RotateRight"), "Ctrl+R", () => Board.RotateSelection(90)),
            new(Text("Command.RotateLeft"), "Ctrl+Shift+R", () => Board.RotateSelection(-90)),
            new(Text("Gesture.Rotate"), Text("Gesture.Rotate.Keys"), null),
            new(Text("Command.BringToFront"), "Ctrl+]", () => ReorderSelection(toFront: true)),
            new(Text("Command.SendToBack"), "Ctrl+[", () => ReorderSelection(toFront: false)),
            new(Text("Command.DeleteSelection"), "Delete", DeleteSelection),
            new(Text("Command.PasteImage"), string.Empty, () => _ = PasteAsync()),
            new(Text("Command.ZoomIn"), "Ctrl+=", () => Board.ZoomBy(1.25)),
            new(Text("Command.ZoomOut"), "Ctrl+-", () => Board.ZoomBy(0.8)),
            new(Text("Command.ZoomReset"), "Ctrl+0", Board.ResetZoom),
            new(Text("Command.ZoomFit"), "Shift+1", Board.FitToContent),
            new(Text("Command.Theme"), string.Empty, ToggleTheme),
        };

        // Modelos de página e lugares marcados, antes dos gestos (que ficam no fim, só para consulta).
        int gestures = commands.FindIndex(c => c.Run is null);
        commands.InsertRange(gestures < 0 ? commands.Count : gestures, PlaceCommands());
        gestures = commands.FindIndex(c => c.Run is null);
        commands.InsertRange(gestures < 0 ? commands.Count : gestures, TemplateCommands());
        gestures = commands.FindIndex(c => c.Run is null);
        commands.InsertRange(gestures < 0 ? commands.Count : gestures, DiagramCommands());
        gestures = commands.FindIndex(c => c.Run is null);
        commands.Insert(gestures < 0 ? commands.Count : gestures, new AppCommand(Text("Graph.Draw"), string.Empty, () => DrawGraph()));

        commands.AddRange(Enum.GetValues<PhysicsChoice>().Select(choice =>
            new AppCommand(Format("Command.PhysicsChoice", Text($"Physics.{choice}")), string.Empty, () => SetPhysicsChoice(choice))));
        commands.AddRange(Enum.GetValues<MGR.Core.Items.ShapePreset>().Where(p => !IsPhysicsPreset(p)).Select(preset =>
            new AppCommand(Format("Command.ShapePreset", Text($"ShapePreset.{preset}")), string.Empty, () =>
            {
                SelectTool(BoardTool.Shapes);
                SetShapePreset(preset);
            })));
        commands.AddRange(Enum.GetValues<MGR.Core.Items.FillStyle>().Select(fill =>
            new AppCommand(Format("Command.Fill", Text($"Fill.{fill}")), string.Empty, () => SetShapeFill(fill))));
        commands.AddRange(Enum.GetValues<MGR.Core.Items.SolidKind>().Select(kind =>
            new AppCommand(Format("Command.Solid", Text($"Solid.{kind}")), string.Empty, () =>
            {
                SelectTool(BoardTool.Solids);
                SetSolidKind(kind);
            })));
        commands.AddRange(PreferencesPanel.Backgrounds.Select(background =>
            new AppCommand(Format("Command.Background", Text($"Background.{background}")), string.Empty,
                () => UpdateSettings(_settings with { Background = background }))));
        commands.AddRange(
        [
            new(Text("Command.New"), "Ctrl+N", () => _ = NewBoardAsync()),
            new(Text("Command.Open"), "Ctrl+O", () => _ = OpenAsync()),
            new(Text("Command.Save"), "Ctrl+S", () => _ = SaveAsync()),
            new(Text("Command.SaveAs"), "Ctrl+Shift+S", () => _ = SaveAsync(saveAs: true)),
        ]);
        commands.AddRange(_recent.Paths.Select(path =>
            new AppCommand(Format("Command.OpenRecent", Path.GetFileNameWithoutExtension(path)), string.Empty, () => _ = OpenRecentAsync(path))));
        commands.AddRange(
        [
            new(Text("Command.HandwritingProfile"), string.Empty, () => OpenHandwritingProfile()),
            new(Text("Command.Preferences"), "Ctrl+,", () => OpenPreferences()),
            new(Text("Command.Commands"), "Ctrl+K", null),
            new(Text("Gesture.Pan"), Text("Gesture.Pan.Keys"), null),
            new(Text("Gesture.Zoom"), Text("Gesture.Zoom.Keys"), null),
            new(Text("Gesture.Correct"), Text("Gesture.Correct.Keys"), null),
            new(Text("Gesture.Straight"), Text("Gesture.Straight.Keys"), null),
            new(Text("Gesture.NoSnap"), Text("Gesture.NoSnap.Keys"), null),
            new(Text("Gesture.ClickSelect"), Text("Gesture.ClickSelect.Keys"), null),
        ]);
        return commands;
    }

    /// <summary>Abre a paleta com a busca vazia e o foco nela.</summary>
    internal void OpenCommandPalette()
    {
        if (!CommitTextEditing())
        {
            CancelTextEditing();
        }

        _allCommands = BuildCommands();
        PaletteSearch.Text = string.Empty;
        FilterCommands();
        PalettePanel.IsVisible = true;
        PaletteSearch.Focus();
    }

    internal void CloseCommandPalette()
    {
        PalettePanel.IsVisible = false;
        Board.Focus();
    }

    /// <summary>Teclas da paleta aberta: setas escolhem, Enter executa, Esc fecha. Devolve se tratou a tecla.</summary>
    private bool HandlePaletteKey(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                CloseCommandPalette();
                return true;
            case Key.Enter:
                RunSelectedCommand();
                return true;
            case Key.Down:
                PaletteList.SelectedIndex = Math.Min(PaletteList.ItemCount - 1, PaletteList.SelectedIndex + 1);
                PaletteList.ScrollIntoView(PaletteList.SelectedIndex);
                return true;
            case Key.Up:
                PaletteList.SelectedIndex = Math.Max(0, PaletteList.SelectedIndex - 1);
                PaletteList.ScrollIntoView(PaletteList.SelectedIndex);
                return true;
            default:
                return false;
        }
    }

    private void FilterCommands()
    {
        string query = PaletteSearch.Text ?? string.Empty;
        List<AppCommand> shown = [.. _allCommands.Where(c => c.Matches(query))];
        PaletteList.ItemsSource = shown;
        PaletteList.SelectedIndex = shown.FindIndex(c => c.Run is not null);
    }

    /// <summary>Executa o comando escolhido e fecha a paleta (linhas só informativas não fazem nada).</summary>
    internal void RunSelectedCommand()
    {
        if (PaletteList.SelectedItem is not AppCommand { Run: { } run })
        {
            return;
        }

        CloseCommandPalette();
        run();
    }

    private void DeleteSelection()
    {
        if (Board.HasAnySelection)
        {
            _history.Execute(MGR.Core.Commands.DocumentCommands.EraseSelection(_history.Document, Board.Selection, Board.SelectedItems));
            Board.ClearSelection();
        }
    }
}
