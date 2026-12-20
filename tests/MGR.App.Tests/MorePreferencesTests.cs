using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Recognition.SecondOpinion;
using MGR.Recognition.Shapes;
using MGR.Rendering.Ink;

namespace MGR.App.Tests;

/// <summary>Opções novas: estilo do traço, estabilizador, papel, fundo, roda, encaixe, converter sozinho e tamanho da interface.</summary>
public sealed class MorePreferencesTests(ITestOutputHelper output)
{
    [Fact]
    public Task EveryStrokeLookDrawsAndCalligraphyFollowsTheNib() =>
        BoardDriver.RunAsync(board =>
        {
            List<InkPoint> line = [.. Enumerable.Range(0, 40).Select(i => new InkPoint(i * 3, 0, i * 8))];
            foreach (InkLook look in Enum.GetValues<InkLook>())
            {
                Assert.False(InkGeometry.Build(line, 3, finished: true, look, 0.5).Bounds.Width <= 0, look.ToString());
            }

            // A pena a 40°: andando nessa direção o traço é fino; de través, grosso.
            double Area(double degrees)
            {
                double a = degrees * Math.PI / 180;
                List<InkPoint> stroke = [.. Enumerable.Range(0, 40).Select(i => new InkPoint(i * 3 * Math.Cos(a), -i * 3 * Math.Sin(a), i * 8))];
                // Soma das áreas dos trechos (todos no mesmo sentido).
                return InkGeometry.CalligraphyQuads(stroke, 3, 0).Sum(quad =>
                {
                    Assert.True(InkGeometry.SignedArea(quad) >= 0);
                    return InkGeometry.SignedArea(quad);
                });
            }

            Assert.True(Area(-50) > 4 * Area(40), $"{Area(-50):F0} x {Area(40):F0}");
            return Task.CompletedTask;
        });

    [Fact]
    public Task InkAndCurveChoicesReachTheBoardAndAreSaved() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesPanel preferences = board.Window.OpenPreferences();

            // Cada tinta tem um cartão com prévia, e cada técnica um botão.
            Assert.Equal(Enum.GetValues<InkLook>().Length, preferences.InkLookBox.ItemCount);
            Assert.Equal(Enum.GetValues<InkCurve>().Length, preferences.CurveBox.ItemCount);

            preferences.InkLookBox.SelectedIndex = Array.IndexOf(Enum.GetValues<InkLook>(), InkLook.GoogleInk);
            preferences.CurveBox.SelectedIndex = Array.IndexOf(PreferencesPanel.Curves, InkCurve.BSpline);
            BoardCanvas canvas = board.Window.Board;
            Assert.Equal((InkLook.GoogleInk, InkCurve.BSpline), (canvas.InkLook, canvas.InkCurve));
            Assert.True(preferences.CurveRow.IsEnabled);

            // Na tinta Exata a técnica não muda nada, então a escolha fica desativada.
            preferences.InkLookBox.SelectedIndex = Array.IndexOf(Enum.GetValues<InkLook>(), InkLook.Exact);
            Assert.False(preferences.CurveRow.IsEnabled);

            string path = Path.Combine(Path.GetTempPath(), $"mgr-prefs-{Guid.NewGuid():N}.json");
            try
            {
                AppSettingsStore.Save(board.Window.Settings, path);
                Assert.Equal(InkCurve.BSpline, AppSettingsStore.Load(path).InkCurve);

                // Um valor desconhecido no arquivo volta para a automática.
                Assert.Equal(InkCurve.Automatic, (board.Window.Settings with { InkCurve = (InkCurve)99 }).Sanitized().InkCurve);
            }
            finally
            {
                File.Delete(path);
            }

            preferences.Close();
            return Task.CompletedTask;
        });

    [Fact]
    public void OldPreferencesMoveOnceToTheCombinedEngine()
    {
        string path = Path.Combine(Path.GetTempPath(), $"mgr-prefs-{Guid.NewGuid():N}.json");
        try
        {
            // Arquivo de antes da versão dos padrões, com o motor do app e sem o experimental.
            File.WriteAllText(path, """{ "engine": "app", "experimentalRecognition": false, "penWidth": 3 }""");
            AppSettings migrated = AppSettingsStore.Load(path);
            Assert.Equal(RecognitionEngine.Combined, migrated.Engine);
            Assert.True(migrated.ExperimentalRecognition);
            Assert.Equal(3, migrated.PenWidth);

            // A tecla V da Física vai para Selecionar; a Física fica com o Y.
            File.WriteAllText(path, """{ "toolKeys": { "physics": "V", "eraser": "E" } }""");
            AppSettings keys = AppSettingsStore.Load(path);
            Assert.Equal(Avalonia.Input.Key.V, keys.ToolKeys[BoardTool.Select]);
            Assert.Equal(Avalonia.Input.Key.Y, keys.ToolKeys[BoardTool.Physics]);

            // Depois de gravado com a versão nova, a escolha da pessoa vale.
            AppSettingsStore.Save(migrated with { Engine = RecognitionEngine.App, ExperimentalRecognition = false }, path);
            AppSettings chosen = AppSettingsStore.Load(path);
            Assert.Equal(RecognitionEngine.App, chosen.Engine);
            Assert.False(chosen.ExperimentalRecognition);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public Task TheMainRecognitionEngineCanBeChosenAndIsSaved() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesPanel preferences = board.Window.OpenPreferences();
            Assert.Equal(Enum.GetValues<RecognitionEngine>().Length, preferences.EngineBox.ItemCount);
            // O combinado com a revisão experimental é o padrão.
            Assert.Equal(RecognitionEngine.Combined, board.Window.Settings.Engine);
            Assert.True(board.Window.Settings.RecognitionOptions.Experimental);

            preferences.EngineBox.SelectedIndex = Array.IndexOf(PreferencesPanel.Engines, RecognitionEngine.Ink2Latex);
            Assert.Equal(RecognitionEngine.Ink2Latex, board.Window.Settings.Engine);

            string path = Path.Combine(Path.GetTempPath(), $"mgr-prefs-{Guid.NewGuid():N}.json");
            try
            {
                AppSettingsStore.Save(board.Window.Settings, path);
                Assert.Equal(RecognitionEngine.Ink2Latex, AppSettingsStore.Load(path).Engine);
                Assert.True(AppSettingsStore.Load(path).ExperimentalRecognition);
                preferences.ExperimentalCheck.IsChecked = false;
                Assert.False(board.Window.Settings.RecognitionOptions.Experimental);

                // Um valor desconhecido no arquivo volta para o padrão.
                Assert.Equal(RecognitionEngine.Combined, (board.Window.Settings with { Engine = (RecognitionEngine)99 }).Sanitized().Engine);
            }
            finally
            {
                File.Delete(path);
            }

            preferences.Close();
            return Task.CompletedTask;
        });

    [Fact]
    public Task PreferencesReachTheBoardAndTheInterface() =>
        BoardDriver.RunAsync(board =>
        {
            PreferencesPanel preferences = board.Window.OpenPreferences();
            preferences.InkLookBox.SelectedIndex = Array.IndexOf(Enum.GetValues<InkLook>(), InkLook.Calligraphy);
            preferences.StabilizerSlider.Value = 0.8;
            preferences.PaperBox.SelectedIndex = 1;
            preferences.PatternSizeBox.SelectedIndex = 2;
            preferences.WheelSpeedBox.SelectedIndex = 2;
            preferences.HudBox.SelectedIndex = 3;
            preferences.SnapCheck.IsChecked = false;
            preferences.AutoConvertCheck.IsChecked = false;

            BoardCanvas canvas = board.Window.Board;
            Assert.Equal(InkLook.Calligraphy, canvas.InkLook);
            Assert.Equal(0.8, canvas.Stabilizer, 6);
            Assert.Equal(PaperColor.Cream, canvas.Paper);
            Assert.Equal(1.5, canvas.PatternScale);
            Assert.Equal(WheelSpeed.Fast, canvas.WheelSpeed);
            Assert.False(canvas.SnapToGuides);
            Assert.False(board.Window.Recognition.AutoConvert);
            Assert.False(preferences.DelaySlider.IsEnabled);
            Assert.Equal(1.3, Assert.IsType<ScaleTransform>(board.Window.BottomPanel.RenderTransform).ScaleX, 6);
            Assert.Equal(new RelativePoint(0.5, 1, RelativeUnit.Relative), board.Window.BottomPanel.RenderTransformOrigin);

            // A roda rápida anda o dobro (com o painel fechado, que cobre a lousa).
            preferences.Close();
            Point start = canvas.ViewOrigin;
            board.Wheel(new Point(300, 200), new Vector(0, -1));
            Assert.Equal(start.Y + 120, canvas.ViewOrigin.Y, 3);

            // Tudo volta salvo e aberto do mesmo jeito.
            string path = Path.Combine(Path.GetTempPath(), $"mgr-prefs-{Guid.NewGuid():N}.json");
            try
            {
                AppSettingsStore.Save(board.Window.Settings, path);
                AppSettings loaded = AppSettingsStore.Load(path);
                Assert.Equal((InkLook.Calligraphy, 0.8, PaperColor.Cream, HudSize.ExtraLarge, false, false),
                    (loaded.InkLook, loaded.Stabilizer, loaded.Paper, loaded.HudSize, loaded.SnapToGuides, loaded.AutoConvert));
            }
            finally
            {
                File.Delete(path);
            }

            board.Key(Key.P);
            board.DragOnBoard([.. Enumerable.Range(0, 50).Select(i => new Point(120 + (i * 6), 200 + (30 * Math.Sin(i * 0.4))))]);
            output.WriteLine(board.Snapshot("prefs-calligraphy-cream-hud.png"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task WithAutoConvertOffOnlyEnterConverts() =>
        BoardDriver.RunAsync(
            async board =>
            {
                // Ligado (o padrão): converte sozinho depois do tempo parado.
                board.Write(ShapeClasses.Digit(2), 40, 40, 30);
                await BoardDriver.WaitAsync(TimeSpan.FromMilliseconds(400));
                await board.SettleAsync();
                Assert.Single(board.Window.History.Document.Expressions);

                // Desligado: a escrita nova espera o Enter, com o mesmo tempo parado.
                board.Window.UpdateSettings(board.Window.Settings with { AutoConvert = false });
                board.Window.Recognition.IdleDelay = TimeSpan.FromMilliseconds(100);
                board.Write(ShapeClasses.Digit(3), 400, 40, 30);
                await BoardDriver.WaitAsync(TimeSpan.FromMilliseconds(400));
                await board.SettleAsync();
                Assert.Single(board.Window.History.Document.Expressions);

                board.Key(Key.Enter);
                await board.SettleAsync();
                Assert.Equal(2, board.Window.History.Document.Expressions.Count);
            },
            idleDelay: TimeSpan.FromMilliseconds(100));

    [Fact]
    public Task SnappingCanBeTurnedOff() =>
        BoardDriver.RunAsync(board =>
        {
            board.Window.UpdateSettings(board.Window.Settings with { Background = BoardBackground.Grid, SnapToGuides = false });
            board.Key(Key.G);
            board.Window.SetShapePreset(ShapePreset.Rectangle);
            board.DragOnBoard(new Point(101, 99), new Point(171, 147));
            var placed = Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(101, placed.Points.Min(p => p.X), 6);
            return Task.CompletedTask;
        });
}
