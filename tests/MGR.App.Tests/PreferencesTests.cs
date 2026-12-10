using Avalonia;
using Avalonia.Styling;

using MGR.App.Settings;
using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App.Tests;

/// <summary>Preferências: gravação tolerante e efeito imediato na janela real (headless).</summary>
public sealed class PreferencesTests
{
    [Fact]
    public void SettingsSurviveSaveAndLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mgr-settings-{Guid.NewGuid():N}.json");
        try
        {
            var settings = new AppSettings
            {
                Theme = ThemeMode.Dark, Transcription = TranscriptionStyle.Typeset, LetterStyle = GlyphStyle.Script,
                Conversion = ConversionMode.AskWhenUnsure, ConvertAfterSeconds = 2.5,
            };

            AppSettingsStore.Save(settings, path);

            // O mapa de teclas é comparado pelo conteúdo (o dicionário lido é outro objeto).
            AppSettings loaded = AppSettingsStore.Load(path);
            Assert.Equal(settings.ToolKeys.OrderBy(k => k.Key), loaded.ToolKeys.OrderBy(k => k.Key));
            Assert.Equal(settings, loaded with { ToolKeys = settings.ToolKeys });
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void UnreadableOrMissingSettingsFallBackToDefaults()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mgr-settings-{Guid.NewGuid():N}.json");
        try
        {
            Assert.Equal(AppSettings.Default, AppSettingsStore.Load(path));
            File.WriteAllText(path, "{ isto não é json");
            Assert.Equal(AppSettings.Default, AppSettingsStore.Load(path));
            File.WriteAllText(path, """{ "convertAfterSeconds": 9999, "penWidth": -3 }""");
            AppSettings clamped = AppSettingsStore.Load(path);
            Assert.Equal(10, clamped.ConvertAfterSeconds);
            Assert.Equal(AppSettings.Default.PenWidth, clamped.PenWidth);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void HandwritingIsTheDefaultTranscriptionEvenForOlderSettingsFiles()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mgr-settings-{Guid.NewGuid():N}.json");
        try
        {
            // Preferências gravadas antes da opção existir: a transcrição vira a escrita à mão.
            File.WriteAllText(path, """{ "theme": "dark", "letterStyle": "script" }""");

            AppSettings loaded = AppSettingsStore.Load(path);

            Assert.Equal(TranscriptionStyle.Handwriting, AppSettings.Default.Transcription);
            Assert.Equal(TranscriptionStyle.Handwriting, loaded.Transcription);
            Assert.Equal(GlyphStyle.Script, loaded.LetterStyle);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void DirectConversionIsTheDefaultAndCautiousModeRaisesTheThreshold()
    {
        Assert.Equal(0.5, AppSettings.Default.RecognitionOptions.MinProbability);
        Assert.Equal(0.9, (AppSettings.Default with { Conversion = ConversionMode.AskWhenUnsure }).RecognitionOptions.MinProbability);
    }

    [Fact]
    public Task UnreadableProfileIsBackedUpBeforeAnythingOverwritesIt() =>
        HeadlessApp.Session.Dispatch(
            () =>
            {
                string folder = Path.Combine(Path.GetTempPath(), $"mgr-profile-test-{Guid.NewGuid():N}");
                Directory.CreateDirectory(folder);
                try
                {
                    string profile = Path.Combine(folder, "handwriting-profile.json");
                    File.WriteAllText(profile, "{ perfil corrompido");
                    var window = new MainWindow(Path.Combine(folder, "recovery.mgrwb"), profile, Path.Combine(folder, "settings.json"));

                    Assert.Empty(window.Profile.Samples);
                    string backup = Assert.Single(Directory.GetFiles(folder, "handwriting-profile.json.ilegivel-*"));
                    Assert.Equal("{ perfil corrompido", File.ReadAllText(backup));
                    window.Close();
                }
                finally
                {
                    Directory.Delete(folder, recursive: true);
                }

                return true;
            },
            TestContext.Current.CancellationToken);

    [Fact]
    public Task ChangingPreferencesAppliesAndSavesThem() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesWindow preferences = board.Window.OpenPreferences();

            // Na escrita à mão o estilo das letras não se aplica; na tipográfica, sim.
            Assert.Equal(TranscriptionStyle.Handwriting, preferences.TranscriptionPreview.Style);
            Assert.False(preferences.LetterStyleBox.IsEnabled);
            preferences.TranscriptionBox.SelectedIndex = Array.FindIndex(PreferencesWindow.Transcriptions, t => t.Key == "Stix");
            Assert.True(preferences.LetterStyleBox.IsEnabled);
            Assert.Equal(TranscriptionStyle.Typeset, preferences.TranscriptionPreview.Style);

            preferences.LetterStyleBox.SelectedIndex = 2;
            preferences.ThemeBox.SelectedIndex = 2;
            preferences.DelaySlider.Value = 3;

            Assert.Equal(TranscriptionStyle.Typeset, board.Window.Settings.Transcription);
            Assert.Equal(GlyphStyle.Script, board.Window.Settings.LetterStyle);
            Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
            Assert.Equal(TimeSpan.FromSeconds(3), board.Window.Recognition.IdleDelay);
            Assert.Contains("𝓍", PreferencesWindow.Preview(GlyphStyle.Script), StringComparison.Ordinal);

            preferences.Close();
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            return Task.CompletedTask;
        });
}
