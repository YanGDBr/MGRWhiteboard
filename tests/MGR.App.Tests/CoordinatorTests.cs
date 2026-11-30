using Avalonia.Input;

using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Cenários de tempo e histórico do coordenador, na janela real (headless).</summary>
public sealed class CoordinatorTests
{
    [Fact]
    public Task EqualsCompletedAfterAPauseBecomesEquals() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.EqualsSign, 0, 0, 30, strokeIndex: 0);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Assert.Equal(["−"], board.Expressions());

            board.Write(ShapeClasses.EqualsSign, 0, 0, 30, strokeIndex: 1);
            board.Key(Key.Enter);
            await board.SettleAsync();

            Assert.Equal(["="], board.Expressions());
        });

    [Fact]
    public Task UndoingAConversionIsNotUndoneByAutomaticReconversion() =>
        BoardDriver.RunAsync(
            async board =>
            {
                board.Write(ShapeClasses.Digit(2), 0, 0, 30);
                board.Key(Key.Enter);
                await board.SettleAsync();
                Assert.Equal(["2"], board.Expressions());

                board.Key(Key.Z, RawInputModifiers.Control);
                await BoardDriver.WaitAsync(TimeSpan.FromMilliseconds(400));
                await board.SettleAsync();

                Assert.Empty(board.Expressions());
                Assert.True(board.Window.History.CanRedo);
            },
            idleDelay: TimeSpan.FromMilliseconds(100));

    [Fact]
    public Task UndoWhileAnAnalysisIsRunningIsNotReconverted() =>
        BoardDriver.RunAsync(
            async board =>
            {
                board.Write(ShapeClasses.Digit(2), 0, 0, 30);
                board.Key(Key.Enter);
                await board.SettleAsync();
                MGR.Core.Geometry.Bounds area = board.Window.History.Document.Expressions.Single().InkBounds;

                // Uma nova análise da mesma região começa e, antes de o resultado chegar, a pessoa desfaz.
                board.Window.Recognition.MarkPending(area);
                board.Window.Recognition.ConvertNow();
                board.Key(Key.Z, RawInputModifiers.Control);
                await board.SettleAsync();
                await BoardDriver.WaitAsync(TimeSpan.FromMilliseconds(400));
                await board.SettleAsync();

                Assert.Empty(board.Expressions());
                Assert.True(board.Window.History.CanRedo);
            },
            idleDelay: TimeSpan.FromMilliseconds(100));

    [Fact]
    public Task ConvertNowAlsoConvertsInkRestoredByHistory() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(3), 0, 0, 30);
            board.Key(Key.Z, RawInputModifiers.Control);
            board.Key(Key.Y, RawInputModifiers.Control);

            board.Key(Key.Enter);
            await board.SettleAsync();

            Assert.Equal(["3"], board.Expressions());
        });

    [Fact]
    public Task IdleTimerConvertsAfterAPause() =>
        BoardDriver.RunAsync(
            async board =>
            {
                board.Write(ShapeClasses.Digit(7), 0, 0, 30);
                await BoardDriver.WaitAsync(TimeSpan.FromMilliseconds(400));
                await board.SettleAsync();

                Assert.Equal(["7"], board.Expressions());
            },
            idleDelay: TimeSpan.FromMilliseconds(150));

    [Fact]
    public Task ErasingTheExponentKeepsTheBase() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.X, 0, 20, 24);
            board.Write(ShapeClasses.Digit(2), 28, 4, 16);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Assert.Equal(["x^{2}"], board.Expressions());

            Avalonia.Point exponent = board.Window.Board.GlyphCenters().Single(g => g.Text == "2").Center;
            board.Key(Key.E);
            board.ClickOnBoard(exponent);
            board.Key(Key.Enter);
            await board.SettleAsync();

            Assert.Equal(["x"], board.Expressions());
        });
}
