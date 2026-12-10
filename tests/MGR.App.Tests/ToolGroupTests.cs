using Avalonia.Input;
using Avalonia.Interactivity;

using MGR.App.Board;

namespace MGR.App.Tests;

/// <summary>Barra enxuta: grupos que lembram a última ferramenta e variantes no painel.</summary>
public sealed class ToolGroupTests(ITestOutputHelper output)
{
    [Fact]
    public Task GroupsRememberTheLastToolAndShowTheirVariants() =>
        BoardDriver.RunAsync(board =>
        {
            // A tecla escolhe a variante; o botão do grupo fica marcado e passa a mostrá-la.
            board.Key(Key.P);
            Assert.True(board.Window.PenGroupButton.IsChecked);
            Assert.True(board.Window.PenVariants.IsVisible);
            Assert.False(board.Window.DrawVariants.IsVisible);
            output.WriteLine(board.Snapshot("toolbar-pens.png"));

            board.Key(Key.Q);
            Assert.True(board.Window.DrawGroupButton.IsChecked);
            Assert.False(board.Window.PenGroupButton.IsChecked);
            output.WriteLine(board.Snapshot("toolbar-draw.png"));

            // O botão do grupo volta à última caneta usada (a livre), não à primeira.
            board.Window.PenGroupButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Assert.Equal(BoardTool.FreePen, board.Window.Board.Tool);

            // As variantes do painel escolhem direto.
            board.Window.HighlighterButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Assert.Equal(BoardTool.Highlighter, board.Window.Board.Tool);
            Assert.Contains("Marca-texto", Avalonia.Controls.ToolTip.GetTip(board.Window.PenGroupButton) as string, StringComparison.Ordinal);

            board.Key(Key.L);
            Assert.False(board.Window.PenPanel.IsVisible);
            return Task.CompletedTask;
        });
}
