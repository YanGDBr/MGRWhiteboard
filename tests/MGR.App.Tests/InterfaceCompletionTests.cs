using System.Globalization;
using System.Text.RegularExpressions;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.VisualTree;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Core.Expressions;
using MGR.Core.Commands;
using MGR.Core.Items;
using MGR.Core.Persistence;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

public sealed class InterfaceCompletionTests
{
    [Fact]
    public Task LanguagesPreserveKeysAndPlaceholdersAndSwitchOnTheBoard() =>
        BoardDriver.RunAsync(driver =>
        {
            static ResourceDictionary Read(string suffix) => (ResourceDictionary)AvaloniaXamlLoader.Load(
                new Uri($"avares://MGRWhiteboard/Assets/Strings{suffix}.axaml"));
            static string[] Fields(object? value) => [.. Regex.Matches(Assert.IsType<string>(value), @"\{\d+[^}]*\}")
                .Select(m => m.Value).Order(StringComparer.Ordinal)];

            Assert.Equal("en", InterfaceLanguage.Resolve("auto", CultureInfo.GetCultureInfo("it-IT")));
            Assert.Equal("pt-BR", InterfaceLanguage.Resolve("auto", CultureInfo.GetCultureInfo("pt-PT")));
            var window = driver.Window;
            var reference = Read("");
            var panel = window.OpenPreferences();
            foreach (string code in InterfaceLanguage.Codes.Skip(2))
            {
                var language = Read("." + code);
                Assert.Equal(reference.Count, language.Count);
                foreach (object key in reference.Keys)
                {
                    Assert.True(language.ContainsKey(key), $"{code}: {key}");
                    Assert.Equal(Fields(reference[key]), Fields(language[key]));
                }

                panel.LanguageBox.SelectedIndex = Array.IndexOf(InterfaceLanguage.Codes, code);
                window.UpdateLayout();
                Assert.Equal(code, window.Settings.Language);
                Assert.Equal(language["Language.Restart"], panel.LanguageHint.Text);
                Assert.Equal(language["Guide.Replay"], Application.Current!.FindResource("Guide.Replay"));
                Assert.Equal(FlowDirection.LeftToRight, window.Board.FlowDirection);
                Assert.Equal(code == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, window.FlowDirection);
            }

            panel.LanguageBox.SelectedIndex = 1;
            Assert.Equal("Rever o tutorial", Application.Current!.FindResource("Guide.Replay"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task NotationChangesTheLayoutWithoutChangingTheFormula() =>
        BoardDriver.RunAsync(_ =>
        {
            MathNode formula = MathTextParser.Parse("sin(3,14)");
            string Render(MathNotation notation)
            {
                var painter = new FormulaPainter(TranscriptionLook.Default with { Notation = notation });
                return string.Concat(painter.Engine.Layout(formula, 32).Glyphs.Select(g => g.Text));
            }

            Assert.Equal("sen(3,14)", Render(MathNotation.Brazilian));
            Assert.Equal("sin(3.14)", Render(MathNotation.International));
            Assert.Equal("sin(3,14)", Render(MathNotation.DecimalComma));
            return Task.CompletedTask;
        });

    [Fact]
    public Task GuideButtonsFitWithFortyPercentLongerLabels() =>
        BoardDriver.RunAsync(driver =>
        {
            var window = driver.Window;
            var dictionary = (ResourceDictionary)AvaloniaXamlLoader.Load(
                new Uri("avares://MGRWhiteboard/Assets/Strings.en.axaml"));
            var longer = new ResourceDictionary();
            foreach (object key in dictionary.Keys)
            {
                string value = (string)dictionary[key]!;
                longer[key] = value + " " + new string('á', (int)Math.Ceiling(value.Length * 0.4));
            }

            var resources = Application.Current!.Resources.MergedDictionaries;
            resources.Add(longer);
            try
            {
                for (int step = 0; step <= 2; step++)
                {
                    window.StartGuide(step);
                    window.UpdateLayout();
                    var panel = Assert.IsType<ScrollViewer>(window.OverlayContent);
                    Assert.True(panel.Extent.Width <= panel.Viewport.Width + 1);
                    var actions = panel.GetVisualDescendants().OfType<Button>().Where(b => b.Content is TextBlock).ToList();
                    Assert.NotEmpty(actions);
                    foreach (Button button in actions)
                    {
                        var label = (TextBlock)button.Content!;
                        Assert.True(label.Bounds.Width > 0 && label.Bounds.Width <= button.Bounds.Width);
                    }
                }
            }
            finally
            {
                resources.Remove(longer);
            }

            return Task.CompletedTask;
        });

    [Fact]
    public Task CorrectAndRestoreSeveralStrokesAfterReopening() =>
        BoardDriver.RunAsync(driver =>
        {
            driver.Key(Key.D);
            static Point[] Path(params (int X, int Y)[] points) => [.. points.Zip(points.Skip(1)).SelectMany(
                pair => Enumerable.Range(0, 21).Select(i => new Point(pair.First.X + ((pair.Second.X - pair.First.X) * i / 20.0),
                    pair.First.Y + ((pair.Second.Y - pair.First.Y) * i / 20.0))))];
            driver.DragOnBoard(Path((100, 100), (300, 100), (300, 220)));
            driver.DragOnBoard(Path((296, 226), (104, 222), (102, 106)));
            var history = driver.Window.History;
            ShapeItem shape = Assert.IsType<ShapeItem>(Assert.Single(history.Document.Items));
            Assert.Equal(2, shape.OriginalInk.Length);
            history.Execute(DocumentCommands.CorrectShape(history.Document, shape.Id, ShapePreset.Ellipse));
            using var file = new MemoryStream();
            BoardFile.Write(history.Document, file);
            file.Position = 0;
            var restored = new CommandHistory(BoardFile.Read(file));
            Assert.Equal(ShapeKind.Ellipse, Assert.IsType<ShapeItem>(Assert.Single(restored.Document.Items)).Kind);
            restored.Execute(DocumentCommands.CorrectShape(restored.Document, shape.Id, ShapePreset.Freehand));
            Assert.Empty(restored.Document.Items);
            // O formato de lousa grava as coordenadas de todos os traços com três casas decimais.
            Assert.Equal(shape.OriginalInk.SelectMany(s => s.Points).Select(p => p with
            {
                X = Math.Round(p.X, 3),
                Y = Math.Round(p.Y, 3),
            }), restored.Document.Strokes.SelectMany(s => s.Points));
            Assert.True(restored.Undo());
            Assert.Single(restored.Document.Items);
            Assert.True(restored.Redo());
            Assert.Equal(2, restored.Document.Strokes.Count);
            return Task.CompletedTask;
        });

    [Fact]
    public Task AnimationDoesNotDelayConversionOrReplayOnUndoAndRedo() =>
        BoardDriver.RunAsync(async driver =>
        {
            var window = driver.Window;
            window.StartGuide(3);
            int count = 0;
            window.Recognition.Converted += (_, expression) =>
            {
                Assert.Same(expression, window.History.Document.ExpressionFor(expression.Strokes.First()));
                count++;
            };
            driver.Write(ShapeClasses.Digit(2), 0, 0, 30);
            driver.Write(ShapeClasses.X, 26, 8, 16);
            driver.Write(ShapeClasses.Digit(3), 48, 0, 30);
            driver.Key(Key.Enter);
            await driver.SettleAsync();
            Assert.Equal(4, window.Settings.TutorialStep);
            Assert.Equal(1, count);
            window.StartGuide(5);
            driver.Key(Key.Z, RawInputModifiers.Control);
            Assert.Empty(window.History.Document.Expressions);
            Assert.Equal(6, window.Settings.TutorialStep);
            window.UpdateSettings(window.Settings with { Animation = ConversionAnimation.None });
            driver.Key(Key.Y, RawInputModifiers.Control);
            Assert.Single(window.History.Document.Expressions);
            Assert.Equal(1, count);
        });

    [Fact]
    public Task WelcomeOffersFocusAndReturnsToThePracticalGuide() =>
        BoardDriver.RunAsync(driver =>
        {
            var window = driver.Window;
            void Press(string key)
            {
                window.UpdateLayout();
                var button = window.OverlayContent!.GetVisualDescendants().OfType<Button>()
                    .Single(b => b.Content is TextBlock text && text.Text == (string?)Application.Current!.FindResource(key));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            window.ResumeGuide();
            Press("Guide.Skip");
            Press("Guide.Continue");
            Press("Guide.Start");
            Press("ContextMode.General");
            Press("Guide.Focus");
            Assert.IsType<HandwritingPanel>(window.OverlayContent);
            window.CloseOverlay();
            window.UpdateLayout();
            Assert.True(window.LessonCard.IsVisible);
            Assert.Equal(3, window.Settings.TutorialStep);
            Assert.Empty(window.History.Document.Strokes);
            window.StartGuide(7);
            var style = window.Board.PenStyle;
            window.SetPenStyle(style with { Width = style.Width + 1 });
            Assert.Equal(7, window.Settings.TutorialStep);
            window.SetPenStyle(window.Board.PenStyle with { ColorArgb = 0xff123456 });
            Assert.Equal(8, window.Settings.TutorialStep);
            window.StartGuide(9);
            window.SetLibraryOpen(true);
            Assert.False(window.LessonCard.IsVisible);
            Assert.Equal(10, window.Settings.TutorialStep);
            return Task.CompletedTask;
        });
}
