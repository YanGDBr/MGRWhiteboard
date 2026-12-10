using Avalonia.Controls;
using Avalonia.Interactivity;

using MGR.Core.Commands;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Mais cores: painel com tons, código digitado e cores recentes.</summary>
public sealed class CustomColorTests(ITestOutputHelper output)
{
    [Fact]
    public Task MoreColorsPanelLooks() =>
        BoardDriver.RunAsync(board =>
        {
            board.Window.ChooseCustomColor(MainWindow.MoreColors[16]);
            board.Window.ChooseCustomColor(MainWindow.MoreColors[23]);
            board.Window.MoreColorsButton.Flyout!.ShowAt(board.Window.MoreColorsButton);
            output.WriteLine(board.Snapshot("more-colors.png"));
            board.Window.MoreColorsButton.Flyout.Hide();
            return Task.CompletedTask;
        });

    [Fact]
    public Task PanelColorsAndTypedCodesBecomeThePenColor() =>
        BoardDriver.RunAsync(board =>
        {
            board.Window.ChooseCustomColor(MainWindow.MoreColors[4]);
            Assert.Equal(MainWindow.MoreColors[4], board.Window.Board.PenStyle.ColorArgb);
            Assert.Contains("selected", board.Window.MoreColorsButton.Classes);

            Assert.False(board.Window.ApplyHexColor("#12345"));
            Assert.True(board.Window.ApplyHexColor("1e90ff"));
            Assert.Equal(0xFF1E90FFu, board.Window.Board.PenStyle.ColorArgb);

            // As recentes: a última primeiro, sem repetir, e guardadas nas preferências.
            board.Window.ChooseCustomColor(MainWindow.MoreColors[4]);
            Assert.Equal([MainWindow.MoreColors[4], 0xFF1E90FFu], board.Window.Settings.RecentColors);

            // Uma cor fixa desmarca o botão de mais cores.
            board.Window.ChooseCustomColor(MainWindow.PenColorChoices[1].Argb);
            Assert.DoesNotContain("selected", board.Window.MoreColorsButton.Classes);
            Assert.Equal(2, board.Window.Settings.RecentColors.Length);
            return Task.CompletedTask;
        });

    [Fact]
    public Task CustomColorRestylesTheSelection() =>
        BoardDriver.RunAsync(board =>
        {
            var shape = new ShapeItem(ItemId.New(), ShapeKind.Rectangle, [(300, 200), (400, 200), (400, 300), (300, 300)], StrokeStyle.Default);
            board.Window.History.Execute(DocumentCommands.AddItem(shape));
            board.Key(Avalonia.Input.Key.L);
            board.ClickOnBoard(board.Window.Board.BoardToScreen(new Avalonia.Point(350, 250)));
            uint pen = board.Window.Board.PenStyle.ColorArgb;

            board.Window.ApplyHexColor("#0E7490");

            Assert.Equal(0xFF0E7490u, Assert.IsType<ShapeItem>(Assert.Single(board.Window.History.Document.Items)).Style.ColorArgb);
            Assert.Equal(pen, board.Window.Board.PenStyle.ColorArgb);
            return Task.CompletedTask;
        });
}
