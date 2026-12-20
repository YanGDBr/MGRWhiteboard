using System.Collections.Immutable;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition;
using MGR.Recognition.Layout;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

public sealed class DoubtTests
{
    [Fact]
    public Task DirectConversionMarksOnlyTheUncertainSymbol() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board);

            Assert.Equal(["237"], board.Expressions());
            Assert.Empty(board.Window.Recognition.Suggestions);
            SymbolHypothesis doubt = Assert.Single(PendingDoubts(board));
            Assert.Equal("3", doubt.BestShape);
            Assert.Equal(board.Window.History.Document.Strokes.OrderBy(s => s.Bounds.Left).ElementAt(1).Id,
                Assert.Single(doubt.StrokeIds));
        });

    [Fact]
    public Task ScribbleStaysAsInkEvenWithAnAlternativeOverTheFloor() =>
        BoardDriver.RunAsync(async board =>
        {
            board.DragOnBoard(new Point(100, 120), new Point(140, 115), new Point(103, 132),
                new Point(145, 139), new Point(104, 149), new Point(140, 151));
            Stroke scribble = Assert.Single(board.Window.History.Document.Strokes);
            await Recognize(board, new Dictionary<InkPoint, ImmutableArray<ShapeCandidate>>
            {
                [scribble.Points[0]] = [Candidate(ShapeCandidate.Junk, 0.65), Candidate("3", 0.27)],
            });

            Assert.Empty(board.Expressions());
            Assert.Same(scribble, Assert.Single(board.Window.History.Document.Strokes));
        });

    [Theory]
    [InlineData(0.2, 1, true)]
    [InlineData(0.19, 1, false)]
    [InlineData(0.48, 2, false)]
    public Task DirectConversionAppliesTheProbabilityAndDoubtLimits(double probability, int doubts, bool converts) =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board, probability, doubts);

            Assert.Equal(converts, board.Expressions().Length == 1);
            Assert.Equal(converts ? doubts : 0, PendingDoubts(board).Count);
            Assert.Equal(converts ? 0 : 1, board.Window.Recognition.Suggestions.Count);
        });

    [Fact]
    public Task OneThirdIsRoundedUp() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board, doubts: 2, addFourth: true);

            Assert.Equal(["2372"], board.Expressions());
            Assert.Equal(2, PendingDoubts(board).Count);
        });

    [Fact]
    public Task ClickingTheCurrentReadingConfirmsWithoutChangingTheDocument() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board);
            long revision = board.Window.History.Document.Revision;
            board.Window.Board.Tool = BoardTool.Hand;
            board.ClickOnBoard(DoubtCenter(board));
            Button[] options = Options(board);
            Assert.Equal(["✓ 3 está certo", "5", "8", "Outra…"], options.Select(b => (string)b.Content!));
            Assert.Contains("accent", options[0].Classes);
            Click(board, options[0]);

            Assert.False(board.Window.DoubtPopup.IsOpen);
            Assert.Empty(PendingDoubts(board));
            Assert.Equal(["237"], board.Expressions());
            Assert.Equal(revision, board.Window.History.Document.Revision);
            Assert.Empty(board.Window.Profile.Samples);
        });

    [Fact]
    public Task TheRightClickMenuSaysTheDoubtIsCorrectAndExplainsTheMarkOnce() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board, doubts: 2, addFourth: true);
            Assert.Equal(2, PendingDoubts(board).Count);

            // A primeira dúvida explica o sublinhado uma vez só.
            Assert.True(board.Window.Settings.DoubtHintShown);
            Assert.Contains("botão direito", board.Window.StatusText.Text, StringComparison.Ordinal);

            // Com a caneta, o clique direito no símbolo oferece "está certo" primeiro e "tudo certo" logo depois.
            BoardCanvas.SymbolTarget symbol = DoubtSymbol(board);
            List<MenuItem> items = board.Window.BuildSymbolMenu(new SymbolContextEventArgs(symbol, null));
            Assert.Equal($"✓ {symbol.Text} está certo", items[0].Header);
            Assert.Equal("✓ Tudo certo nesta fórmula", items[1].Header);
            long revision = board.Window.History.Document.Revision;
            items[0].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Single(PendingDoubts(board));

            // "Tudo certo" tira as marcas que sobraram, sem mudar o documento.
            symbol = DoubtSymbol(board);
            items = board.Window.BuildSymbolMenu(new SymbolContextEventArgs(symbol, null));
            Assert.DoesNotContain(items, i => (string?)i.Header == "✓ Tudo certo nesta fórmula");
            board.Window.ConfirmAllDoubts(symbol.Expression);
            Assert.Empty(PendingDoubts(board));
            Assert.Equal(revision, board.Window.History.Document.Revision);
        });

    [Fact]
    public Task EnterInThePanelConfirmsTheReading() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board);
            board.Window.Board.Tool = BoardTool.Hand;
            board.ClickOnBoard(DoubtCenter(board));
            Options(board)[0].Focus();
            board.Key(Key.Enter);

            Assert.False(board.Window.DoubtPopup.IsOpen);
            Assert.Empty(PendingDoubts(board));
            Assert.Equal(["237"], board.Expressions());
        });

    [Fact]
    public Task ChoosingAnotherReadingCorrectsAndTeaches() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board);
            board.Window.Board.Tool = BoardTool.Lasso;
            board.ClickOnBoard(DoubtCenter(board));
            Click(board, Options(board)[1]);
            await board.SettleAsync();

            Assert.False(board.Window.DoubtPopup.IsOpen);
            Assert.Empty(PendingDoubts(board));
            Assert.Equal(["257"], board.Expressions());
            Assert.Equal("5", Assert.Single(board.Window.History.Document.Decisions).Label);
            Assert.Single(board.Window.Profile.Samples);

            board.Key(Key.Z, RawInputModifiers.Control);
            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.Empty(board.Window.History.Document.Decisions);
            Assert.Empty(board.Window.Profile.Samples);
            Assert.Empty(PendingDoubts(board));
        });

    [Fact]
    public Task UndoClosesThePanelAndRedoLeavesNoOrphanMark() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board);
            board.Window.Board.Tool = BoardTool.Lasso;
            board.ClickOnBoard(DoubtCenter(board));
            Assert.True(board.Window.DoubtPopup.IsOpen);

            board.Key(Key.Z, RawInputModifiers.Control);
            Assert.False(board.Window.DoubtPopup.IsOpen);
            Assert.Empty(board.Expressions());
            Assert.Equal(3, board.Window.History.Document.Strokes.Count);

            board.Key(Key.Y, RawInputModifiers.Control);
            Assert.Equal(["237"], board.Expressions());
            Assert.Empty(PendingDoubts(board));
            board.ClickOnBoard(DoubtCenter(board));
            Assert.False(board.Window.DoubtPopup.IsOpen);
        });

    [Theory]
    [InlineData(false, ConversionMode.Direct)]
    [InlineData(true, ConversionMode.AskWhenUnsure)]
    public Task ExistingSuggestionBehaviorIsKept(bool enabled, ConversionMode mode) =>
        BoardDriver.RunAsync(async board =>
        {
            board.Window.UpdateSettings(board.Window.Settings with { MarkDoubtfulSymbols = enabled, Conversion = mode });
            await WriteExpression(board);

            Assert.Empty(board.Expressions());
            Assert.Single(board.Window.Recognition.Suggestions);
        });

    [Theory]
    [InlineData(BoardTool.Lasso)]
    [InlineData(BoardTool.Hand)]
    public Task DraggingFromAMarkedSymbolDoesNotOpenThePanel(BoardTool tool) =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board);
            board.Window.Board.Tool = tool;
            Point center = DoubtCenter(board);
            board.DragOnBoard(center, center + new Vector(80, 50));

            Assert.False(board.Window.DoubtPopup.IsOpen);
            Assert.NotEqual(center, DoubtCenter(board));
            if (tool == BoardTool.Lasso)
            {
                Assert.Empty(PendingDoubts(board));
                Assert.NotEmpty(board.Window.Board.Selection);
            }
            else
            {
                Assert.Single(PendingDoubts(board));
                center = DoubtCenter(board);
                board.DragOnBoard(center, center + new Vector(80, 50), center);
                Assert.False(board.Window.DoubtPopup.IsOpen);
            }
        });

    [Fact]
    public Task EscapeAndAnOutsideClickCloseThePanel() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board);
            board.Window.Board.Tool = BoardTool.Hand;
            board.ClickOnBoard(DoubtCenter(board));
            Assert.True(board.Window.DoubtPopup.IsOpen);
            board.Snapshot("doubt-panel.png");
            board.Key(Key.Escape);
            Assert.False(board.Window.DoubtPopup.IsOpen);

            board.ClickOnBoard(DoubtCenter(board));
            Assert.True(board.Window.DoubtPopup.IsOpen);
            board.ClickOnBoard(new Point(570, 260));
            Assert.False(board.Window.DoubtPopup.IsOpen);
            Assert.Single(PendingDoubts(board));
        });

    [Fact]
    public Task WritingOverAConvertedSymbolClearsTheOldMarkWithoutOpeningThePanel() =>
        BoardDriver.RunAsync(async board =>
        {
            await WriteExpression(board);
            Point center = DoubtCenter(board);
            board.DragOnBoard(center, center + new Vector(12, 6));

            Assert.False(board.Window.DoubtPopup.IsOpen);
            Assert.Equal(4, board.Window.History.Document.Strokes.Count);
            Assert.Empty(PendingDoubts(board));
        });

    private static async Task WriteExpression(BoardDriver board, double probability = 0.48, int doubts = 1, bool addFourth = false)
    {
        board.Write(ShapeClasses.Digit(2), 0, 0, 30);
        board.Write(ShapeClasses.Digit(3), 35, 0, 30);
        board.Write(ShapeClasses.Digit(7), 70, 0, 30);
        if (addFourth)
        {
            board.Write(ShapeClasses.Digit(2), 105, 0, 30);
        }

        Stroke[] strokes = [.. board.Window.History.Document.Strokes.OrderBy(s => s.Bounds.Left)];
        Assert.Equal(addFourth ? 4 : 3, strokes.Length);
        var readings = new Dictionary<InkPoint, ImmutableArray<ShapeCandidate>>
        {
            [strokes[0].Points[0]] = doubts == 2 ? [Candidate("2", probability)] : [Candidate("2", 0.95)],
            [strokes[1].Points[0]] = [Candidate("3", probability), Candidate("5", Math.Min(0.32, probability * 0.8)),
                Candidate("8", 0.15), Candidate("6", 0.04)],
            [strokes[2].Points[0]] = [Candidate("7", 0.95)],
        };
        if (addFourth)
        {
            readings[strokes[3].Points[0]] = [Candidate("2", 0.95)];
        }

        await Recognize(board, readings);
    }

    private static async Task Recognize(BoardDriver board, Dictionary<InkPoint, ImmutableArray<ShapeCandidate>> readings)
    {
        board.Window.Recognition.UseRecognizer(new ExpressionRecognizer(new FixedClassifier(readings),
            board.Window.Settings.RecognitionOptions with { UseFormulaContext = false }));
        board.Key(Key.Enter);
        await board.SettleAsync();
    }

    private static ShapeCandidate Candidate(string text, double probability) => new(text, 1 - probability, false, probability);

    private sealed class FixedClassifier(Dictionary<InkPoint, ImmutableArray<ShapeCandidate>> readings) : ISymbolClassifier
    {
        public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings) =>
            [.. drawings.Select(d => d.Count == 1 && readings.TryGetValue(d[0][0], out ImmutableArray<ShapeCandidate> candidates)
                ? candidates
                : ImmutableArray.Create(Candidate(ShapeCandidate.Junk, 1)))];
    }

    private static IReadOnlyList<SymbolHypothesis> PendingDoubts(BoardDriver board) =>
        [.. board.Window.History.Document.Expressions
            .SelectMany(e => board.Window.Recognition.DoubtsFor(e)?.Pending ?? [])];

    /// <summary>O símbolo convertido da primeira dúvida pendente.</summary>
    private static BoardCanvas.SymbolTarget DoubtSymbol(BoardDriver board)
    {
        SymbolHypothesis doubt = PendingDoubts(board)[0];
        return board.Window.Board.SymbolTargets(new Point(0, 0), double.MaxValue)
            .First(t => t.Strokes.Any(id => doubt.StrokeIds.Contains(id)));
    }

    private static Point DoubtCenter(BoardDriver board) =>
        board.Window.Board.GlyphCenters().Single(g => g.Text == "3").Center;

    private static Button[] Options(BoardDriver board)
    {
        Assert.True(board.Window.DoubtPopup.IsOpen);
        var panel = Assert.IsType<Border>(board.Window.DoubtPopup.Child);
        return [.. Assert.IsType<StackPanel>(panel.Child).Children.OfType<Button>()];
    }

    private static void Click(BoardDriver board, Button button)
    {
        Dispatcher.UIThread.RunJobs();
        board.Window.UpdateLayout();
        Point? point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), board.Window);
        Assert.NotNull(point);
        board.Window.MouseDown(point.Value, MouseButton.Left);
        board.Window.MouseUp(point.Value, MouseButton.Left);
    }
}
