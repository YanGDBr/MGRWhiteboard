using Avalonia;
using Avalonia.Styling;

using MGR.App.Settings;
using MGR.Rendering;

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
            var settings = new AppSettings { Theme = ThemeMode.Dark, LetterStyle = GlyphStyle.Script, Conversion = ConversionMode.AskWhenUnsure, ConvertAfterSeconds = 2.5 };

            AppSettingsStore.Save(settings, path);

            Assert.Equal(settings, AppSettingsStore.Load(path));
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
    public void DirectConversionIsTheDefaultAndCautiousModeRaisesTheThreshold()
    {
        Assert.Equal(0.5, AppSettings.Default.RecognitionOptions.MinProbability);
        Assert.Equal(0.9, (AppSettings.Default with { Conversion = ConversionMode.AskWhenUnsure }).RecognitionOptions.MinProbability);
    }

    [Fact]
    public Task ChangingPreferencesAppliesAndSavesThem() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesWindow preferences = board.Window.OpenPreferences();

            preferences.LetterStyleBox.SelectedIndex = 2;
            preferences.ThemeBox.SelectedIndex = 2;
            preferences.DelaySlider.Value = 3;

            Assert.Equal(GlyphStyle.Script, board.Window.Settings.LetterStyle);
            Assert.Equal(ThemeVariant.Dark, Application.Current!.RequestedThemeVariant);
            Assert.Equal(TimeSpan.FromSeconds(3), board.Window.Recognition.IdleDelay);
            Assert.Contains("𝓍", PreferencesWindow.Preview(GlyphStyle.Script), StringComparison.Ordinal);

            preferences.Close();
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            return Task.CompletedTask;
        });
}
