using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

using MGR.App.Settings;
using MGR.Core.Documents;
using MGR.Core.Persistence;

namespace MGR.App;

/// <summary>Arquivos da lousa: novo, abrir, salvar, salvamento automático e recuperação.</summary>
public partial class MainWindow
{
    private static readonly TimeSpan AutosaveInterval = TimeSpan.FromSeconds(20);

    private readonly BoardFileSession _session;
    private readonly RecentBoards _recent;
    private readonly DispatcherTimer _autosaveTimer = new() { Interval = AutosaveInterval };
    private bool _closeConfirmed;

    internal BoardFileSession Session => _session;

    private static FilePickerFileType BoardFileType => new(Text("File.TypeName")) { Patterns = ["*" + BoardFile.Extension] };

    private void SetUpFiles()
    {
        NewMenuItem.Click += (_, _) => _ = NewBoardInLibraryAsync();
        OpenMenuItem.Click += (_, _) => _ = OpenAsync();
        SaveMenuItem.Click += (_, _) => _ = SaveAsync();
        SaveAsMenuItem.Click += (_, _) => _ = SaveAsync(saveAs: true);
        UpdateRecentMenu();
        _autosaveTimer.Tick += (_, _) => AutosaveNow();
        _autosaveTimer.Start();
        RecoverButton.Click += (_, _) => RecoverFromAutosave();
        DiscardRecoveryButton.Click += (_, _) =>
        {
            _session.DiscardRecovery();
            RecoveryBanner.IsVisible = false;
            ProcessIncomingBoards();
        };
        Opened += (_, _) => RecoveryBanner.IsVisible = _session.HasRecovery;
        Closing += OnClosing;
    }

    /// <summary>Atalhos de arquivo; devolve verdadeiro se tratou a tecla.</summary>
    private bool HandleFileShortcut(KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return false;
        }

        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.N:
                _ = NewBoardInLibraryAsync();
                return true;
            case Key.O:
                _ = OpenAsync();
                return true;
            case Key.S:
                _ = SaveAsync(saveAs: shift);
                return true;
            default:
                return false;
        }
    }

    private void UpdateTitle()
    {
        string name = _session.FileName ?? Text("File.Untitled");
        Title = $"{(_session.IsDirty ? "• " : string.Empty)}{name} — MGRWhiteboard";
        DocumentTitle.Text = (_session.IsDirty ? "• " : string.Empty) + name;
    }

    internal async Task NewBoardAsync()
    {
        if (await ConfirmUnsavedAsync())
        {
            UseDocument(new BoardDocument(), path: null);
        }
    }

    internal async Task OpenAsync()
    {
        if (!await ConfirmUnsavedAsync())
        {
            return;
        }

        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Text("File.OpenTitle"),
            AllowMultiple = false,
            FileTypeFilter = [BoardFileType],
        });
        string? path = files.Count == 1 ? files[0].TryGetLocalPath() : null;
        if (path is not null)
        {
            OpenFrom(path);
        }
    }

    /// <summary>Abre uma lousa do disco; arquivos inválidos mostram o erro e mantêm a lousa atual.</summary>
    internal bool OpenFrom(string path)
    {
        try
        {
            UseDocument(BoardFile.Load(path), path);
            StatusText.Text = Format("File.Opened", Path.GetFileName(path));
            _recent.Add(path);
            UpdateRecentMenu();
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            StatusText.Text = Format("File.OpenFailed", ex.Message);
            return false;
        }
    }

    /// <summary>Salva; sem caminho (ou em "Salvar como"), pergunta onde. Devolve se salvou.</summary>
    internal async Task<bool> SaveAsync(bool saveAs = false)
    {
        // Na biblioteca, Ctrl+S só adianta o salvamento automático (a lousa já tem casa ou ganha uma).
        if (!saveAs && IsLibraryBoard)
        {
            bool saved = SaveLibraryBoardNow();
            if (saved && _session.CurrentPath is { } current)
            {
                StatusText.Text = Format("File.Saved", Path.GetFileName(current));
            }

            return saved;
        }

        string? path = saveAs ? null : _session.CurrentPath;
        if (path is null)
        {
            IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Text("File.SaveTitle"),
                SuggestedFileName = _session.FileName ?? Text("File.Untitled"),
                DefaultExtension = BoardFile.Extension.TrimStart('.'),
                FileTypeChoices = [BoardFileType],
                ShowOverwritePrompt = true,
            });
            path = file?.TryGetLocalPath();
            if (path is null)
            {
                return false;
            }
        }

        return SaveTo(path);
    }

    internal bool SaveTo(string path)
    {
        try
        {
            _session.SaveAs(path);
            UpdateTitle();
            StatusText.Text = Format("File.Saved", Path.GetFileName(path));
            _recent.Add(path);
            UpdateRecentMenu();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = Format("File.SaveFailed", ex.Message);
            return false;
        }
    }

    /// <summary>Lousas recentes (exposto para os testes de interface).</summary>
    internal RecentBoards Recent => _recent;

    /// <summary>Ao abrir o app, volta à última lousa usada (se a opção está ligada e não há uma sessão para recuperar).</summary>
    private void ReopenLastBoard()
    {
        if (_settings.ReopenLastBoard && !_session.HasRecovery && _recent.Paths.FirstOrDefault(File.Exists) is { } last)
        {
            OpenFrom(last);
        }
    }

    /// <summary>Abre uma lousa da lista de recentes; um arquivo que sumiu sai da lista.</summary>
    internal async Task OpenRecentAsync(string path)
    {
        if (!File.Exists(path))
        {
            _recent.Remove(path);
            UpdateRecentMenu();
            StatusText.Text = Format("File.Missing", Path.GetFileName(path));
            return;
        }

        if (await ConfirmUnsavedAsync())
        {
            OpenFrom(path);
        }
    }

    private void UpdateRecentMenu()
    {
        var items = new List<object>();
        foreach (string path in _recent.Paths)
        {
            var item = new MenuItem { Header = Path.GetFileNameWithoutExtension(path) };
            ToolTip.SetTip(item, path);
            item.Click += (_, _) => _ = OpenRecentAsync(path);
            items.Add(item);
        }

        if (items.Count == 0)
        {
            items.Add(new MenuItem { Header = Text("Menu.RecentEmpty"), IsEnabled = false });
        }
        else
        {
            var clear = new MenuItem { Header = Text("Menu.RecentClear") };
            clear.Click += (_, _) =>
            {
                _recent.Clear();
                UpdateRecentMenu();
            };
            items.Add(new Separator());
            items.Add(clear);
        }

        RecentMenuItem.ItemsSource = items;

        // A barra lateral mostra os mesmos recentes e destaca a lousa aberta.
        if (_library is not null)
        {
            RefreshLibrary();
        }
    }

    /// <summary>Fundos da lousa no menu, com o atual marcado.</summary>
    private void UpdateBackgroundMenu()
    {
        BackgroundMenuItem.ItemsSource = PreferencesPanel.Backgrounds.Select(background =>
        {
            var item = new MenuItem
            {
                Header = Text($"Background.{background}"),
                ToggleType = MenuItemToggleType.Radio,
                IsChecked = background == _settings.Background,
            };
            item.Click += (_, _) => UpdateSettings(_settings with { Background = background });
            return item;
        }).ToList();
    }

    /// <summary>Grava a cópia de recuperação se houver alterações não salvas.</summary>
    internal void AutosaveNow()
    {
        try
        {
            _session.Autosave();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A cópia de recuperação é uma rede de segurança; falhar nela não pode interromper a escrita.
            StatusText.Text = Format("File.AutosaveFailed", ex.Message);
        }
    }

    internal void RecoverFromAutosave()
    {
        try
        {
            BoardDocument recovered = _session.LoadRecovery();
            UseDocument(recovered, path: null);
            _session.Recovered(recovered);
            UpdateTitle();
            StatusText.Text = Text("Recovery.Done");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            StatusText.Text = Format("File.OpenFailed", ex.Message);
        }

        RecoveryBanner.IsVisible = false;
        ProcessIncomingBoards();
    }

    /// <summary>Pergunta o que fazer com alterações não salvas. Devolve falso se a pessoa cancelou.</summary>
    private async Task<bool> ConfirmUnsavedAsync()
    {
        // Lousa da biblioteca: salva sozinha, sem perguntar (só pergunta se a gravação falhar).
        if (!_session.IsDirty || (IsLibraryBoard && SaveLibraryBoardNow()))
        {
            return true;
        }

        var dialog = new ConfirmDialog { FlowDirection = FlowDirection, FontFamily = FontFamily };
        dialog.BoardName.Text = _session.FileName ?? Text("File.Untitled");
        UnsavedChoice choice = await dialog.ShowDialog<UnsavedChoice>(this);
        return choice switch
        {
            UnsavedChoice.Save => await SaveAsync(),
            UnsavedChoice.Discard => DiscardChanges(),
            _ => false,
        };
    }

    private bool DiscardChanges()
    {
        _session.DiscardRecovery();
        return true;
    }

    /// <summary>Troca o documento sem passar pela pergunta de alterações (para testes).</summary>
    internal void UseDocumentForTests(BoardDocument document) => UseDocument(document, path: null);

    /// <summary>Fecha sem perguntar sobre alterações (a cópia de recuperação continua). Usado nos testes.</summary>
    internal void CloseWithoutPrompt()
    {
        _closeConfirmed = true;
        Close();
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        // Fechar (✕, Alt+F4) não pergunta nada para as lousas da biblioteca: salva e fecha.
        if (_closeConfirmed || !_session.IsDirty || (IsLibraryBoard && SaveLibraryBoardNow()))
        {
            _autosaveTimer.Stop();
            _librarySaveTimer.Stop();
            return;
        }

        e.Cancel = true;
        if (await ConfirmUnsavedAsync())
        {
            _closeConfirmed = true;
            Close();
        }
    }
}
