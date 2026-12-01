using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Textos, imagens e formas na janela real (headless).</summary>
public sealed class ItemUiTests
{
    private readonly ITestOutputHelper _output;

    public ItemUiTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task TextToolCreatesAndEditsText() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.T);
            board.ClickOnBoard(new Point(100, 100));
            Assert.NotNull(board.Window.TextEditor);
            board.Window.TextEditor!.Text = "Lei de Ohm: U = R·i";
            board.Window.CommitTextEditing();

            TextItem text = Assert.IsType<TextItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.Equal("Lei de Ohm: U = R·i", text.Text);
            Assert.True(text.Placement.Width > 50);

            Point onText = board.Window.Board.BoardToScreen(new Point(text.Placement.CenterX, text.Placement.CenterY));
            board.ClickOnBoard(onText);
            Assert.Equal("Lei de Ohm: U = R·i", board.Window.TextEditor!.Text);
            board.Window.TextEditor.Text = "Lei de Ohm";
            board.Window.CommitTextEditing();

            Assert.Equal("Lei de Ohm", ((TextItem)board.Window.History.Document.Items.Single()).Text);
            return Task.CompletedTask;
        });

    [Fact]
    public Task TypedFormulaBecomesNotationAndInvalidTextKeepsTheEditorOpen() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.M);
            board.ClickOnBoard(new Point(120, 120));
            board.Window.TextEditor!.Text = "x^";
            board.Window.CommitTextEditing();
            Assert.NotNull(board.Window.TextEditor);
            Assert.Empty(board.Window.History.Document.Items);

            board.Window.TextEditor!.Text = "N_2 + 3H_2 <=> 2NH_3";
            board.Window.CommitTextEditing();

            TextItem formula = Assert.IsType<TextItem>(Assert.Single(board.Window.History.Document.Items));
            Assert.True(formula.IsFormula);
            Assert.True(formula.Placement.Width > 80);
            _output.WriteLine(board.Snapshot("typed-formula.png"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task ClickingElsewhereWithAnInvalidFormulaKeepsASingleEditor() =>
        BoardDriver.RunAsync(board =>
        {
            board.Key(Key.M);
            board.ClickOnBoard(new Point(120, 120));
            board.Window.TextEditor!.Text = "x^";

            board.ClickOnBoard(new Point(400, 260));

            Assert.Single(board.Window.Overlay.Children.OfType<Avalonia.Controls.TextBox>());
            Assert.Equal("x^", board.Window.TextEditor!.Text);
            Assert.Empty(board.Window.History.Document.Items);
            return Task.CompletedTask;
        });

    [Fact]
    public Task PastedImageCanBeResizedAndDeleted() =>
        BoardDriver.RunAsync(board =>
        {
            Assert.True(board.Window.AddImage(SamplePng(), ".png"));
            ImageItem image = Assert.IsType<ImageItem>(Assert.Single(board.Window.History.Document.Items));

            board.Key(Key.L);
            Point a = board.Window.Board.BoardToScreen(new Point(image.Placement.Left - 20, image.Placement.Top - 20));
            Point c = board.Window.Board.BoardToScreen(new Point(image.Placement.Right + 20, image.Placement.Bottom + 20));
            board.DragOnBoard(a, new Point(c.X, a.Y), c, new Point(a.X, c.Y), a + new Point(0, 1));
            Assert.Single(board.Window.Board.SelectedItems);

            // A alça fica no canto inferior direito da seleção (com 6 de folga); arrastar para dobrar o tamanho.
            Point handle = board.Window.Board.BoardToScreen(new Point(image.Placement.Right + 6, image.Placement.Bottom + 6));
            Point target = board.Window.Board.BoardToScreen(new Point(
                image.Placement.Left + (2 * (image.Placement.Width + 6)), image.Placement.Top + (2 * (image.Placement.Height + 6))));
            board.DragOnBoard(handle, target);

            var resized = (ImageItem)board.Window.History.Document.Items.Single();
            Assert.Equal(image.Placement.Width * 2, resized.Placement.Width, precision: 3);

            board.Key(Key.Delete);
            Assert.Empty(board.Window.History.Document.Items);
            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Single(board.Window.History.Document.Items);
            return Task.CompletedTask;
        });

    [Fact]
    public Task MixedBoardRenders() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.X, 0, 20, 24);
            board.Write(ShapeClasses.Digit(2), 28, 4, 16);
            board.Key(Key.Enter);
            await board.SettleAsync();
            CommandHistory history = board.Window.History;
            history.Execute(DocumentCommands.AddItem(new TextItem(ItemId.New(), "Parábola: y = x²", new Bounds(80, 40, 300, 66), 20, StrokeStyle.Default.ColorArgb)));
            history.Execute(DocumentCommands.AddItem(new ShapeItem(ItemId.New(), ShapeKind.Arrow, [(420, 160), (560, 160)], new StrokeStyle(0xFFE8A33D, 3))));
            history.Execute(DocumentCommands.AddItem(new ShapeItem(ItemId.New(), ShapeKind.Ellipse, [(650, 160), (700, 160), (650, 200)], StrokeStyle.Default)));
            history.Execute(DocumentCommands.AddItem(new ShapeItem(ItemId.New(), ShapeKind.Triangle, [(420, 330), (520, 230), (560, 330)], StrokeStyle.Default)));
            board.Window.AddImage(SamplePng(), ".png");
            _output.WriteLine(board.Snapshot("board-items.png"));
        });

    /// <summary>PNG de 60×30 gerado na hora (sem arquivos externos).</summary>
    private static byte[] SamplePng()
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(60, 30));
        using (DrawingContext context = bitmap.CreateDrawingContext())
        {
            context.FillRectangle(Brushes.SteelBlue, new Rect(0, 0, 60, 30));
            context.FillRectangle(Brushes.Orange, new Rect(10, 8, 40, 14));
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, PngBitmapEncoderOptions.Default);
        return stream.ToArray();
    }
}
