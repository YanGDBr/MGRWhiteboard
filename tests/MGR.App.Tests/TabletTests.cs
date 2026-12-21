using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Ink;

namespace MGR.App.Tests;

/// <summary>Eventos de caneta e toque na janela de teste, sem exigir uma mesa conectada.</summary>
public sealed class TabletTests
{
    private static void Contact(Control area, IPointer pointer, Point at, float pressure,
        PointerUpdateKind kind, RawInputModifiers extra = RawInputModifiers.None)
    {
        var host = TopLevel.GetTopLevel(area)!;
        var position = area.TranslatePoint(at, host)!.Value;
        var flags = kind == PointerUpdateKind.LeftButtonReleased ? extra : extra | RawInputModifiers.LeftMouseButton;
        var properties = new PointerPointProperties(flags, kind, 0, pressure, 0, 0);
        PointerEventArgs e = kind switch
        {
            PointerUpdateKind.LeftButtonPressed => new PointerPressedEventArgs(area, pointer, host, position, 1, properties, KeyModifiers.None, 1),
            PointerUpdateKind.LeftButtonReleased => new PointerReleasedEventArgs(area, pointer, host, position, 30, properties, KeyModifiers.None, MouseButton.Left),
            _ => new PointerEventArgs(InputElement.PointerMovedEvent, area, pointer, host, position, 15, properties, KeyModifiers.None),
        };
        area.RaiseEvent(e);
    }

    private static void Draw(Control area, IPointer pointer, RawInputModifiers extra = RawInputModifiers.None)
    {
        Contact(area, pointer, new Point(20, 50), 0.2f, PointerUpdateKind.LeftButtonPressed, extra);
        Contact(area, pointer, new Point(100, 70), 0.85f, PointerUpdateKind.Other, extra);
        Contact(area, pointer, new Point(100, 70), 0, PointerUpdateKind.LeftButtonReleased, extra);
    }

    [Fact]
    public Task PenOvertakesAPalmAndKeepsTheLastPositionOfAQuickStroke() =>
        BoardDriver.RunAsync(driver =>
        {
            var board = driver.Window.Board;
            using var touch = new Pointer(607, PointerType.Touch, true);
            using var pen = new Pointer(608, PointerType.Pen, true);
            Contact(board, touch, new Point(120, 220), 0.5f, PointerUpdateKind.LeftButtonPressed);
            Contact(board, pen, new Point(80, 110), 0.45f, PointerUpdateKind.LeftButtonPressed);
            Contact(board, touch, new Point(150, 230), 0, PointerUpdateKind.LeftButtonReleased);
            Contact(board, pen, new Point(160, 130), 0, PointerUpdateKind.LeftButtonReleased);
            var stroke = Assert.Single(driver.Window.History.Document.Strokes);
            Assert.Equal(2, stroke.Points.Length);
            Assert.Equal(80, stroke.Points[1].X - stroke.Points[0].X, 5);
            Assert.All(stroke.Points, p => Assert.Equal(0.45f, p.Pressure));
            return Task.CompletedTask;
        });

    [Fact]
    public Task PalmCannotChangeOrEndAPenStroke() =>
        BoardDriver.RunAsync(driver =>
        {
            var board = driver.Window.Board;
            using var pen = new Pointer(601, PointerType.Pen, true);
            using var touch = new Pointer(602, PointerType.Touch, true);
            Contact(board, pen, new Point(80, 110), 0.15f, PointerUpdateKind.LeftButtonPressed);
            Draw(board, touch);
            Contact(board, pen, new Point(160, 130), 0.9f, PointerUpdateKind.Other);
            Contact(board, pen, new Point(160, 130), 0, PointerUpdateKind.LeftButtonReleased);
            var stroke = Assert.Single(driver.Window.History.Document.Strokes);
            Assert.Equal(StrokeKind.Formula, stroke.Kind);
            Assert.Equal(2, stroke.Points.Length);
            Assert.Equal(0.15f, stroke.Points[0].Pressure);
            Assert.Equal(0.9f, stroke.Points[1].Pressure);
            return Task.CompletedTask;
        });

    [Theory]
    [InlineData(RawInputModifiers.PenEraser)]
    [InlineData(RawInputModifiers.PenInverted)]
    public Task HardwareEraserIsTemporaryAndUndoable(RawInputModifiers eraser) =>
        BoardDriver.RunAsync(driver =>
        {
            var board = driver.Window.Board;
            board.Tool = BoardTool.FreePen;
            using var pen = new Pointer(603, PointerType.Pen, true);
            Draw(board, pen);
            var history = driver.Window.History;
            var stroke = Assert.Single(history.Document.Strokes);
            Draw(board, pen, eraser);
            Assert.Empty(history.Document.Strokes);
            Assert.Equal(BoardTool.FreePen, board.Tool);
            Assert.True(history.Undo());
            Assert.Equal(stroke.Points.ToArray(), Assert.Single(history.Document.Strokes).Points.ToArray());
            Draw(board, pen);
            Assert.Equal(2, history.Document.Strokes.Count);
            return Task.CompletedTask;
        });

    [Fact]
    public Task TabletSettingsAlsoApplyToHandwritingAndDoNotDisableTheMouse() =>
        BoardDriver.RunAsync(driver =>
        {
            var window = driver.Window;
            var panel = window.OpenPreferences();
            Assert.True(panel.PressureCheck.IsChecked);
            Assert.False(panel.IgnoreTouchCheck.IsChecked);
            panel.IgnoreTouchCheck.IsChecked = true;
            panel.PressureCheck.IsChecked = false;
            window.CloseOverlay();
            using var pen = new Pointer(604, PointerType.Pen, true);
            using var touch = new Pointer(605, PointerType.Touch, true);
            Draw(window.Board, touch);
            Assert.Empty(window.History.Document.Strokes);
            Draw(window.Board, pen);
            Assert.All(Assert.Single(window.History.Document.Strokes).Points, point => Assert.Null(point.Pressure));
            driver.DragOnBoard(new Point(230, 125), new Point(260, 160));
            Assert.Equal(2, window.History.Document.Strokes.Count);
            window.UpdateSettings(window.Settings with { PenPressure = true });
            var pad = window.OpenHandwritingProfile().TeachPad;
            window.UpdateLayout();
            Draw(pad, touch);
            Assert.True(pad.IsEmpty);
            Draw(pad, pen);
            Assert.Equal(0.85f, Assert.Single(pad.Strokes)[^1].Pressure);
            return Task.CompletedTask;
        });

    [Fact]
    public Task LostCaptureDoesNotJoinTheNextStrokeOrCommitAnUnfinishedErase() =>
        BoardDriver.RunAsync(driver =>
        {
            var board = driver.Window.Board;
            using var pen = new Pointer(606, PointerType.Pen, true);
            Contact(board, pen, new Point(30, 340), 0.4f, PointerUpdateKind.LeftButtonPressed);
            pen.Capture(null);
            Draw(board, pen);
            var strokes = driver.Window.History.Document.Strokes;
            Assert.Equal(2, Assert.Single(strokes).Points.Length);
            Contact(board, pen, new Point(20, 50), 0.8f, PointerUpdateKind.LeftButtonPressed, RawInputModifiers.PenEraser);
            pen.Capture(null);
            Draw(board, pen);
            Assert.Equal(2, driver.Window.History.Document.Strokes.Count);
            return Task.CompletedTask;
        });
}
