using System.Collections.Immutable;

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Rendering.Handwriting;

namespace MGR.App.Tests;

/// <summary>Teclas das ferramentas configuráveis e as aparências novas da transcrição, na janela real.</summary>
public sealed class ShortcutAndLookTests
{
    [Fact]
    public Task AToolCanGetANewKeyInPreferences() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesPanel preferences = board.Window.OpenPreferences();
            Assert.Equal("G", preferences.ShortcutButton(BoardTool.Shapes).Content);

            Click(preferences.ShortcutButton(BoardTool.Shapes));
            Press(preferences, Key.J);

            Assert.Equal(Key.J, board.Window.Settings.ToolKeys[BoardTool.Shapes]);
            Assert.Equal("J", preferences.ShortcutButton(BoardTool.Shapes).Content);
            preferences.Close();

            board.Key(Key.J);
            Assert.Equal(BoardTool.Shapes, board.Window.Board.Tool);
            board.Key(Key.F);
            board.Key(Key.G);
            Assert.Equal(BoardTool.FormulaPen, board.Window.Board.Tool);

            // A dica do botão e a paleta mostram a tecla nova.
            Assert.EndsWith("(J)", ToolTip.GetTip(board.Window.ShapesButton) as string, StringComparison.Ordinal);
            Assert.Contains(board.Window.BuildCommands(), c => c.Title == "Formas prontas" && c.Shortcut == "J");
            return Task.CompletedTask;
        });

    [Fact]
    public Task TakingAnotherToolsKeySwapsThemAndBackspaceClears() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesPanel preferences = board.Window.OpenPreferences();

            // F era da caneta de fórmula: as duas trocam, e a pessoa é avisada.
            Click(preferences.ShortcutButton(BoardTool.Shapes));
            Press(preferences, Key.F);
            Assert.Equal(Key.F, board.Window.Settings.ToolKeys[BoardTool.Shapes]);
            Assert.Equal(Key.G, board.Window.Settings.ToolKeys[BoardTool.FormulaPen]);
            Assert.True(preferences.ShortcutMessage.IsVisible);
            Assert.Contains("Caneta de fórmula", preferences.ShortcutMessage.Text, StringComparison.Ordinal);

            // Tecla com Ctrl não vale; Backspace deixa sem atalho; a Mão pode ganhar uma tecla.
            Click(preferences.ShortcutButton(BoardTool.Eraser));
            Press(preferences, Key.Q, RawInputModifiers.Control);
            Assert.Equal(Key.E, board.Window.Settings.ToolKeys[BoardTool.Eraser]);
            Press(preferences, Key.Back);
            Assert.Equal(Key.None, board.Window.Settings.ToolKeys[BoardTool.Eraser]);
            Click(preferences.ShortcutButton(BoardTool.Hand));
            Press(preferences, Key.V);

            // O painel cobre a lousa: as teclas novas valem depois de fechá-lo.
            preferences.Close();
            board.Key(Key.E);
            Assert.NotEqual(BoardTool.Eraser, board.Window.Board.Tool);
            board.Key(Key.V);
            Assert.Equal(BoardTool.Hand, board.Window.Board.Tool);

            preferences = board.Window.OpenPreferences();
            preferences.ResetShortcutsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(ToolShortcuts.Default.OrderBy(k => k.Key), board.Window.Settings.ToolKeys.OrderBy(k => k.Key));
            return Task.CompletedTask;
        });

    [Fact]
    public void SavedShortcutsAreCheckedWhenRead()
    {
        // Tecla repetida e tecla inválida saem; ferramenta ausente do arquivo fica com a de fábrica.
        ImmutableDictionary<BoardTool, Key> saved = new Dictionary<BoardTool, Key>
        {
            [BoardTool.Lasso] = Key.Q,
            [BoardTool.FormulaPen] = Key.Q,
            [BoardTool.Eraser] = Key.Enter,
            [BoardTool.Hand] = Key.None,
        }.ToImmutableDictionary();

        ImmutableDictionary<BoardTool, Key> keys = ToolShortcuts.Sanitize(saved);

        Assert.Equal(Key.Q, keys[BoardTool.Lasso]);
        Assert.Equal(Key.None, keys[BoardTool.FormulaPen]);
        Assert.Equal(Key.None, keys[BoardTool.Eraser]);
        Assert.Equal(Key.None, keys[BoardTool.Hand]);
        Assert.Equal(Key.G, keys[BoardTool.Shapes]);
        Assert.Equal(keys.Count, keys.Values.Where(k => k != Key.None).Distinct().Count() + keys.Values.Count(k => k == Key.None));

        string path = Path.Combine(Path.GetTempPath(), $"mgr-keys-{Guid.NewGuid():N}.json");
        try
        {
            AppSettingsStore.Save(new AppSettings { ToolKeys = keys }, path);
            Assert.Equal(keys.OrderBy(k => k.Key), AppSettingsStore.Load(path).ToolKeys.OrderBy(k => k.Key));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public Task ChoosingAPenKeepsTheFontAndTheOtherWayAround() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesPanel preferences = board.Window.OpenPreferences();
            int Index(string key) => Array.FindIndex(PreferencesPanel.Transcriptions, t => t.Key == key);

            preferences.TranscriptionBox.SelectedIndex = Index("Marker");
            Assert.Equal(TranscriptionStyle.Handwriting, board.Window.Settings.Transcription);
            Assert.Equal(HandwritingPen.Marker, board.Window.Settings.HandwritingPen);
            Assert.Equal(HandwritingPen.Marker, preferences.TranscriptionPreview.Look.Pen);

            preferences.TranscriptionBox.SelectedIndex = Index("Cambria");
            Assert.Equal(TranscriptionStyle.Typeset, board.Window.Settings.Transcription);
            Assert.Equal(TypesetFont.Cambria, board.Window.Settings.TypesetFont);
            Assert.Equal(HandwritingPen.Marker, board.Window.Settings.HandwritingPen);
            Assert.True(preferences.LetterStyleBox.IsEnabled);

            // Reabrir mostra a escolha feita.
            preferences.Close();
            Assert.Equal(Index("Cambria"), board.Window.OpenPreferences().TranscriptionBox.SelectedIndex);
            return Task.CompletedTask;
        });

    [Fact]
    public Task EveryHandwritingFontLoadsAndCanBeChosen() =>
        BoardDriver.RunAsync(board =>
        {
            // Cada fonte embutida abre com o nome de família certo, escreve letras, algarismos e sinais
            // e fica numa escala razoável perto dos traçados do app.
            foreach (HandwritingFont font in Enum.GetValues<HandwritingFont>().Where(f => f != HandwritingFont.None))
            {
                HandwritingTypeface typeface = Assert.IsType<HandwritingTypeface>(HandwritingTypeface.For(font));
                Assert.True(typeface.Covers("x") && typeface.Covers("2") && typeface.Covers("="), font.ToString());
                Assert.False(typeface.Covers("∫"), font.ToString());
                Assert.InRange(typeface.Scale, 0.5, 2.5);
            }

            Assert.Null(HandwritingTypeface.For(HandwritingFont.None));

            // Escolher uma fonte na lista guarda a fonte e a caneta dos traços que ela não desenha.
            PreferencesPanel preferences = board.Window.OpenPreferences();
            int Index(string key) => Array.FindIndex(PreferencesPanel.Transcriptions, t => t.Key == key);
            preferences.TranscriptionBox.SelectedIndex = Index("GochiHand");
            Assert.Equal((TranscriptionStyle.Handwriting, HandwritingFont.GochiHand, HandwritingPen.Marker),
                (board.Window.Settings.Transcription, board.Window.Settings.HandwritingFont, board.Window.Settings.HandwritingPen));
            Assert.Equal(HandwritingFont.GochiHand, preferences.TranscriptionPreview.Look.Hand);

            // Voltar para uma caneta do app tira a fonte.
            preferences.TranscriptionBox.SelectedIndex = Index("Fine");
            Assert.Equal(HandwritingFont.None, board.Window.Settings.HandwritingFont);
            preferences.TranscriptionBox.SelectedIndex = Index("Mynerve");
            preferences.Close();
            Assert.Equal(Index("Mynerve"), board.Window.OpenPreferences().TranscriptionBox.SelectedIndex);

            Assert.Equal(HandwritingFont.None, (board.Window.Settings with { HandwritingFont = (HandwritingFont)99 }).Sanitized().HandwritingFont);
            return Task.CompletedTask;
        });

    [Fact]
    public Task SymbolsAFontLacksAreDrawnWithStix() =>
        BoardDriver.RunAsync(board =>
        {
            var fira = new AvaloniaGlyphMeasurer(TypesetFont.FiraMath);
            var latin = new AvaloniaGlyphMeasurer(TypesetFont.LatinModern);

            // As duas têm itálico, gregas e operadores; nenhuma tem as minúsculas cursivas.
            foreach (AvaloniaGlyphMeasurer measurer in new[] { fira, latin })
            {
                Assert.True(measurer.Covers("x", MGR.Rendering.GlyphStyle.Italic));
                Assert.True(measurer.Covers("h", MGR.Rendering.GlyphStyle.Italic));
                Assert.True(measurer.Covers("πΔ⇌≤", MGR.Rendering.GlyphStyle.Upright));
                Assert.False(measurer.Covers("x", MGR.Rendering.GlyphStyle.Script));
            }

            Assert.True(latin.Covers("x", MGR.Rendering.GlyphStyle.Fraktur));
            Assert.False(fira.Covers("x", MGR.Rendering.GlyphStyle.Fraktur));
            Assert.True(new AvaloniaGlyphMeasurer().Covers("x", MGR.Rendering.GlyphStyle.Script));
            return Task.CompletedTask;
        });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Press(PreferencesPanel panel, Key key, RawInputModifiers modifiers = RawInputModifiers.None) =>
        ((Window)TopLevel.GetTopLevel(panel)!).KeyPress(key, modifiers, key switch
        {
            Key.Q => PhysicalKey.Q,
            Key.J => PhysicalKey.J,
            Key.F => PhysicalKey.F,
            Key.V => PhysicalKey.V,
            Key.Back => PhysicalKey.Backspace,
            _ => PhysicalKey.None,
        }, null);
}
