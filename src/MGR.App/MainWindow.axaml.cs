using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Styling;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Recognition;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.App;

public partial class MainWindow : Window
{
    private CommandHistory _history = null!;
    private RecognitionCoordinator _recognition = null!;
    private readonly IReadOnlyList<ShapeTemplate> _defaultTemplates = DefaultTemplates.Create();
    private readonly string _profilePath;
    private HandwritingProfile _profile;
    private ISymbolClassifier _shapes;
    private HandwritingWindow? _profileWindow;

    public MainWindow()
        : this(BoardFileSession.DefaultRecoveryPath)
    {
    }

    /// <summary>
    /// Janela com caminhos próprios para a cópia de recuperação e o perfil de caligrafia (os testes usam
    /// arquivos temporários, para nunca mexer no perfil real da pessoa).
    /// </summary>
    internal MainWindow(string recoveryPath, string? profilePath = null)
    {
        InitializeComponent();
        _session = new BoardFileSession(recoveryPath);
        _profilePath = profilePath ?? HandwritingProfileStore.DefaultPath;
        _profile = LoadProfile(_profilePath);
        _shapes = CreateClassifier(_profile);
        UseDocument(new BoardDocument(), path: null);
        SetUpFiles();
        SetUpItems();
        SetUpPen();

        FreePenButton.Click += (_, _) => SelectTool(BoardTool.FreePen);
        FormulaPenButton.Click += (_, _) => SelectTool(BoardTool.FormulaPen);
        EraserButton.Click += (_, _) => SelectTool(BoardTool.Eraser);
        LassoButton.Click += (_, _) => SelectTool(BoardTool.Lasso);
        ShapesButton.Click += (_, _) => SelectTool(BoardTool.Shapes);
        UndoButton.Click += (_, _) => Undo();
        RedoButton.Click += (_, _) => Redo();
        ConvertButton.Click += (_, _) => _recognition.ConvertNow();
        ThemeButton.Click += (_, _) => ToggleTheme();
        ProfileButton.Click += (_, _) => OpenHandwritingProfile();
        Board.SymbolContextRequested += (_, e) => ShowSymbolMenu(e);

        AddHandler(KeyDownEvent, OnShortcut, RoutingStrategies.Tunnel);

        // Os atalhos (Enter, Ctrl+Z, P/F/E) funcionam desde a abertura, sem precisar clicar na lousa antes.
        Opened += (_, _) => Board.Focus();
        SelectTool(BoardTool.FormulaPen);
        UpdateCommands();
    }

    /// <summary>Troca o documento aberto: novo histórico, novo coordenador e lousa religada.</summary>
    private void UseDocument(BoardDocument document, string? path)
    {
        _recognition?.Stop();
        _history = new CommandHistory(document);
        _recognition = new RecognitionCoordinator(_history, new ExpressionRecognizer(_shapes));
        _recognition.StatusChanged += (_, message) => StatusText.Text = message;
        _history.Changed += (_, _) => UpdateCommands();
        _history.Document.Changed += (_, _) => UpdateTitle();
        Board.Attach(_history, _recognition);
        _session.Opened(document, path);
        UpdateCommands();
        UpdateTitle();
    }

    /// <summary>Histórico do documento aberto (exposto para os testes de interface).</summary>
    internal CommandHistory History => _history;

    internal RecognitionCoordinator Recognition => _recognition;

    private void OnShortcut(object? sender, KeyEventArgs e)
    {
        if (_textEditor is not null)
        {
            return;
        }

        if (HandleFileShortcut(e) || HandleItemShortcut(e))
        {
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
            case Key.P when !ctrl:
                SelectTool(BoardTool.FreePen);
                break;
            case Key.F when !ctrl:
                SelectTool(BoardTool.FormulaPen);
                break;
            case Key.E when !ctrl:
                SelectTool(BoardTool.Eraser);
                break;
            case Key.L when !ctrl:
                SelectTool(BoardTool.Lasso);
                break;
            case Key.G when !ctrl:
                SelectTool(BoardTool.Shapes);
                break;
            case Key.Enter:
                _recognition.ConvertNow();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void SelectTool(BoardTool tool)
    {
        Board.Tool = tool;
        FreePenButton.IsChecked = tool == BoardTool.FreePen;
        FormulaPenButton.IsChecked = tool == BoardTool.FormulaPen;
        EraserButton.IsChecked = tool == BoardTool.Eraser;
        LassoButton.IsChecked = tool == BoardTool.Lasso;
        ShapesButton.IsChecked = tool == BoardTool.Shapes;
        TextButton.IsChecked = tool == BoardTool.Text;
        CommitTextEditing();
        if (tool != BoardTool.Lasso)
        {
            Board.ClearSelection();
        }
        Board.Focus();
    }

    private void Undo()
    {
        if (_history.Undo())
        {
            _recognition.OnHistoryNavigated();
            Board.PruneLayouts();
        }
    }

    private void Redo()
    {
        if (_history.Redo())
        {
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
    /// Leitura vizinha que o modelo não separa: "x" e "×", e a outra caixa de uma letra (a caixa vem do
    /// tamanho, que pode enganar).
    /// </summary>
    private static string OtherCase(string text) => text switch
    {
        "x" => "×",
        "×" => "x",
        [char c] when char.IsLetter(c) => (char.IsUpper(c) ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)).ToString(),
        _ => text,
    };

    /// <summary>
    /// Classificador de símbolos: o modelo neural com os exemplos pessoais; se o modelo não carregar,
    /// o $Q com os exemplos padrão e os pessoais.
    /// </summary>
    private ISymbolClassifier CreateClassifier(HandwritingProfile profile) =>
        (ISymbolClassifier?)NeuralShapeClassifier.CreateDefault()?.WithProfile(profile) ?? profile.CreateRecognizer(_defaultTemplates);

    /// <summary>Abre "Minha caligrafia"; opcionalmente já com um símbolo e um desenho para ensinar.</summary>
    internal void OpenHandwritingProfile(string? shapeClass = null, IReadOnlyList<IReadOnlyList<MGR.Core.Geometry.InkPoint>>? strokes = null)
    {
        // Uma janela só: duas cópias do perfil abertas ao mesmo tempo apagariam os exemplos uma da outra.
        if (_profileWindow is { } open)
        {
            open.Teach(shapeClass, strokes);
            open.Activate();
            return;
        }

        var window = new HandwritingWindow(_profile, _profilePath, _defaultTemplates, shapeClass, strokes);
        window.ProfileChanged += (_, profile) => UseProfile(profile);
        window.Closed += (_, _) => _profileWindow = null;
        _profileWindow = window;
        window.Show(this);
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
            MGR.Core.Geometry.Bounds area = symbol.Expression.InkBounds;
            IReadOnlyList<IReadOnlyList<MGR.Core.Geometry.InkPoint>> ink =
                [.. symbol.Strokes.Select(document.FindStroke).OfType<MGR.Core.Ink.Stroke>().Select(s => (IReadOnlyList<MGR.Core.Geometry.InkPoint>)s.Points)];

            IEnumerable<string> readings = ink.Count == 0 ? [] : _shapes.ClassifyBatch([ink])[0]
                .Where(c => !c.IsJunk)
                .SelectMany(c => c.HasProbability ? [c.ShapeClass] : ShapeMeanings.For(c.ShapeClass))
                .Prepend(OtherCase(symbol.Text))
                .Where(m => m != symbol.Text && m != "—")
                .Distinct()
                .Take(5);
            foreach (string reading in readings)
            {
                items.Add(Item(Format("Menu.ReadAs", reading), () =>
                {
                    Correct(DocumentCommands.ChooseReading(document, symbol.Strokes, reading), area);
                    LearnFromCorrection(reading, ink);
                }));
            }

            if (symbol.Strokes.Count >= 2)
            {
                items.Add(Item(Text("Menu.SplitStrokes"), () => Correct(DocumentCommands.Regroup(document, symbol.Strokes.Select(id => new[] { id })), area)));
            }

            if (symbol.NextStrokes is { } next)
            {
                items.Add(Item(Text("Menu.MergeNext"), () => Correct(DocumentCommands.MergeStrokes(document, [.. symbol.Strokes, .. next]), area)));
            }

            // Um traço que foi parar no símbolo errado volta para o vizinho mais próximo dele.
            if (symbol.Strokes.Count >= 2 && symbol.NextStrokes is { Count: > 0 } following)
            {
                items.Add(Item(Text("Menu.MoveStrokeToNext"), () => Correct(DocumentCommands.MoveStrokeToNeighbor(document, symbol.Strokes, following), area)));
            }

            if (symbol.Strokes.Count >= 2 && symbol.PreviousStrokes is { Count: > 0 } preceding)
            {
                items.Add(Item(Text("Menu.MoveStrokeToPrevious"), () => Correct(DocumentCommands.MoveStrokeToNeighbor(document, symbol.Strokes, preceding), area)));
            }

            items.Add(Item(Text("Menu.RestoreInk"), () => _history.Execute(DocumentCommands.RestoreInk(document, symbol.Expression.Id))));
            // Só símbolos que existem em "Minha caligrafia" (o ponto da multiplicação é reconhecido pela forma).
            if (HandwritingWindow.RepertoireEntryFor(symbol.Text) is not null)
            {
                items.Add(Item(Text("Menu.Teach"), () => OpenHandwritingProfile(symbol.Text, ink)));
            }
        }

        return items;
    }

    /// <summary>
    /// A correção de leitura vira um exemplo pessoal do símbolo escolhido: o reconhecimento aprende na
    /// hora, e o desenho fica guardado no computador como dado anotado. Só para símbolos que existem em
    /// "Minha caligrafia" e cuja leitura é a do próprio exemplo (o "×" é desenhado como "x" e não entra).
    /// </summary>
    private void LearnFromCorrection(string reading, IReadOnlyList<IReadOnlyList<MGR.Core.Geometry.InkPoint>> ink)
    {
        if (ink.Count == 0 || HandwritingWindow.RepertoireEntryFor(reading) is not { } entry
            || NeuralShapeClassifier.LabelOf(entry) != reading)
        {
            return;
        }

        HandwritingProfile profile = _profile.AddCorrection(entry, ink);
        try
        {
            HandwritingProfileStore.Save(profile, _profilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Sem conseguir gravar, o exemplo vale só nesta sessão; a correção na lousa já foi feita.
        }

        UseProfile(profile);
        _profileWindow?.UseProfile(profile);
    }

    /// <summary>Passa a reconhecer com este perfil (exemplos ensinados ou vindos de correções).</summary>
    private void UseProfile(HandwritingProfile profile)
    {
        _profile = profile;
        _shapes = CreateClassifier(profile);
        _recognition.UseRecognizer(new ExpressionRecognizer(_shapes));
    }

    /// <summary>Perfil em uso (exposto para os testes de interface).</summary>
    internal HandwritingProfile Profile => _profile;

    private void Correct(DocumentCommand command, MGR.Core.Geometry.Bounds area)
    {
        _history.Execute(command);
        Board.PruneLayouts();
        _recognition.Reanalyze(area);
    }

    private static MenuItem Item(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private static string Text(string key) => Application.Current?.FindResource(key) as string ?? key;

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
            // Um perfil ilegível não pode impedir o uso da lousa; os exemplos padrão continuam valendo.
            return HandwritingProfile.Empty;
        }
    }

    private void ToggleTheme()
    {
        Application app = Application.Current!;
        app.RequestedThemeVariant = ActualThemeVariant == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
        Board.InvalidateVisual();
    }
}
