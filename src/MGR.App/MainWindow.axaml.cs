using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Styling;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Recognition;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.SecondOpinion;
using MGR.Recognition.Shapes;

namespace MGR.App;

public partial class MainWindow : Window
{
    private CommandHistory _history = null!;
    private RecognitionCoordinator _recognition = null!;
    private readonly IReadOnlyList<ShapeTemplate> _defaultTemplates = DefaultTemplates.Create();
    private readonly string _profilePath;
    private readonly DateTimeOffset _sessionStart = DateTimeOffset.Now;
    private readonly string _settingsPath;
    private AppSettings _settings;
    private PreferencesPanel? _preferences;
    private HandwritingProfile _profile;
    private ISymbolClassifier _shapes;
    private HandwritingPanel? _profileWindow;

    public MainWindow()
        : this(BoardFileSession.DefaultRecoveryPath)
    {
    }

    /// <summary>
    /// Janela com caminhos próprios para a cópia de recuperação, o perfil de caligrafia, as preferências e a
    /// biblioteca (os testes usam arquivos temporários, para nunca mexer nos arquivos reais da pessoa; com
    /// preferências próprias, a biblioteca fica numa pasta ao lado delas).
    /// </summary>
    internal MainWindow(string recoveryPath, string? profilePath = null, string? settingsPath = null, string? libraryRoot = null, string? launchPath = null)
    {
        InitializeComponent();
        _session = new BoardFileSession(recoveryPath);
        _settingsPath = settingsPath ?? AppSettingsStore.DefaultPath;
        _settings = AppSettingsStore.Load(_settingsPath);
        if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime
            || _settings.Language != "auto")
        {
            InterfaceLanguage.Apply(this, _settings.Language);
        }
        // Com preferências próprias (testes), a lista de recentes também é própria.
        _recent = new RecentBoards(settingsPath is null ? RecentBoards.DefaultPath : Path.ChangeExtension(settingsPath, ".recent.json"));
        _profilePath = profilePath ?? HandwritingProfileStore.DefaultPath;
        _profile = LoadProfile(_profilePath);
        _shapes = CreateClassifier(_profile);
        UseDocument(new BoardDocument(), path: null);
        SetUpFiles();
        SetUpLibrary(libraryRoot ?? (settingsPath is null ? MGR.Core.Persistence.BoardLibrary.DefaultRoot : TestLibraryRoot(settingsPath)));
        SetUpAutoSave();
        SetUpItems();
        SetUpPen();
        SetUpCommands();
        SetUpTemplates();
        SetUpDiagrams();
        SetUpSubjects();
        SetUpContextMode();
        SetUpReplay();
        SetUpPlaces();
        SetUpCircuits();
        SetUpChemistry();
        SetUpPhysicsTool();
        SetUpToolGroups();
        SetUpFrames();
        ApplyAppearance();
        if (launchPath is null)
        {
            ReopenLastBoard();
        }
        else
        {
            _incomingBoards.Enqueue(launchPath);
            Opened += (_, _) => ProcessIncomingBoards();
        }

        AboutMenuItem.Click += (_, _) => ShowAbout();

        FreePenButton.Click += (_, _) => SelectTool(BoardTool.FreePen);
        ShapePenButton.Click += (_, _) => SelectTool(BoardTool.ShapePen);
        FormulaPenButton.Click += (_, _) => SelectTool(BoardTool.FormulaPen);
        EraserButton.Click += (_, _) => SelectTool(BoardTool.Eraser);
        LassoButton.Click += (_, _) => SelectTool(BoardTool.Lasso);
        SelectButton.Click += (_, _) => SelectTool(BoardTool.Select);
        HandButton.Click += (_, _) => SelectTool(BoardTool.Hand);
        LaserButton.Click += (_, _) => SelectTool(BoardTool.Laser);
        ShapesButton.Click += (_, _) => SelectTool(BoardTool.Shapes);
        HighlighterButton.Click += (_, _) => SelectTool(BoardTool.Highlighter);
        SolidsButton.Click += (_, _) => SelectTool(BoardTool.Solids);
        CircuitButton.Click += (_, _) => SelectTool(BoardTool.Circuit);
        ChemistryButton.Click += (_, _) => SelectTool(BoardTool.Chemistry);
        PhysicsButton.Click += (_, _) => SelectTool(BoardTool.Physics);
        UndoButton.Click += (_, _) => Undo();
        RedoButton.Click += (_, _) => Redo();
        ThemeButton.Click += (_, _) => ToggleTheme();
        ProfileButton.Click += (_, _) => OpenHandwritingProfile();
        PreferencesButton.Click += (_, _) => OpenPreferences();
        ZoomInButton.Click += (_, _) => Board.ZoomBy(1.25);
        ZoomOutButton.Click += (_, _) => Board.ZoomBy(0.8);
        ZoomResetButton.Click += (_, _) => Board.ResetZoom();
        ZoomFitButton.Click += (_, _) => Board.FitToContent();
        Board.ScaleChanged += (_, _) => ZoomText.Text = $"{Math.Round(Board.ViewScale * 100)}%";
        SetUpToast();
        SetUpOverlay();
        SetUpGuide();
        SetUpSearch();
        SetUpImport();
        Board.SymbolContextRequested += (_, e) => ShowSymbolMenu(e);
        Board.DoubtPanelRequested += (_, target) => ShowDoubtPanel(target);
        DoubtPopup.Closed += (_, _) =>
        {
            _openDoubt = null;
            DoubtPopup.Child = null;
        };
        Board.ShapeMissed += (_, _) =>
        {
            StatusText.Text = Text("Shape.Missed");
            ShowToast();
        };
        Board.ShapeContextRequested += (_, shape) =>
            new ContextMenu { ItemsSource = ShapeMenu(shape), Placement = PlacementMode.Pointer }.Open(Board);
        Board.ShapeAdded += (_, _) => AdvanceLesson(8);
        Board.SelectionMoved += (_, _) => AdvanceLesson(6);
        Board.ShapeAdded += (_, detail) => StatusText.Text = Format("Shape.Recognized", Text($"ShapeDetail.{detail}"));

        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);

        // Os atalhos (Enter, Ctrl+Z, P/F/E) funcionam desde a abertura, sem precisar clicar na lousa antes.
        Opened += (_, _) => Board.Focus();
        SelectTool(BoardTool.FormulaPen);
        UpdateCommands();
    }

    /// <summary>Troca o documento aberto: novo histórico, novo coordenador e lousa religada.</summary>
    private void UseDocument(BoardDocument document, string? path)
    {
        CloseDoubtPanel();
        _recognition?.Stop();
        _history = new CommandHistory(document);
        _recognition = new RecognitionCoordinator(_history, CreateRecognizer())
        {
            IdleDelay = TimeSpan.FromSeconds(_settings.ConvertAfterSeconds),
            AutoConvert = _settings.AutoConvert,
            ConvertWithDoubt = ShouldConvertWithDoubt,
        };
        _recognition.Converted += (_, expression) => GuideConverted(expression);
        _recognition.SuggestionsChanged += (_, _) =>
        {
            CloseStaleDoubtPanel();
            ExplainDoubtsOnce();
        };
        _recognition.StatusChanged += (_, message) =>
        {
            StatusText.Text = message;
            ShowToast();
        };
        _history.Changed += (_, _) => UpdateCommands();
        _lessons.Clear();
        _history.Changed += (_, _) => ForgetUndoneLessons();
        _history.Document.Changed += (_, _) => UpdateTitle();
        _history.Document.Changed += (_, _) => ScheduleLibrarySave();
        _history.Document.Changed += (_, _) => RunSearch(keepPosition: true);
        Board.Attach(_history, _recognition);
        _session.Opened(document, path);
        ResetAutoSave();
        UpdateCommands();
        UpdateTitle();
    }

    /// <summary>Pasta da biblioteca usada quando as preferências são de um teste: ao lado do arquivo delas.</summary>
    internal static string TestLibraryRoot(string settingsPath) => Path.ChangeExtension(settingsPath, null) + "-library";

    /// <summary>Histórico do documento aberto (exposto para os testes de interface).</summary>
    internal CommandHistory History => _history;

    internal RecognitionCoordinator Recognition => _recognition;

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        // Com um painel aberto por cima, as teclas são dele (a Esc que ele não usar fecha o painel).
        if (IsOverlayOpen)
        {
            return;
        }

        if (IsLibraryShortcut(e))
        {
            SetLibraryOpen(!_settings.LibraryOpen);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
        {
            OpenSearch();
            e.Handled = true;
            return;
        }

        // Na busca da biblioteca, na busca da lousa ou ao renomear, as letras são texto, não atalhos.
        if (e.Source is TextBox box && (Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(LibraryPanel, box)
            || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(SearchPanel, box)))
        {
            return;
        }

        if (e.Key == Key.Escape && CloseDoubtPanel())
        {
            e.Handled = true;
            return;
        }

        // Com a paleta aberta, as letras vão para a busca, não para as ferramentas.
        if (PalettePanel.IsVisible)
        {
            e.Handled = HandlePaletteKey(e);
            return;
        }

        if (_textEditor is not null)
        {
            return;
        }

        if (e.Key == Key.F11)
        {
            ToggleFullScreen();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && Board.IsReplaying)
        {
            Board.StopReplay();
            e.Handled = true;
            return;
        }

        // Esc sai da tela cheia quando não há outra coisa para fechar (apresentação, seleção).
        if (e.Key == Key.Escape && IsFullScreen && !Presenting && !Board.HasAnySelection)
        {
            ToggleFullScreen();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F5 || (e.Key == Key.Escape && Presenting))
        {
            SetPresenting(!Presenting);
            e.Handled = true;
            return;
        }

        if ((e.Key == Key.K && e.KeyModifiers.HasFlag(KeyModifiers.Control)) || e.Key == Key.F1)
        {
            OpenCommandPalette();
            e.Handled = true;
            return;
        }

        if (HandleFileShortcut(e) || HandleItemShortcut(e))
        {
            e.Handled = true;
            return;
        }

        if (HandleWidthKey(e))
        {
            e.Handled = true;
            return;
        }

        // Teclas das ferramentas, configuráveis nas Preferências (só a tecla, sem Ctrl, Alt ou Shift).
        if (e.KeyModifiers == KeyModifiers.None && ToolShortcuts.ToolFor(_settings.ToolKeys, e.Key) is BoardTool tool)
        {
            SelectTool(tool);
            e.Handled = true;
            return;
        }

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        switch (e.Key)
        {
            case Key.Z when ctrl && shift:
            case Key.Y when ctrl:
                Redo();
                break;
            case Key.Z when ctrl:
                Undo();
                break;
            case Key.Enter when e.Source is not Button:
                _recognition.ConvertNow();
                break;
            case Key.OemComma when ctrl:
                OpenPreferences();
                break;
            case Key.D0 or Key.NumPad0 when ctrl:
                Board.ResetZoom();
                break;
            case Key.OemPlus or Key.Add when ctrl:
                Board.ZoomBy(1.25);
                break;
            case Key.OemMinus or Key.Subtract when ctrl:
                Board.ZoomBy(0.8);
                break;
            case Key.D1 when shift:
                Board.FitToContent();
                break;
            // Setas movem a lousa (com Shift, mais longe).
            case Key.Left or Key.Right or Key.Up or Key.Down when !ctrl:
                double step = shift ? 400 : 100;
                Board.PanBy(e.Key switch
                {
                    Key.Left => new Vector(step, 0),
                    Key.Right => new Vector(-step, 0),
                    Key.Up => new Vector(0, step),
                    _ => new Vector(0, -step),
                });
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void SelectTool(BoardTool tool)
    {
        CloseDoubtPanel();
        Board.Tool = tool;
        FreePenButton.IsChecked = tool == BoardTool.FreePen;
        ShapePenButton.IsChecked = tool == BoardTool.ShapePen;
        FormulaPenButton.IsChecked = tool == BoardTool.FormulaPen;
        EraserButton.IsChecked = tool == BoardTool.Eraser;
        LassoButton.IsChecked = tool == BoardTool.Lasso;
        SelectButton.IsChecked = tool == BoardTool.Select;
        HandButton.IsChecked = tool == BoardTool.Hand;
        LaserButton.IsChecked = tool == BoardTool.Laser;
        ShapesButton.IsChecked = tool == BoardTool.Shapes;
        HighlighterButton.IsChecked = tool == BoardTool.Highlighter;
        SolidsButton.IsChecked = tool == BoardTool.Solids;
        CircuitButton.IsChecked = tool == BoardTool.Circuit;
        ChemistryButton.IsChecked = tool == BoardTool.Chemistry;
        PhysicsButton.IsChecked = tool == BoardTool.Physics;
        TextButton.IsChecked = tool == BoardTool.Text;
        TypedFormulaButton.IsChecked = tool == BoardTool.TypedFormula;
        UpdateToolGroups(tool);
        UpdatePenPanel(tool);
        if (!CommitTextEditing())
        {
            CancelTextEditing();
        }
        if (!tool.IsSelecting())
        {
            Board.ClearSelection();
        }
        Board.Focus();
    }

    private void Undo()
    {
        if (_history.Undo())
        {
            GuideUndo();
            Board.StopConversion();
            _recognition.OnHistoryNavigated();
            Board.PruneLayouts();
        }
    }

    private void Redo()
    {
        if (_history.Redo())
        {
            Board.StopConversion();
            _recognition.OnHistoryNavigated();
            Board.PruneLayouts();
        }
    }

    private void UpdateCommands()
    {
        UndoButton.IsEnabled = _history.CanUndo;
        RedoButton.IsEnabled = _history.CanRedo;
    }

    /// <summary>
    /// Classificador de símbolos: o modelo neural com os exemplos pessoais; se o modelo não carregar,
    /// o $Q com os exemplos padrão e os pessoais.
    /// </summary>
    private ISymbolClassifier CreateClassifier(HandwritingProfile profile)
    {
        // Com "Usar Minha caligrafia" desligado, só o modelo (ou os exemplos padrão do $Q).
        HandwritingProfile used = _settings.UsePersonalProfile ? profile : HandwritingProfile.Empty;
        ISymbolClassifier classifier = (ISymbolClassifier?)NeuralShapeClassifier.CreateDefault()?.WithProfile(used) ?? used.CreateRecognizer(_defaultTemplates);
        return _settings.ExperimentalRecognition && !used.Samples.IsEmpty
            ? new TrajectoryClassifier(classifier, used, _sessionStart)
            : classifier;
    }

    /// <summary>Reconhecedor com o que a pessoa ensinou além do desenho: tamanho de maiúscula e agrupamento.</summary>
    private ExpressionRecognizer CreateRecognizer() => new(_shapes, _settings.UsePersonalProfile
        ? _settings.RecognitionOptions with { UppercaseThresholds = CaseSizes.Thresholds(_profile.Cases), PersonalPairs = _profile.Pairs }
        : _settings.RecognitionOptions,
        _settings.UseSecondOpinion ? SecondOpinionReaders.Default : [],
        SecondOpinionReaders.For(_settings.Engine),
        SecondOpinionReaders.JuryFor(_settings.Engine));

    /// <summary>Abre "Minha caligrafia"; opcionalmente já com um símbolo e um desenho para ensinar.</summary>
    internal HandwritingPanel OpenHandwritingProfile(string? shapeClass = null, IReadOnlyList<IReadOnlyList<MGR.Core.Geometry.InkPoint>>? strokes = null)
    {
        // Um painel só: duas cópias do perfil abertas ao mesmo tempo apagariam os exemplos uma da outra.
        if (_profileWindow is { } open)
        {
            open.Teach(shapeClass, strokes);
            return open;
        }

        var panel = new HandwritingPanel(_profile, _profilePath, _defaultTemplates, shapeClass, strokes);
        panel.ProfileChanged += (_, profile) => UseProfile(profile);
        panel.Closed += (_, _) =>
        {
            _profileWindow = null;
            HideOverlay(panel);
        };
        _profileWindow = panel;
        ShowOverlay(panel, panel.Close);
        return panel;
    }

    private void ShowSymbolMenu(SymbolContextEventArgs e)
    {
        List<MenuItem> items = BuildSymbolMenu(e);
        if (items.Count == 0)
        {
            return;
        }

        var menu = new ContextMenu { ItemsSource = items, Placement = PlacementMode.Pointer };
        menu.Open(Board);
    }

    /// <summary>Itens do clique direito: corrigir leitura, agrupamento, restaurar ou ensinar.</summary>
    internal List<MenuItem> BuildSymbolMenu(SymbolContextEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var items = new List<MenuItem>();
        BoardDocument document = _history.Document;

        if (e.Suggestion is { } suggestion)
        {
            items.Add(Item(Format("Menu.AcceptSuggestion", MGR.Rendering.ReadableText.Format(suggestion.Root)), () => _recognition.AcceptSuggestion(suggestion)));
            items.Add(Item(Text("Menu.KeepInk"), () => _recognition.KeepSuggestionAsInk(suggestion)));
        }
        else if (e.Symbol is { } symbol)
        {
            // Dúvida: "está certo" vem antes de tudo, para tirar o sublinhado.
            items.AddRange(DoubtMenuItems(symbol));
            if (OnLesson(4) && items.Count == 0)
            {
                items.Add(Item(Format("Doubt.Correct", symbol.Text), () => AdvanceLesson(4)));
            }

            IReadOnlyList<IReadOnlyList<MGR.Core.Geometry.InkPoint>> ink =
                [.. symbol.Strokes.Select(document.FindStroke).OfType<MGR.Core.Ink.Stroke>().Select(s => (IReadOnlyList<MGR.Core.Geometry.InkPoint>)s.Points)];

            // A outra caixa vem sempre em primeiro lugar, mesmo fora das hipóteses do motor.
            // A multiplicação continua disponível separadamente para a variável x.
            string opposite = symbol.Text is [char c] && char.IsLetter(c)
                ? (char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)).ToString()
                : symbol.Text;
            IEnumerable<string> readings = ink.Count == 0 ? [] : _shapes.ClassifyBatch([ink])[0]
                .Where(c => !c.IsJunk)
                .SelectMany(c => c.HasProbability ? [c.ShapeClass] : ShapeMeanings.For(c.ShapeClass))
                .Prepend(symbol.Text switch { "x" => "×", "×" => "x", _ => symbol.Text })
                .Prepend(opposite)
                .Where(m => m != symbol.Text && m != "—")
                .Distinct(StringComparer.Ordinal)
                .Take(5);
            foreach (string reading in readings)
            {
                string key = reading != opposite ? "Menu.ReadAs"
                    : char.IsUpper(reading[0]) ? "Menu.ToUppercase" : "Menu.ToLowercase";
                items.Add(Item(Format(key, reading), () => ChooseReading([symbol], reading)));
                if (SimilarTo(symbol, reading) is { Count: > 0 } similar)
                {
                    items.Add(Item(Format("Menu.ReadAllAs", reading, similar.Count + 1), () => ChooseReading([symbol, .. similar], reading)));
                }
            }

            // Só símbolos que existem em "Minha caligrafia" (o ponto da multiplicação é reconhecido pela forma).
            if (HandwritingPanel.RepertoireEntryFor(symbol.Text) is not null)
            {
                items.Add(Item(Text("Menu.Teach"), () => OpenHandwritingProfile(symbol.Text, ink)));
            }

            if (symbol.Strokes.Count >= 2)
            {
                items.Add(Item(Text("Menu.SplitStrokes"), () => CorrectGrouping(DocumentCommands.Regroup(document, symbol.Strokes.Select(id => new[] { id })), symbol.Expression, symbol.Strokes)));
            }

            if (symbol.NextStrokes is { } next)
            {
                items.Add(Item(Text("Menu.MergeNext"), () => CorrectGrouping(DocumentCommands.MergeStrokes(document, [.. symbol.Strokes, .. next]), symbol.Expression, [.. symbol.Strokes, .. next])));
            }

            // Um traço que foi parar no símbolo errado volta para o vizinho mais próximo dele.
            if (symbol.Strokes.Count >= 2 && symbol.NextStrokes is { Count: > 0 } following)
            {
                items.Add(Item(Text("Menu.MoveStrokeToNext"), () => CorrectGrouping(DocumentCommands.MoveStrokeToNeighbor(document, symbol.Strokes, following), symbol.Expression, [.. symbol.Strokes, .. following])));
            }

            if (symbol.Strokes.Count >= 2 && symbol.PreviousStrokes is { Count: > 0 } preceding)
            {
                items.Add(Item(Text("Menu.MoveStrokeToPrevious"), () => CorrectGrouping(DocumentCommands.MoveStrokeToNeighbor(document, symbol.Strokes, preceding), symbol.Expression, [.. symbol.Strokes, .. preceding])));
            }

            items.Add(Item(Text("Menu.FrameExpression"), () => FrameExpression(symbol.Expression)));
            items.Add(Item(Text("Menu.RestoreInk"), () => _history.Execute(DocumentCommands.RestoreInk(document, symbol.Expression.Id))));
        }

        return items;
    }

    /// <summary>Passa a reconhecer com este perfil (exemplos ensinados ou vindos de correções).</summary>
    private void UseProfile(HandwritingProfile profile)
    {
        _profile = profile;
        _shapes = CreateClassifier(profile);
        _recognition.UseRecognizer(CreateRecognizer());
    }

    private readonly Avalonia.Threading.DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4.5) };

    /// <summary>
    /// Avisos (conversões, arquivos, erros) aparecem num cartão no canto e somem sozinhos, em vez de
    /// ocupar uma barra de status fixa.
    /// </summary>
    private void SetUpToast()
    {
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            StatusToast.IsVisible = false;
        };
        StatusText.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty)
            {
                ShowToast();
            }
        };
        Opened += (_, _) => ShowToast();
    }

    private void ShowToast()
    {
        StatusToast.IsVisible = !string.IsNullOrWhiteSpace(StatusText.Text);
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    /// <summary>Preferências em uso (exposto para os testes de interface).</summary>
    internal AppSettings Settings => _settings;

    /// <summary>Abre as preferências por cima da lousa (um painel só); cada mudança vale na hora e é salva.</summary>
    internal PreferencesPanel OpenPreferences()
    {
        if (LibraryPanel.IsVisible)
        {
            AdvanceLesson(9);
        }

        if (_preferences is { } open)
        {
            return open;
        }

        var panel = new PreferencesPanel(_settings);
        panel.SettingsChanged += (_, settings) => UpdateSettings(settings, fromPreferences: true);
        panel.Closed += (_, _) =>
        {
            _preferences = null;
            HideOverlay(panel);
        };
        _preferences = panel;
        ShowOverlay(panel, panel.Close);
        return panel;
    }

    /// <summary>Salva e aplica as preferências: tema, letras, caneta, reconhecimento e tempo de conversão.</summary>
    internal void UpdateSettings(AppSettings settings, bool fromPreferences = false)
    {
        AppSettings previous = _settings;
        _settings = settings.Sanitized();
        try
        {
            AppSettingsStore.Save(_settings, _settingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sem conseguir gravar, as preferências valem só nesta sessão; a pessoa precisa saber.
            StatusText.Text = Text("Prefs.SaveFailed");
            ShowToast();
        }

        if (previous.Language != _settings.Language)
        {
            InterfaceLanguage.Apply(this, _settings.Language);
            SubjectFlyout.Items.Clear();
            SetUpContextMode();
            UpdateTitle();
            UpdateRecentMenu();
            RefreshLibrary();
            StatusText.Text = Text("Language.Restart");
            ShowToast();
        }

        if (LessonCard.IsVisible && _settings.TutorialStep is >= 3 and < GuideComplete &&
            (previous.Language != _settings.Language || previous.ToolKeys != _settings.ToolKeys))
        {
            UpdateLessonText(_settings.TutorialStep);
        }

        ApplyAppearance();
        _recognition.IdleDelay = TimeSpan.FromSeconds(_settings.ConvertAfterSeconds);
        _recognition.AutoConvert = _settings.AutoConvert;
        _recognition.ConvertWithDoubt = ShouldConvertWithDoubt;
        if (previous.UsePersonalProfile != _settings.UsePersonalProfile || previous.Conversion != _settings.Conversion
            || previous.Subject != _settings.Subject || previous.UseSecondOpinion != _settings.UseSecondOpinion
            || previous.Engine != _settings.Engine || previous.ExperimentalRecognition != _settings.ExperimentalRecognition)
        {
            UseProfile(_profile);
        }

        UpdateContextButton();

        if (!fromPreferences)
        {
            _preferences?.ShowSettings(_settings);
        }
    }

    /// <summary>Tema, estilo da transcrição e estilo das letras das preferências.</summary>
    private void ApplyAppearance()
    {
        Application.Current!.RequestedThemeVariant = _settings.Theme switch
        {
            ThemeMode.Light => ThemeVariant.Light,
            ThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
        Board.Animation = _settings.Animation;
        Board.AnimationSpeed = _settings.AnimationSpeed;
        Board.UseTranscription(_settings.Look);
        Board.BackgroundPattern = _settings.Background;
        Board.WheelAction = _settings.WheelAction;
        Board.InkLook = _settings.InkLook;
        Board.Stabilizer = _settings.Stabilizer;
        Board.InkCurve = _settings.InkCurve;
        Board.SnapToGuides = _settings.SnapToGuides;
        Board.Paper = _settings.Paper;
        Board.PatternSize = _settings.PatternSize;
        Board.WheelSpeed = _settings.WheelSpeed;
        Board.DiagramSize = _settings.DiagramSize;
        ApplyHudSize(_settings.HudSize);
        UpdateBackgroundMenu();
        UpdateToolTips();
    }

    /// <summary>Perfil em uso (exposto para os testes de interface).</summary>
    internal HandwritingProfile Profile => _profile;

    private static MenuItem Item(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private static string Text(string key) => Application.Current?.FindResource(key) as string ?? key;

    /// <summary>Tecla da ferramenta para mostrar ("F"); vazio se ela não tem atalho.</summary>
    internal string KeyLabel(BoardTool tool) =>
        ToolShortcuts.Label(_settings.ToolKeys.TryGetValue(tool, out Key key) ? key : Key.None);

    /// <summary>" (F)" para pôr depois do nome da ferramenta; vazio se ela não tem atalho.</summary>
    private string KeyHint(BoardTool tool) => KeyLabel(tool) is { Length: > 0 } label ? $" ({label})" : "";

    /// <summary>Dicas dos botões das ferramentas, com a tecla atual de cada uma.</summary>
    private void UpdateToolTips()
    {
        (Control Button, BoardTool Tool, string Resource)[] buttons =
        [
            (SelectButton, BoardTool.Select, "Tool.Select"), (HandButton, BoardTool.Hand, "Tool.Hand"), (LaserButton, BoardTool.Laser, "Tool.Laser"), (LassoButton, BoardTool.Lasso, "Tool.Lasso"),
            (FormulaPenButton, BoardTool.FormulaPen, "Tool.FormulaPen"), (FreePenButton, BoardTool.FreePen, "Tool.FreePen"), (ShapePenButton, BoardTool.ShapePen, "Tool.ShapePen"),
            (HighlighterButton, BoardTool.Highlighter, "Tool.Highlighter"), (ShapesButton, BoardTool.Shapes, "Tool.Shapes"),
            (SolidsButton, BoardTool.Solids, "Tool.Solids"), (CircuitButton, BoardTool.Circuit, "Tool.Circuit"), (ChemistryButton, BoardTool.Chemistry, "Tool.Chemistry"), (PhysicsButton, BoardTool.Physics, "Tool.Physics"), (EraserButton, BoardTool.Eraser, "Tool.Eraser"),
            (TypedFormulaButton, BoardTool.TypedFormula, "Tool.TypedFormula"), (TextButton, BoardTool.Text, "Tool.Text"),
        ];
        foreach ((Control button, BoardTool tool, string resource) in buttons)
        {
            ToolTip.SetTip(button, Text(resource) + KeyHint(tool));
        }

        UpdateGroupToolTips();
    }

    /// <summary>Aviso que manda selecionar com o laço, citando a tecla atual dele.</summary>
    private string LassoMessage(string key) => string.Format(CultureInfo.CurrentCulture, Text(key), KeyHint(BoardTool.Lasso));

    private static string Format(string key, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture, Text(key), args);

    private static HandwritingProfile LoadProfile(string path)
    {
        try
        {
            return HandwritingProfileStore.Load(path);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            // Um perfil ilegível (corrompido ou de uma versão mais nova) não pode impedir o uso da lousa, e
            // também não pode ser perdido: guarda uma cópia antes que um exemplo novo grave por cima dele.
            try
            {
                File.Copy(path, $"{path}.ilegivel-{DateTime.Now:yyyyMMdd-HHmmss}", overwrite: false);
            }
            catch (Exception copyError) when (copyError is IOException or UnauthorizedAccessException)
            {
                // Sem conseguir copiar, o arquivo original continua no lugar até o próximo exemplo salvo.
            }

            return HandwritingProfile.Empty;
        }
    }

    private void ToggleTheme()
    {
        UpdateSettings(_settings with { Theme = ActualThemeVariant == ThemeVariant.Dark ? ThemeMode.Light : ThemeMode.Dark });
        Board.InvalidateVisual();
    }
}
