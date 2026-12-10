using System.Runtime.InteropServices;

using Avalonia;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Esconder a resposta: o cartão cobre a escrita, abre com um clique e fecha pela etiqueta.</summary>
public sealed class CoverTests(ITestOutputHelper output)
{
    [Fact]
    public Task CoverHidesTheAnswerAndOpensWithAClick() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            board.DragOnBoard(new Point(150, 220), new Point(330, 220));
            board.DragOnBoard(new Point(150, 250), new Point(330, 250));
            board.Key(Key.L);
            board.DragOnBoard(new Point(120, 190), new Point(360, 190), new Point(360, 280), new Point(120, 280), new Point(120, 190));
            Assert.Equal(2, board.Window.Board.Selection.Count);

            CoverItem cover = Assert.IsType<CoverItem>(board.Window.CoverSelection());
            Assert.False(board.Window.Board.HasAnySelection);
            Assert.False(board.Window.Board.IsRevealed(cover.Id));
            Assert.True(Brightness(board, 240, 220) > 180, "a escrita aparece por cima do cartão fechado");

            // Um clique com a caneta abre o cartão (e não desenha nada).
            board.Key(Key.P);
            board.ClickOnBoard(new Point(240, 236));
            Assert.True(board.Window.Board.IsRevealed(cover.Id));
            Assert.Equal(2, board.Window.History.Document.Strokes.Count);
            Assert.True(Brightness(board, 240, 220) < 120, "a escrita não aparece com o cartão aberto");
            output.WriteLine(board.Snapshot("cover-open.png"));

            // A etiqueta fecha de novo.
            Point tab = board.Window.Board.BoardToScreen(new Point(cover.Placement.Left + 20, cover.Placement.Top - 14));
            board.ClickOnBoard(tab);
            Assert.False(board.Window.Board.IsRevealed(cover.Id));
            output.WriteLine(board.Snapshot("cover-closed.png"));

            // Com o laço, o clique seleciona o cartão; Delete o apaga e a escrita continua lá.
            board.Key(Key.L);
            board.ClickOnBoard(new Point(240, 236));
            Assert.Equal([cover.Id], board.Window.Board.SelectedItems);
            board.Key(Key.Delete);
            Assert.Empty(board.Window.History.Document.Items);
            Assert.Equal(2, board.Window.History.Document.Strokes.Count);
            return Task.CompletedTask;
        });

    private static double Brightness(BoardDriver board, double boardX, double boardY)
    {
        Dispatcher.UIThread.RunJobs();
        Point origin = board.Window.Board.TranslatePoint(new Point(0, 0), board.Window) ?? default;
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)board.Window.Bounds.Width, (int)board.Window.Bounds.Height));
        bitmap.Render(board.Window);
        byte[] pixel = new byte[4];
        IntPtr buffer = Marshal.AllocHGlobal(4);
        try
        {
            bitmap.CopyPixels(new PixelRect((int)(origin.X + boardX), (int)(origin.Y + boardY), 1, 1), buffer, 4, 4);
            Marshal.Copy(buffer, pixel, 0, 4);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return (pixel[0] + pixel[1] + pixel[2]) / 3.0;
    }
}
