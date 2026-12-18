using System.Collections.Immutable;
using System.Globalization;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App;

/// <summary>
/// Preferências: aparência (tema, estilo da transcrição e estilo das letras, com prévias), lousa,
/// teclas das ferramentas e reconhecimento (modo de conversão, tempo até converter, uso do perfil e
/// aprendizado pelas correções). Cada mudança vale na hora.
/// </summary>
public partial class PreferencesWindow : Window
{
    private static readonly ThemeMode[] Themes = [ThemeMode.System, ThemeMode.Light, ThemeMode.Dark];
    /// <summary>Opções da transcrição na ordem da lista: as canetas da escrita à mão e as fontes da tipográfica.</summary>
    internal static readonly (string Key, TranscriptionStyle Style, HandwritingPen Pen, TypesetFont Font)[] Transcriptions =
    [
        ("Neat", TranscriptionStyle.Handwriting, HandwritingPen.Neat, TypesetFont.Stix),
        ("Fine", TranscriptionStyle.Handwriting, HandwritingPen.Fine, TypesetFont.Stix),
        ("Marker", TranscriptionStyle.Handwriting, HandwritingPen.Marker, TypesetFont.Stix),
        ("Quick", TranscriptionStyle.Handwriting, HandwritingPen.Quick, TypesetFont.Stix),
        ("Stix", TranscriptionStyle.Typeset, HandwritingPen.Neat, TypesetFont.Stix),
        ("LatinModern", TranscriptionStyle.Typeset, HandwritingPen.Neat, TypesetFont.LatinModern),
        ("Cambria", TranscriptionStyle.Typeset, HandwritingPen.Neat, TypesetFont.Cambria),
        ("Fira", TranscriptionStyle.Typeset, HandwritingPen.Neat, TypesetFont.FiraMath),
    ];
    private static readonly WheelAction[] WheelActions = [WheelAction.Scroll, WheelAction.Zoom];
    private static readonly MGR.Rendering.Ink.InkLook[] InkLooks = Enum.GetValues<MGR.Rendering.Ink.InkLook>();
    private static readonly PaperColor[] Papers = Enum.GetValues<PaperColor>();
    private static readonly PatternSize[] PatternSizes = Enum.GetValues<PatternSize>();
    private static readonly WheelSpeed[] WheelSpeeds = Enum.GetValues<WheelSpeed>();
    private static readonly HudSize[] HudSizes = Enum.GetValues<HudSize>();

    internal static readonly BoardBackground[] Backgrounds =
        [BoardBackground.Dots, BoardBackground.Grid, BoardBackground.Lined, BoardBackground.Graph, BoardBackground.Plain];
    private static readonly GlyphStyle[] LetterStyles = [GlyphStyle.Italic, GlyphStyle.Upright, GlyphStyle.Script, GlyphStyle.Fraktur, GlyphStyle.SansSerif];
    private static readonly ConversionMode[] Conversions = [ConversionMode.Direct, ConversionMode.AskWhenUnsure];

    private readonly Dictionary<BoardTool, Button> _shortcutButtons = [];
    private AppSettings _settings;
    private bool _loading;

    // Ferramenta esperando a tecla nova (depois do clique no botão do atalho dela).
    private BoardTool? _capturing;

    // Necessário para o designer visual do Avalonia.
    public PreferencesWindow()
        : this(AppSettings.Default)
    {
    }

    public PreferencesWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));

        ThemeBox.ItemsSource = Themes.Select(t => Text($"Prefs.Theme.{t}")).ToList();
        // A lista segue a ordem de Transcriptions (o índice escolhido é a posição nela).
        TranscriptionBox.ItemsSource = Transcriptions.Select(t => Text($"Prefs.Transcription.{t.Key}")).ToList();
        BuildShortcutRows();
        BackgroundBox.ItemsSource = Backgrounds.Select(b => Text($"Background.{b}")).ToList();
        WheelBox.ItemsSource = WheelActions.Select(w => Text($"Prefs.Wheel.{w}")).ToList();
        InkLookBox.ItemsSource = InkLooks.Select(l => Text($"Prefs.InkLook.{l}")).ToList();
        PaperBox.ItemsSource = Papers.Select(p => Text($"Prefs.Paper.{p}")).ToList();
        PatternSizeBox.ItemsSource = PatternSizes.Select(p => Text($"Prefs.PatternSize.{p}")).ToList();
        WheelSpeedBox.ItemsSource = WheelSpeeds.Select(w => Text($"Prefs.WheelSpeed.{w}")).ToList();
        HudBox.ItemsSource = HudSizes.Select(h => Text($"Prefs.HudSize.{h}")).ToList();
        LetterStyleBox.ItemsSource = LetterStyles.Select(s => Text($"Prefs.LetterStyle.{s}")).ToList();
        ConversionBox.ItemsSource = Conversions.Select(c => Text($"Prefs.Conversion.{c}")).ToList();
        ShowSettings(settings);

        ThemeBox.SelectionChanged += (_, _) => Change(s => s with { Theme = Themes[Math.Max(0, ThemeBox.SelectedIndex)] });
        TranscriptionBox.SelectionChanged += (_, _) => Change(s => WithTranscription(s, Transcriptions[Math.Max(0, TranscriptionBox.SelectedIndex)]));
        ResetShortcutsButton.Click += (_, _) =>
        {
            _capturing = null;
            ShowShortcutMessage(Text("Prefs.Shortcuts.WasReset"));
            Change(s => s with { ToolKeys = ToolShortcuts.Default });
        };
        AddHandler(KeyDownEvent, OnShortcutKey, RoutingStrategies.Tunnel);
        BackgroundBox.SelectionChanged += (_, _) => Change(s => s with { Background = Backgrounds[Math.Max(0, BackgroundBox.SelectedIndex)] });
        WheelBox.SelectionChanged += (_, _) => Change(s => s with { WheelAction = WheelActions[Math.Max(0, WheelBox.SelectedIndex)] });
        InkLookBox.SelectionChanged += (_, _) => Change(s => s with { InkLook = InkLooks[Math.Max(0, InkLookBox.SelectedIndex)] });
        StabilizerSlider.ValueChanged += (_, _) => Change(s => s with { Stabilizer = StabilizerSlider.Value });
        PaperBox.SelectionChanged += (_, _) => Change(s => s with { Paper = Papers[Math.Max(0, PaperBox.SelectedIndex)] });
        PatternSizeBox.SelectionChanged += (_, _) => Change(s => s with { PatternSize = PatternSizes[Math.Max(0, PatternSizeBox.SelectedIndex)] });
        WheelSpeedBox.SelectionChanged += (_, _) => Change(s => s with { WheelSpeed = WheelSpeeds[Math.Max(0, WheelSpeedBox.SelectedIndex)] });
        HudBox.SelectionChanged += (_, _) => Change(s => s with { HudSize = HudSizes[Math.Max(0, HudBox.SelectedIndex)] });
        SnapCheck.IsCheckedChanged += (_, _) => Change(s => s with { SnapToGuides = SnapCheck.IsChecked == true });
        AutoConvertCheck.IsCheckedChanged += (_, _) => Change(s => s with { AutoConvert = AutoConvertCheck.IsChecked == true });
        MarkDoubtfulSymbolsCheck.IsCheckedChanged += (_, _) => Change(s => s with { MarkDoubtfulSymbols = MarkDoubtfulSymbolsCheck.IsChecked == true });
        SecondOpinionCheck.IsCheckedChanged += (_, _) => Change(s => s with { UseSecondOpinion = SecondOpinionCheck.IsChecked == true });
        ReopenCheck.IsCheckedChanged += (_, _) => Change(s => s with { ReopenLastBoard = ReopenCheck.IsChecked == true });
        LetterStyleBox.SelectionChanged += (_, _) => Change(s => s with { LetterStyle = LetterStyles[Math.Max(0, LetterStyleBox.SelectedIndex)] });
        ConversionBox.SelectionChanged += (_, _) => Change(s => s with { Conversion = Conversions[Math.Max(0, ConversionBox.SelectedIndex)] });
        DelaySlider.ValueChanged += (_, _) => Change(s => s with { ConvertAfterSeconds = DelaySlider.Value });
        ProfileCheck.IsCheckedChanged += (_, _) => Change(s => s with { UsePersonalProfile = ProfileCheck.IsChecked == true });
        LearnCheck.IsCheckedChanged += (_, _) => Change(s => s with { LearnFromCorrections = LearnCheck.IsChecked == true });
    }

    /// <summary>Disparado a cada mudança, com as preferências novas.</summary>
    public event EventHandler<AppSettings>? SettingsChanged;

    /// <summary>Mostra preferências alteradas por fora (o botão de tema da barra, por exemplo).</summary>
    internal void ShowSettings(AppSettings settings)
    {
        _loading = true;
        _settings = settings;
        ThemeBox.SelectedIndex = Array.IndexOf(Themes, settings.Theme);
        TranscriptionBox.SelectedIndex = TranscriptionIndex(settings);
        BackgroundBox.SelectedIndex = Array.IndexOf(Backgrounds, settings.Background);
        WheelBox.SelectedIndex = Array.IndexOf(WheelActions, settings.WheelAction);
        InkLookBox.SelectedIndex = Array.IndexOf(InkLooks, settings.InkLook);
        StabilizerSlider.Value = settings.Stabilizer;
        PaperBox.SelectedIndex = Array.IndexOf(Papers, settings.Paper);
        PatternSizeBox.SelectedIndex = Array.IndexOf(PatternSizes, settings.PatternSize);
        WheelSpeedBox.SelectedIndex = Array.IndexOf(WheelSpeeds, settings.WheelSpeed);
        HudBox.SelectedIndex = Array.IndexOf(HudSizes, settings.HudSize);
        SnapCheck.IsChecked = settings.SnapToGuides;
        AutoConvertCheck.IsChecked = settings.AutoConvert;
        MarkDoubtfulSymbolsCheck.IsChecked = settings.MarkDoubtfulSymbols;
        SecondOpinionCheck.IsChecked = settings.UseSecondOpinion;
        ReopenCheck.IsChecked = settings.ReopenLastBoard;
        LetterStyleBox.SelectedIndex = Array.IndexOf(LetterStyles, settings.LetterStyle);
        ConversionBox.SelectedIndex = Array.IndexOf(Conversions, settings.Conversion);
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

    private void UpdateLabels()
    {
        DelayLabel.Text = Format("Prefs.Delay", _settings.ConvertAfterSeconds);
        DelaySlider.IsEnabled = _settings.AutoConvert;
        StabilizerLabel.Text = Format("Prefs.Stabilizer", Math.Round(_settings.Stabilizer * 100));
        InkLookPreview.Look = _settings.InkLook;
        InkLookPreview.Stabilizer = _settings.Stabilizer;
        LetterPreview.Text = Preview(_settings.LetterStyle);
        TranscriptionPreview.Show(_settings.Look);
        UpdateShortcutButtons();

        // O estilo das letras só vale na transcrição tipográfica; na escrita à mão ele fica desativado.
        bool typeset = _settings.Transcription == TranscriptionStyle.Typeset;
        LetterStyleBox.IsEnabled = typeset;
        LetterPreview.Opacity = typeset ? 1 : 0.4;
        LetterStyleTypesetOnly.IsVisible = !typeset;
        LearnCheck.IsEnabled = _settings.UsePersonalProfile;
    }

    /// <summary>Escrita à mão muda só a caneta; tipográfica muda só a fonte. A outra escolha fica guardada.</summary>
    private static AppSettings WithTranscription(AppSettings settings, (string Key, TranscriptionStyle Style, HandwritingPen Pen, TypesetFont Font) choice) =>
        choice.Style == TranscriptionStyle.Handwriting
            ? settings with { Transcription = choice.Style, HandwritingPen = choice.Pen }
            : settings with { Transcription = choice.Style, TypesetFont = choice.Font };

    private static int TranscriptionIndex(AppSettings settings) =>
        Math.Max(0, Array.FindIndex(Transcriptions, t => t.Style == settings.Transcription &&
            (t.Style == TranscriptionStyle.Handwriting ? t.Pen == settings.HandwritingPen : t.Font == settings.TypesetFont)));

    /// <summary>Uma linha por ferramenta: o nome e o botão com a tecla dela.</summary>
    private void BuildShortcutRows()
    {
        int row = 0;
        foreach (BoardTool tool in ToolShortcuts.Tools)
        {
            ShortcutGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = new TextBlock { Text = Text($"Command.{tool}"), VerticalAlignment = VerticalAlignment.Center };
            var button = new Button { MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center };
            button.Click += (_, _) => StartCapture(tool);
            Grid.SetRow(name, row);
            Grid.SetRow(button, row);
            Grid.SetColumn(button, 1);
            ShortcutGrid.Children.Add(name);
            ShortcutGrid.Children.Add(button);
            _shortcutButtons[tool] = button;
            row++;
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
