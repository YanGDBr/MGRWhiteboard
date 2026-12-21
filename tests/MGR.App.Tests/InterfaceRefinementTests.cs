using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Core.Items;

namespace MGR.App.Tests;

public sealed class InterfaceRefinementTests
{
    [Fact]
    public Task GuideFollowsScaledControlsAndTheLibrary() =>
        BoardDriver.RunAsync(driver =>
        {
            var window = driver.Window;
            window.StartGuide(3);
            foreach (var size in Enum.GetValues<HudSize>())
            {
                window.UpdateSettings(window.Settings with { HudSize = size });
                window.SetLibraryOpen(size == HudSize.Small);
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                var button = window.FormulaPenButton;
                var highlight = window.LessonHighlight;
                Assert.True(highlight.IsEffectivelyVisible);
                var top = button.TranslatePoint(default, window.LessonPointer);
                var end = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), window.LessonPointer);
                Assert.NotNull(top);
                Assert.NotNull(end);
                Assert.InRange(top.Value.X - highlight.Bounds.Left, 2, 6);
                Assert.InRange(top.Value.Y - highlight.Bounds.Top, 2, 6);
                Assert.InRange(highlight.Bounds.Right - end.Value.X, 2, 6);
                Assert.InRange(highlight.Bounds.Bottom - end.Value.Y, 2, 6);
            }

            driver.Snapshot("guide-focus.png");
            window.StartGuide(10);
            Assert.False(window.LessonHighlight.IsVisible);
            return Task.CompletedTask;
        });

    [Fact]
    public Task ShapePenCombinesThreeSeparateStrokesAndUndoRestoresTwo() =>
        BoardDriver.RunAsync(driver =>
        {
            driver.Key(Key.D);
            driver.DragOnBoard(new Point(110, 160), new Point(320, 164));
            driver.DragOnBoard(new Point(318, 161), new Point(268, 128));
            driver.DragOnBoard(new Point(270, 203), new Point(324, 164));
            var history = driver.Window.History;
            var arrow = Assert.IsType<ShapeItem>(Assert.Single(history.Document.Items));
            Assert.Equal(ShapeKind.Arrow, arrow.Kind);
            Assert.Equal(3, arrow.OriginalInk.Length);
            Assert.True(history.Undo());
            Assert.Equal(2, history.Document.Items.Count);
            Assert.True(history.Redo());
            Assert.Single(history.Document.Items);
            return Task.CompletedTask;
        });

    [Fact]
    public Task PreferencesPreviewAndDialogRespectTheCurrentTheme() =>
        BoardDriver.RunAsync(async driver =>
        {
            var window = driver.Window;
            window.Width = 1240;
            window.Height = 860;
            window.UpdateSettings(window.Settings with { Theme = ThemeMode.Dark, Language = "pt-BR" });
            window.StartGuide(0);
            window.UpdateLayout();
            driver.Snapshot("welcome-review.png");
            window.StartGuide(10);
            var panel = window.OpenPreferences();
            panel.NotationBox.SelectedIndex = (int)MathNotation.International;
            Assert.Equal("sin(1.5) + tan(0.2)", panel.NotationExample.Text);
            panel.NotationBox.SelectedIndex = (int)MathNotation.Brazilian;
            Assert.Equal("sen(1,5) + tg(0,2)", panel.NotationExample.Text);
            panel.AnimationBox.SelectedIndex = (int)ConversionAnimation.None;
            Assert.False(panel.AnimationSpeedBox.IsEnabled);
            Assert.False(panel.RepeatAnimation.IsVisible);
            panel.AnimationBox.SelectedIndex = (int)ConversionAnimation.Writing;
            Assert.Equal(BoardCanvas.MotionAllowed, panel.RepeatAnimation.IsVisible);
            window.UpdateLayout();
            driver.Snapshot("preferences-review.png");
            window.CloseOverlay();
            var dialog = new ConfirmDialog();
            dialog.BoardName.Text = "Exemplo.mgrwb";
            var answer = dialog.ShowDialog<UnsavedChoice>(window);
            dialog.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            using (var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize((int)dialog.Bounds.Width, (int)dialog.Bounds.Height)))
            {
                bitmap.Render(dialog);
                bitmap.Save(Path.Combine(AppContext.BaseDirectory, "artifacts", "save-review.png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
            }
            dialog.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(UnsavedChoice.Cancel, await answer);
        });
}
