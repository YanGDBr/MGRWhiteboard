using System.Collections.Immutable;
using System.Globalization;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Recognition.SecondOpinion;
using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App;

/// <summary>
/// Preferências: aparência (tema, estilo da transcrição e estilo das letras, com prévias), lousa,
/// teclas das ferramentas e reconhecimento (modo de conversão, tempo até converter, uso do perfil e
/// aprendizado pelas correções). Cada mudança vale na hora.
/// </summary>
public partial class PreferencesPanel : UserControl
{
    private static readonly ThemeMode[] Themes = [ThemeMode.System, ThemeMode.Light, ThemeMode.Dark];
    /// <summary>
    /// Opções da transcrição na ordem da lista: as canetas da escrita à mão, as fontes manuscritas (com a caneta
    /// dos traços que a fonte não desenha) e as fontes da tipográfica.
    /// </summary>
    internal static readonly (string Key, TranscriptionStyle Style, HandwritingPen Pen, HandwritingFont Hand, TypesetFont Font)[] Transcriptions =
    [
        ("Neat", TranscriptionStyle.Handwriting, HandwritingPen.Neat, HandwritingFont.None, TypesetFont.Stix),
        ("Fine", TranscriptionStyle.Handwriting, HandwritingPen.Fine, HandwritingFont.None, TypesetFont.Stix),
        ("Marker", TranscriptionStyle.Handwriting, HandwritingPen.Marker, HandwritingFont.None, TypesetFont.Stix),
        ("Quick", TranscriptionStyle.Handwriting, HandwritingPen.Quick, HandwritingFont.None, TypesetFont.Stix),
        Hand(HandwritingFont.Caveat),
        Hand(HandwritingFont.Kalam),
        Hand(HandwritingFont.PatrickHand),
        Hand(HandwritingFont.ArchitectsDaughter),
        Hand(HandwritingFont.GochiHand),
        Hand(HandwritingFont.ShadowsIntoLight),
        Hand(HandwritingFont.IndieFlower),
        Hand(HandwritingFont.Handlee),
        Hand(HandwritingFont.ReenieBeanie),
        Hand(HandwritingFont.CoveredByYourGrace),
        Hand(HandwritingFont.Mynerve),
        Hand(HandwritingFont.PlaypenSans),
        ("Stix", TranscriptionStyle.Typeset, HandwritingPen.Neat, HandwritingFont.None, TypesetFont.Stix),
        ("LatinModern", TranscriptionStyle.Typeset, HandwritingPen.Neat, HandwritingFont.None, TypesetFont.LatinModern),
        ("Cambria", TranscriptionStyle.Typeset, HandwritingPen.Neat, HandwritingFont.None, TypesetFont.Cambria),
        ("Fira", TranscriptionStyle.Typeset, HandwritingPen.Neat, HandwritingFont.None, TypesetFont.FiraMath),
    ];
    private static readonly WheelAction[] WheelActions = [WheelAction.Scroll, WheelAction.Zoom];
    private static readonly MGR.Rendering.Ink.InkLook[] InkLooks = Enum.GetValues<MGR.Rendering.Ink.InkLook>();
    internal static readonly MGR.Rendering.Ink.InkCurve[] Curves = Enum.GetValues<MGR.Rendering.Ink.InkCurve>();
    private static readonly PaperColor[] Papers = Enum.GetValues<PaperColor>();
    internal static readonly MGR.Recognition.SecondOpinion.RecognitionEngine[] Engines = Enum.GetValues<MGR.Recognition.SecondOpinion.RecognitionEngine>();

    private static RecognitionEngine AvailableEngine(RecognitionEngine engine) =>
        SecondOpinionReaders.IsAvailable(engine) ? engine : RecognitionEngine.App;
    private static readonly PatternSize[] PatternSizes = Enum.GetValues<PatternSize>();
    private static readonly WheelSpeed[] WheelSpeeds = Enum.GetValues<WheelSpeed>();
    private static readonly HudSize[] HudSizes = Enum.GetValues<HudSize>();

    internal static readonly BoardBackground[] Backgrounds =
        [BoardBackground.Dots, BoardBackground.Grid, BoardBackground.Lined, BoardBackground.Graph, BoardBackground.Plain];
    private static readonly GlyphStyle[] LetterStyles = [GlyphStyle.Italic, GlyphStyle.Upright, GlyphStyle.Script, GlyphStyle.Fraktur, GlyphStyle.SansSerif];
    private static readonly ConversionMode[] Conversions = [ConversionMode.Direct, ConversionMode.AskWhenUnsure];

    private readonly Dictionary<BoardTool, Button> _shortcutButtons = [];
    private readonly List<InkPreview> _inkTilePreviews = [];
    private AppSettings _settings;
    private bool _loading;

    // Ferramenta esperando a tecla nova (depois do clique no botão do atalho dela).
    private BoardTool? _capturing;

    // Necessário para o designer visual do Avalonia.
    public PreferencesPanel()
        : this(AppSettings.Default)
    {
    }

    public PreferencesPanel(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

        BuildSections();
        PopulateChoices();
        ShowSettings(settings);

        LanguageBox.SelectionChanged += (_, _) =>
        {
            if (!_loading && LanguageBox.SelectedIndex >= 0)
            {
                Change(s => s with { Language = InterfaceLanguage.Codes[LanguageBox.SelectedIndex] });
                LanguageHint.IsVisible = true;
                _loading = true;
                BuildSectionItems();
                PopulateChoices();
                ShowSettings(_settings);
            }
        };
        NotationBox.SelectionChanged += (_, _) => Change(s => s with { Notation = (MathNotation)Math.Max(0, NotationBox.SelectedIndex) });
        AnimationBox.SelectionChanged += (_, _) =>
        {
            if (!_loading && AnimationBox.SelectedIndex >= 0)
            {
                Change(s => s with { Animation = (ConversionAnimation)AnimationBox.SelectedIndex });
                MotionExample.Play(_settings);
            }
        };
        AnimationSpeedBox.SelectionChanged += (_, _) =>
        {
            if (!_loading && AnimationSpeedBox.SelectedIndex >= 0)
            {
                Change(s => s with { AnimationSpeed = WheelSpeeds[AnimationSpeedBox.SelectedIndex] });
                MotionExample.Play(_settings);
            }
        };
        RepeatAnimation.Click += (_, _) => MotionExample.Play(_settings);
        ThemeBox.SelectionChanged += (_, _) => Change(s => s with { Theme = Themes[Math.Max(0, ThemeBox.SelectedIndex)] });
        TranscriptionBox.SelectionChanged += (_, _) => Change(s => WithTranscription(s, Transcriptions[Math.Max(0, TranscriptionBox.SelectedIndex)]));
        ResetShortcutsButton.Click += (_, _) =>
        {
            _capturing = null;
            ShowShortcutMessage(Text("Prefs.Shortcuts.WasReset"));
            Change(s => s with { ToolKeys = ToolShortcuts.Default });
        };
        AddHandler(KeyDownEvent, OnShortcutKey, RoutingStrategies.Tunnel);
        CloseButton.Click += (_, _) => Close();
        BackgroundBox.SelectionChanged += (_, _) => Change(s => s with { Background = Backgrounds[Math.Max(0, BackgroundBox.SelectedIndex)] });
        WheelBox.SelectionChanged += (_, _) => Change(s => s with { WheelAction = WheelActions[Math.Max(0, WheelBox.SelectedIndex)] });
        InkLookBox.SelectionChanged += (_, _) => Change(s => s with { InkLook = InkLooks[Math.Max(0, InkLookBox.SelectedIndex)] });
        StabilizerSlider.ValueChanged += (_, _) => Change(s => s with { Stabilizer = StabilizerSlider.Value });
        PressureCheck.IsCheckedChanged += (_, _) => Change(s => s with { PenPressure = PressureCheck.IsChecked == true });
        IgnoreTouchCheck.IsCheckedChanged += (_, _) => Change(s => s with { IgnoreTouch = IgnoreTouchCheck.IsChecked == true });
        CurveBox.SelectionChanged += (_, _) => Change(s => s with { InkCurve = Curves[Math.Max(0, CurveBox.SelectedIndex)] });
        PaperBox.SelectionChanged += (_, _) => Change(s => s with { Paper = Papers[Math.Max(0, PaperBox.SelectedIndex)] });
        PatternSizeBox.SelectionChanged += (_, _) => Change(s => s with { PatternSize = PatternSizes[Math.Max(0, PatternSizeBox.SelectedIndex)] });
        WheelSpeedBox.SelectionChanged += (_, _) => Change(s => s with { WheelSpeed = WheelSpeeds[Math.Max(0, WheelSpeedBox.SelectedIndex)] });
        HudBox.SelectionChanged += (_, _) => Change(s => s with { HudSize = HudSizes[Math.Max(0, HudBox.SelectedIndex)] });
        SnapCheck.IsCheckedChanged += (_, _) => Change(s => s with { SnapToGuides = SnapCheck.IsChecked == true });
        AutoConvertCheck.IsCheckedChanged += (_, _) => Change(s => s with { AutoConvert = AutoConvertCheck.IsChecked == true });
        MarkDoubtfulSymbolsCheck.IsCheckedChanged += (_, _) => Change(s => s with { MarkDoubtfulSymbols = MarkDoubtfulSymbolsCheck.IsChecked == true });
        SecondOpinionCheck.IsCheckedChanged += (_, _) => Change(s => s with { UseSecondOpinion = SecondOpinionCheck.IsChecked == true });
        ExperimentalCheck.IsCheckedChanged += (_, _) => Change(s => s with { ExperimentalRecognition = ExperimentalCheck.IsChecked == true });
        ReopenCheck.IsCheckedChanged += (_, _) => Change(s => s with { ReopenLastBoard = ReopenCheck.IsChecked == true });
        LetterStyleBox.SelectionChanged += (_, _) => Change(s => s with { LetterStyle = LetterStyles[Math.Max(0, LetterStyleBox.SelectedIndex)] });
        EngineBox.SelectionChanged += (_, _) => Change(s => s with { Engine = Engines[Math.Max(0, EngineBox.SelectedIndex)] });
        ConversionBox.SelectionChanged += (_, _) => Change(s => s with { Conversion = Conversions[Math.Max(0, ConversionBox.SelectedIndex)] });
        DelaySlider.ValueChanged += (_, _) => Change(s => s with { ConvertAfterSeconds = DelaySlider.Value });
        ProfileCheck.IsCheckedChanged += (_, _) => Change(s => s with { UsePersonalProfile = ProfileCheck.IsChecked == true });
        LearnCheck.IsCheckedChanged += (_, _) => Change(s => s with { LearnFromCorrections = LearnCheck.IsChecked == true });
    }

    /// <summary>Disparado ao fechar (✕, Esc ou clique fora do painel).</summary>
    public event EventHandler? Closed;

    /// <summary>Fecha o painel; quem o mostra tira-o da tela ao receber <see cref="Closed"/>.</summary>
    public void Close() => Closed?.Invoke(this, EventArgs.Empty);

    /// <summary>Disparado a cada mudança, com as preferências novas.</summary>
    public event EventHandler<AppSettings>? SettingsChanged;

    /// <summary>Mostra preferências alteradas por fora (o botão de tema da barra, por exemplo).</summary>
    internal void ShowSettings(AppSettings settings)
    {
        _loading = true;
        _settings = settings;
        LanguageBox.SelectedIndex = Array.IndexOf(InterfaceLanguage.Codes, settings.Language);
        NotationBox.SelectedIndex = (int)settings.Notation;
        AnimationBox.SelectedIndex = (int)settings.Animation;
        AnimationSpeedBox.SelectedIndex = Array.IndexOf(WheelSpeeds, settings.AnimationSpeed);
        ThemeBox.SelectedIndex = Array.IndexOf(Themes, settings.Theme);
        TranscriptionBox.SelectedIndex = TranscriptionIndex(settings);
        BackgroundBox.SelectedIndex = Array.IndexOf(Backgrounds, settings.Background);
        WheelBox.SelectedIndex = Array.IndexOf(WheelActions, settings.WheelAction);
        InkLookBox.SelectedIndex = Array.IndexOf(InkLooks, settings.InkLook);
        StabilizerSlider.Value = settings.Stabilizer;
        PressureCheck.IsChecked = settings.PenPressure;
        IgnoreTouchCheck.IsChecked = settings.IgnoreTouch;
        CurveBox.SelectedIndex = Array.IndexOf(Curves, settings.InkCurve);
        PaperBox.SelectedIndex = Array.IndexOf(Papers, settings.Paper);
        PatternSizeBox.SelectedIndex = Array.IndexOf(PatternSizes, settings.PatternSize);
        WheelSpeedBox.SelectedIndex = Array.IndexOf(WheelSpeeds, settings.WheelSpeed);
        HudBox.SelectedIndex = Array.IndexOf(HudSizes, settings.HudSize);
        SnapCheck.IsChecked = settings.SnapToGuides;
        AutoConvertCheck.IsChecked = settings.AutoConvert;
        MarkDoubtfulSymbolsCheck.IsChecked = settings.MarkDoubtfulSymbols;
        SecondOpinionCheck.IsChecked = settings.UseSecondOpinion;
        ExperimentalCheck.IsChecked = settings.ExperimentalRecognition;
        ReopenCheck.IsChecked = settings.ReopenLastBoard;
        LetterStyleBox.SelectedIndex = Array.IndexOf(LetterStyles, settings.LetterStyle);
        ConversionBox.SelectedIndex = Array.IndexOf(Conversions, settings.Conversion);
        EngineBox.SelectedIndex = Array.IndexOf(Engines, AvailableEngine(settings.Engine));
        DelaySlider.Value = settings.ConvertAfterSeconds;
        ProfileCheck.IsChecked = settings.UsePersonalProfile;
        LearnCheck.IsChecked = settings.LearnFromCorrections;
        UpdateLabels();
        _loading = false;
    }

    private void Change(Func<AppSettings, AppSettings> change)
    {
        if (_loading)
        {
            return;
        }

        _settings = change(_settings);
        UpdateLabels();
        SettingsChanged?.Invoke(this, _settings);
    }

    private void PopulateChoices()
    {
        _inkTilePreviews.Clear();
        _shortcutButtons.Clear();
        ShortcutRows.Children.Clear();
        BuildDisplayOptions();
        ThemeBox.ItemsSource = Themes.Select(ThemeTile).ToList();
        // As listas seguem a ordem dos arrays (o índice escolhido é a posição neles).
        TranscriptionBox.ItemsSource = Transcriptions.Select(TranscriptionTile).ToList();
        BuildShortcutRows();
        BackgroundBox.ItemsSource = Backgrounds.Select(b => Text($"Background.{b}")).ToList();
        WheelBox.ItemsSource = WheelActions.Select(w => Text($"Prefs.Wheel.{w}.Short")).ToList();
        InkLookBox.ItemsSource = InkLooks.Select(InkTile).ToList();
        PaperBox.ItemsSource = Papers.Select(p => Text($"Prefs.Paper.{p}.Short")).ToList();
        PatternSizeBox.ItemsSource = PatternSizes.Select(p => Text($"Prefs.PatternSize.{p}.Short")).ToList();
        WheelSpeedBox.ItemsSource = WheelSpeeds.Select(w => Text($"Prefs.WheelSpeed.{w}")).ToList();
        HudBox.ItemsSource = HudSizes.Select(h => Text($"Prefs.HudSize.{h}.Short")).ToList();
        LetterStyleBox.ItemsSource = LetterStyles.Select(s => Text($"Prefs.LetterStyle.{s}")).ToList();
        ConversionBox.ItemsSource = Conversions.Select(c => Text($"Prefs.Conversion.{c}")).ToList();
        SecondOpinionRow.IsVisible = SecondOpinionReaders.IsAvailable(RecognitionEngine.Combined);
        EngineBox.IsVisible = Engines.Skip(1).Any(SecondOpinionReaders.IsAvailable);
        EngineBox.ItemsSource = Engines.Select(e => new ListBoxItem
        {
            Content = Text($"Prefs.Engine.{e}"),
            IsEnabled = MGR.Recognition.SecondOpinion.SecondOpinionReaders.IsAvailable(e),
        }).ToList();
        CurveBox.ItemsSource = Curves.Select(c => Text($"Prefs.Curve.{c}")).ToList();
    }

    private void BuildDisplayOptions()
    {
        LanguageBox.ItemsSource = new[] { Text("Language.Auto") }.Concat(InterfaceLanguage.Names).ToArray();
        NotationBox.ItemsSource = new[] { Text("Language.Auto"), "3,14 · sen · tg", "3.14 · sin · tan", "3,14 · sin · tan" };
        AnimationBox.ItemsSource = Enum.GetValues<ConversionAnimation>().Select(a => Text($"Motion.{a}")).ToArray();
        AnimationSpeedBox.ItemsSource = WheelSpeeds.Select(w => Text($"Prefs.WheelSpeed.{w}")).ToArray();
        MotionHint.IsVisible = !BoardCanvas.MotionAllowed;
        AnimationBox.IsEnabled = !MotionHint.IsVisible;
    }

    private void UpdateLabels()
    {
        AnimationSpeedBox.IsEnabled = AnimationBox.IsEnabled && _settings.Animation != ConversionAnimation.None;
        RepeatAnimation.IsVisible = AnimationSpeedBox.IsEnabled;
        SystemLanguage.IsVisible = _settings.Language == "auto";
        SystemLanguage.Text = InterfaceLanguage.Names[Array.IndexOf(InterfaceLanguage.Codes, InterfaceLanguage.Resolve("auto")) - 1];
        NotationExample.Text = InterfaceLanguage.NotationFor(_settings) switch
        {
            MathNotation.Brazilian => "sen(1,5) + tg(0,2)",
            MathNotation.International => "sin(1.5) + tan(0.2)",
            _ => "sin(1,5) + tan(0,2)",
        };
        DelayLabel.Text = Format("Prefs.Delay.Value", _settings.ConvertAfterSeconds);
        DelaySlider.IsEnabled = _settings.AutoConvert;
        StabilizerLabel.Text = Format("Prefs.Stabilizer.Value", Math.Round(_settings.Stabilizer * 100));
        InkLookPreview.Look = _settings.InkLook;
        InkLookPreview.Stabilizer = _settings.Stabilizer;
        InkLookPreview.Curve = _settings.InkCurve;
        CurveDescription.Text = Text($"Prefs.Curve.{_settings.InkCurve}.Hint");

        // A tinta Exata liga os pontos sempre com retas: a técnica não muda nada nela.
        CurveRow.IsEnabled = _settings.InkLook != MGR.Rendering.Ink.InkLook.Exact;
        InkLookName.Text = Text($"Prefs.Ink.{_settings.InkLook}");
        InkLookDescription.Text = Text($"Prefs.Ink.{_settings.InkLook}.Description");
        ConversionDescription.Text = Text($"Prefs.Conversion.{_settings.Conversion}.Hint");
        EngineDescription.Text = Text($"Prefs.Engine.{AvailableEngine(_settings.Engine)}.Hint");
        foreach (InkPreview tile in _inkTilePreviews)
        {
            tile.Stabilizer = _settings.Stabilizer;
            tile.Curve = _settings.InkCurve;
        }
        LetterPreview.Text = Preview(_settings.LetterStyle);
        TranscriptionPreview.Show(_settings.Look);
        MotionExample.SetLook(_settings.Look);
        UpdateShortcutButtons();

        // O estilo das letras só vale na transcrição tipográfica; na escrita à mão ele fica desativado.
        bool typeset = _settings.Transcription == TranscriptionStyle.Typeset;
        LetterStyleBox.IsEnabled = typeset;
        LetterPreview.Opacity = typeset ? 1 : 0.4;
        LetterStyleTypesetOnly.IsVisible = !typeset;
        LearnCheck.IsEnabled = _settings.UsePersonalProfile;
    }

    /// <summary>Escrita à mão muda só a caneta; tipográfica muda só a fonte. A outra escolha fica guardada.</summary>
    private static AppSettings WithTranscription(
        AppSettings settings, (string Key, TranscriptionStyle Style, HandwritingPen Pen, HandwritingFont Hand, TypesetFont Font) choice) =>
        choice.Style == TranscriptionStyle.Handwriting
            ? settings with { Transcription = choice.Style, HandwritingPen = choice.Pen, HandwritingFont = choice.Hand }
            : settings with { Transcription = choice.Style, TypesetFont = choice.Font };

    private static (string Key, TranscriptionStyle Style, HandwritingPen Pen, HandwritingFont Hand, TypesetFont Font) Hand(HandwritingFont font) =>
        (font.ToString(), TranscriptionStyle.Handwriting, HandwritingTypeface.PenFor(font), font, TypesetFont.Stix);

    private static int TranscriptionIndex(AppSettings settings) =>
        Math.Max(0, Array.FindIndex(Transcriptions, t => t.Style == settings.Transcription &&
            (t.Style == TranscriptionStyle.Handwriting
                ? t.Hand == settings.HandwritingFont && (t.Hand != HandwritingFont.None || t.Pen == settings.HandwritingPen)
                : t.Font == settings.TypesetFont)));

    /// <summary>Uma linha por ferramenta: o nome e a tecla dela, desenhada como uma tecla.</summary>
    private void BuildShortcutRows()
    {
        BoardTool[] tools = [.. ToolShortcuts.Tools];
        for (int i = 0; i < tools.Length; i++)
        {
            BoardTool tool = tools[i];
            var name = new TextBlock { Text = Text($"Command.{tool}"), VerticalAlignment = VerticalAlignment.Center };
            name.Classes.Add("rowTitle");
            var button = new Button { VerticalAlignment = VerticalAlignment.Center };
            button.Classes.Add("keycap");
            button.Click += (_, _) => StartCapture(tool);
            Grid.SetColumn(button, 1);
            var row = new Border { Padding = new Avalonia.Thickness(18, 9), Child = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { name, button } } };
            row.Classes.Add("settingRow");
            if (i == tools.Length - 1)
            {
                row.Classes.Add("last");
            }

            ShortcutRows.Children.Add(row);
            _shortcutButtons[tool] = button;
        }
    }

    /// <summary>Botão do atalho da ferramenta (para os testes).</summary>
    internal Button ShortcutButton(BoardTool tool) => _shortcutButtons[tool];

    private void StartCapture(BoardTool tool)
    {
        _capturing = tool;
        ShortcutMessage.IsVisible = false;
        UpdateShortcutButtons();
    }

    private void UpdateShortcutButtons()
    {
        foreach ((BoardTool tool, Button button) in _shortcutButtons)
        {
            string label = ToolShortcuts.Label(_settings.ToolKeys.TryGetValue(tool, out Key key) ? key : Key.None);
            button.Content = tool == _capturing ? Text("Prefs.Shortcuts.Press") : label.Length > 0 ? label : Text("Prefs.Shortcuts.None");
            button.Classes.Set("capturing", tool == _capturing);
        }
    }

    /// <summary>
    /// Com um atalho esperando tecla: letra ou algarismo define (trocando com a ferramenta que já a usava),
    /// Backspace ou Delete deixa sem atalho e Esc cancela. Qualquer outra tecla mostra o que é aceito.
    /// </summary>
    private void OnShortcutKey(object? sender, KeyEventArgs e)
    {
        if (_capturing is not BoardTool tool)
        {
            return;
        }

        e.Handled = true;
        if (e.Key == Key.Escape)
        {
            _capturing = null;
            UpdateShortcutButtons();
            return;
        }

        if (e.Key is Key.Back or Key.Delete)
        {
            _capturing = null;
            ShowShortcutMessage(Format("Prefs.Shortcuts.Cleared", Text($"Command.{tool}")));
            Change(s => s with { ToolKeys = s.ToolKeys.SetItem(tool, Key.None) });
            return;
        }

        if (e.KeyModifiers != KeyModifiers.None || !ToolShortcuts.IsAllowed(e.Key))
        {
            // Ctrl, Shift e Alt sozinhos chegam aqui enquanto a pessoa monta uma combinação: só avisa.
            ShowShortcutMessage(Text("Prefs.Shortcuts.Invalid"));
            return;
        }

        _capturing = null;
        (ImmutableDictionary<BoardTool, Key> keys, BoardTool? swapped) = ToolShortcuts.Assign(_settings.ToolKeys, tool, e.Key);
        if (swapped is BoardTool other)
        {
            string otherKey = ToolShortcuts.Label(keys[other]);
            ShowShortcutMessage(otherKey.Length > 0
                ? Format("Prefs.Shortcuts.Swapped", ToolShortcuts.Label(e.Key), Text($"Command.{other}"), otherKey)
                : Format("Prefs.Shortcuts.Taken", ToolShortcuts.Label(e.Key), Text($"Command.{other}")));
        }
        else
        {
            ShortcutMessage.IsVisible = false;
        }

        Change(s => s with { ToolKeys = keys });
        UpdateShortcutButtons();
    }

    private void ShowShortcutMessage(string message)
    {
        ShortcutMessage.Text = message;
        ShortcutMessage.IsVisible = true;
    }

    /// <summary>Fórmulas de exemplo com as letras no estilo escolhido (só a aparência muda).</summary>
    internal static string Preview(GlyphStyle style)
    {
        string L(string letter) => AvaloniaGlyphMeasurer.Appearance(letter, style);
        return $"{L("x")}² + 2{L("x")} = 3     {L("y")} = {L("a")}{L("x")} + {L("b")}     {L("V")}₀";
    }

    private static string Text(string key) => Avalonia.Application.Current?.FindResource(key) as string ?? key;

    private static string Format(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, Text(key), args);
}
