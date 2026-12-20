using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;

using MGR.App.Board;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Formas escolhidas no painel, preenchimento e troca de cor da seleção, na janela real.</summary>
public sealed class ShapePickerTests
{
    private readonly ITestOutputHelper _output;

    public ShapePickerTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task ChosenShapeIsDrawnByDraggingWithTheChosenFill() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            Assert.True(board.Window.ShapeOptions.IsVisible);
            Assert.True(board.Window.FillOptions.IsVisible);
            board.Window.SetShapePreset(ShapePreset.RightTriangle);
            board.Window.SetShapeFill(FillStyle.Light);
            board.DragOnBoard(new Point(100, 100), new Point(260, 220));

            ShapeItem triangle = Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal(ShapeKind.Triangle, triangle.Kind);
            Assert.Equal(FillStyle.Light, triangle.Fill);
            Assert.Equal((ShapePreset.RightTriangle, FillStyle.Light), (board.Window.Settings.ShapePreset, board.Window.Settings.ShapeFill));

            // O desenho livre continua reconhecendo, agora com o preenchimento escolhido.
            board.Window.SetShapePreset(ShapePreset.Freehand);
            var random = new Random(5);
            board.DragOnBoard([.. Enumerable.Range(0, 49).Select(i =>
            {
                double t = 2 * Math.PI * i / 48;
                return new Point(500 + (70 * Math.Cos(t)) + random.NextDouble(), 250 + (70 * Math.Sin(t)) + random.NextDouble());
            })]);
            ShapeItem circle = (ShapeItem)board.Window.History.Document.Items[^1];
            Assert.Equal((ShapeKind.Ellipse, FillStyle.Light), (circle.Kind, circle.Fill));
            return Task.CompletedTask;
        });

    [Fact]
    public Task PanelColorsAndFillChangeTheSelection() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.G);
            board.Window.SetShapePreset(ShapePreset.Hexagon);
            board.DragOnBoard(new Point(100, 100), new Point(220, 220));
            board.Key(Key.P);
            board.DragOnBoard(new Point(300, 150), new Point(420, 160));
            uint penColor = board.Window.Settings.PenColor;

            board.Key(Key.A, RawInputModifiers.Control);
            Assert.True(board.Window.PenPanel.IsVisible);
            Assert.True(board.Window.FillOptions.IsVisible);

            // Clicar no vermelho do painel pinta a seleção, sem mudar a cor da caneta.
            Button red = board.Window.PenColors.Children.OfType<Button>().First(b => b.IsVisible && ToolTip.GetTip(b) as string == "Vermelho");
            red.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            board.Window.SetShapeFill(FillStyle.Solid);

            ShapeItem hexagon = Assert.Single(board.Window.History.Document.Items.OfType<ShapeItem>());
            Assert.Equal((0xFFD93B3Bu, FillStyle.Solid), (hexagon.Style.ColorArgb, hexagon.Fill));
            Assert.Equal(0xFFD93B3Bu, Assert.Single(board.Window.History.Document.Strokes).Style.ColorArgb);
            Assert.Equal(penColor, board.Window.Settings.PenColor);
            Assert.Equal(FillStyle.None, board.Window.Settings.ShapeFill);

            // Sem seleção, somem a cor e a espessura (ficam só as variantes de Selecionar, Mão e laser).
            board.Window.Board.ClearSelection();
            Assert.False(board.Window.StyleRow.IsVisible);
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ShapesAndSolidsLook(bool dark) =>
        BoardDriver.RunAsync(board =>
        {
            board.Window.UpdateSettings(board.Window.Settings with { Theme = dark ? MGR.App.Settings.ThemeMode.Dark : MGR.App.Settings.ThemeMode.Light });
            board.Key(Key.G);
            ShapePreset[] presets = [.. Enumerable.Range(1, 12).Select(i => (ShapePreset)i)];
            for (int i = 0; i < presets.Length; i++)
            {
                board.Window.SetShapePreset(presets[i]);
                board.Window.SetShapeFill((FillStyle)(i % 3));
                board.Window.SetPenStyle(board.Window.Board.PenStyle with { ColorArgb = MainWindow.PenColorChoices[1 + (i % 5)].Argb });
                double left = 20 + ((i % 6) * 140), top = 70 + ((i / 6) * 110);
                board.DragOnBoard(new Point(left, top), new Point(left + 100, top + 80));
            }

            board.Key(Key.S);
            SolidKind[] solids = [SolidKind.Cube, SolidKind.Cylinder, SolidKind.Pyramid, SolidKind.Sphere];
            for (int i = 0; i < solids.Length; i++)
            {
                board.Window.SetSolidKind(solids[i]);
                board.Window.SetShapeFill(i % 2 == 0 ? FillStyle.Solid : FillStyle.Light);
                double left = 40 + (i * 200);
                board.DragOnBoard(new Point(left, 300), new Point(left + 110, 400));
            }

            _output.WriteLine(board.Snapshot(dark ? "shapes-fill-dark.png" : "shapes-fill.png"));
            board.Key(Key.G);
            _output.WriteLine(board.Snapshot(dark ? "shapes-panel-dark.png" : "shapes-panel.png"));
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            return Task.CompletedTask;
        });
}
