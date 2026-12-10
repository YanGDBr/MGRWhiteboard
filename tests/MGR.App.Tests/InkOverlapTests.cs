using System.Runtime.InteropServices;

using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.Core.Geometry;

namespace MGR.App.Tests;

/// <summary>
/// Traço que volta por cima de si mesmo (ir e voltar sem soltar o botão, fechar um laço): a parte
/// sobreposta tem de continuar pintada, e não virar um buraco como se tivesse sido apagada.
/// </summary>
public sealed class InkOverlapTests(ITestOutputHelper output)
{
    private readonly ITestOutputHelper _output = output;

    [Fact]
    public Task StrokeThatGoesBackOverItselfStaysPainted() =>
        BoardDriver.RunAsync(board =>
        {
            // Vai para a direita e volta pelo mesmo caminho, tudo no mesmo traço.
            List<InkPoint> points = [];
            long time = 0;
            for (double x = 20; x <= 220; x += 4)
            {
                points.Add(new InkPoint(x, 30, time += 8));
            }

            for (double x = 220; x >= 60; x -= 4)
            {
                points.Add(new InkPoint(x, 30, time += 8));
            }

            StreamGeometry geometry = InkGeometry.Build(points, 8, finished: true);

            using var bitmap = new RenderTargetBitmap(new PixelSize(260, 60));
            using (DrawingContext context = bitmap.CreateDrawingContext())
            {
                context.FillRectangle(Brushes.White, new Rect(0, 0, 260, 60));
                context.DrawGeometry(Brushes.Black, null, geometry);
            }

            // No trecho de ida e volta (de 60 a 220) o traço tem de estar escuro.
            for (int x = 80; x <= 200; x += 20)
            {
                Assert.True(Brightness(bitmap, x, 30) < 80, $"x = {x}: o traço sumiu onde passou duas vezes");
            }

            return Task.CompletedTask;
        });

    [Fact]
    public Task GoingBackWhileDrawingDoesNotEraseTheInk() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.P);
            Point origin = board.Window.Board.TranslatePoint(new Point(0, 0), board.Window) ?? default;

            // Ainda com o botão apertado: ida até 400 e volta até 200 sobre a mesma linha.
            board.Window.MouseDown(origin + new Point(150, 300), MouseButton.Left);
            for (double x = 150; x <= 400; x += 4)
            {
                board.Window.MouseMove(origin + new Point(x, 300), RawInputModifiers.LeftMouseButton);
            }

            for (double x = 400; x >= 200; x -= 4)
            {
                board.Window.MouseMove(origin + new Point(x, 300), RawInputModifiers.LeftMouseButton);
            }

            AssertInked(board, origin, "durante o desenho");
            board.Window.MouseUp(origin + new Point(200, 300), MouseButton.Left);
            AssertInked(board, origin, "depois de soltar");
            return Task.CompletedTask;
        });

    [Fact]
    public Task OverlappingStrokesLook() =>
        BoardDriver.RunAsync(board =>
        {
            // Ida e volta, laços fechados, zigue-zague apertado e marca-texto passando duas vezes.
            board.Key(Key.P);
            board.DragOnBoard(new Point(60, 120), new Point(300, 120), new Point(120, 122), new Point(260, 118));
            board.DragOnBoard([.. Enumerable.Range(0, 90).Select(i => new Point(420 + (50 * Math.Cos(i * 0.09)), 130 + (50 * Math.Sin(i * 0.09))))]);
            board.DragOnBoard([.. Enumerable.Range(0, 24).Select(i => new Point(600 + (i * 8), i % 2 == 0 ? 90 : 160))]);
            board.DragOnBoard([.. Enumerable.Range(0, 60).Select(i => new Point(120 + (i * 3) + (40 * Math.Cos(i * 0.35)), 260 + (40 * Math.Sin(i * 0.35))))]);
            board.Key(Key.H);
            board.DragOnBoard(new Point(420, 260), new Point(760, 260), new Point(480, 266), new Point(700, 262));
            _output.WriteLine(board.Snapshot("ink-overlap.png"));
            return Task.CompletedTask;
        });

    private static void AssertInked(BoardDriver board, Point origin, string when)
    {
        Dispatcher.UIThread.RunJobs();
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)board.Window.Bounds.Width, (int)board.Window.Bounds.Height));
        bitmap.Render(board.Window);
        for (double x = 230; x <= 370; x += 35)
        {
            Point at = origin + new Point(x, 300);
            Assert.True(Brightness(bitmap, (int)at.X, (int)at.Y) < 120, $"{when}, x = {x}: o traço sumiu onde passou duas vezes");
        }
    }

    /// <summary>Brilho médio (0 a 255) de um pixel.</summary>
    private static double Brightness(Bitmap bitmap, int x, int y)
    {
        byte[] pixel = new byte[4];
        IntPtr buffer = Marshal.AllocHGlobal(4);
        try
        {
            bitmap.CopyPixels(new PixelRect(x, y, 1, 1), buffer, 4, 4);
            Marshal.Copy(buffer, pixel, 0, 4);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        return (pixel[0] + pixel[1] + pixel[2]) / 3.0;
    }
}
