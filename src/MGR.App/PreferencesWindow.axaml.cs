using System.Globalization;

using Avalonia.Controls;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App;

/// <summary>
/// Preferências: aparência (tema, estilo da transcrição e estilo das letras, com prévias) e
/// reconhecimento (modo de conversão, tempo até converter, uso do perfil e aprendizado pelas
/// correções). Cada mudança vale na hora.
/// </summary>
public partial class PreferencesWindow : Window
{
    private static readonly ThemeMode[] Themes = [ThemeMode.System, ThemeMode.Light, ThemeMode.Dark];
    private static readonly TranscriptionStyle[] Transcriptions = [TranscriptionStyle.Handwriting, TranscriptionStyle.Typeset];
    private static readonly WheelAction[] WheelActions = [WheelAction.Scroll, WheelAction.Zoom];

    internal static readonly BoardBackground[] Backgrounds =
        [BoardBackground.Dots, BoardBackground.Grid, BoardBackground.Lined, BoardBackground.Graph, BoardBackground.Plain];
    private static readonly GlyphStyle[] LetterStyles = [GlyphStyle.Italic, GlyphStyle.Upright, GlyphStyle.Script, GlyphStyle.Fraktur, GlyphStyle.SansSerif];
    private static readonly ConversionMode[] Conversions = [ConversionMode.Direct, ConversionMode.AskWhenUnsure];

    private AppSettings _settings;
    private bool _loading;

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
        TranscriptionBox.ItemsSource = Transcriptions.Select(t => Text($"Prefs.Transcription.{t}")).ToList();
        BackgroundBox.ItemsSource = Backgrounds.Select(b => Text($"Background.{b}")).ToList();
        WheelBox.ItemsSource = WheelActions.Select(w => Text($"Prefs.Wheel.{w}")).ToList();
        LetterStyleBox.ItemsSource = LetterStyles.Select(s => Text($"Prefs.LetterStyle.{s}")).ToList();
        ConversionBox.ItemsSource = Conversions.Select(c => Text($"Prefs.Conversion.{c}")).ToList();
        ShowSettings(settings);

        ThemeBox.SelectionChanged += (_, _) => Change(s => s with { Theme = Themes[Math.Max(0, ThemeBox.SelectedIndex)] });
        TranscriptionBox.SelectionChanged += (_, _) => Change(s => s with { Transcription = Transcriptions[Math.Max(0, TranscriptionBox.SelectedIndex)] });
        BackgroundBox.SelectionChanged += (_, _) => Change(s => s with { Background = Backgrounds[Math.Max(0, BackgroundBox.SelectedIndex)] });
        WheelBox.SelectionChanged += (_, _) => Change(s => s with { WheelAction = WheelActions[Math.Max(0, WheelBox.SelectedIndex)] });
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
        TranscriptionBox.SelectedIndex = Array.IndexOf(Transcriptions, settings.Transcription);
        BackgroundBox.SelectedIndex = Array.IndexOf(Backgrounds, settings.Background);
        WheelBox.SelectedIndex = Array.IndexOf(WheelActions, settings.WheelAction);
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
        LetterPreview.Text = Preview(_settings.LetterStyle);
        TranscriptionPreview.Show(_settings.Transcription, new LetterStyle(_settings.LetterStyle));

        // O estilo das letras só vale na transcrição tipográfica; na escrita à mão ele fica desativado.
        bool typeset = _settings.Transcription == TranscriptionStyle.Typeset;
        LetterStyleBox.IsEnabled = typeset;
        LetterPreview.Opacity = typeset ? 1 : 0.4;
        LetterStyleTypesetOnly.IsVisible = !typeset;
        LearnCheck.IsEnabled = _settings.UsePersonalProfile;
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
