using Avalonia.Input;

using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>Correção por símbolo com o clique direito, na janela real (headless).</summary>
public sealed class CorrectionTests
{
    [Theory]
    [InlineData("x", "X", "maiúscula")]
    [InlineData("X", "x", "minúscula")]
    [InlineData("v", "V", "maiúscula")]
    [InlineData("C", "c", "minúscula")]
    [InlineData("α", "Α", "maiúscula")]
    public Task RightClickAlwaysOffersTheOppositeCaseFirst(string source, string destination, string label) =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(2), 0, 0, 30);
            board.Write(ShapeClasses.X, 26, 8, 16);
            board.Write(ShapeClasses.Digit(3), 48, 0, 30);
            var history = board.Window.History;
            var ids = history.Document.Strokes.OrderBy(s => s.StartTimeMs).Skip(1).Take(2).Select(s => s.Id).ToArray();
            history.Execute(MGR.Core.Commands.DocumentCommands.ChooseReading(history.Document, ids, source));
            board.Key(Key.Enter);
            await board.SettleAsync();

            var center = board.Window.Board.GlyphCenters().Single(g => g.Text == source).Center;
            var menu = board.RightClickMenu(center);
            string header = $"Trocar para {destination} ({label})";
            Assert.NotEmpty(menu);
            Assert.Equal(header, menu[0].Header);
            Assert.DoesNotContain(menu, item => Equals(item.Header, $"Ler como {destination}"));
            BoardDriver.Choose(menu, header);
            await board.SettleAsync();
            Assert.Equal([$"2{destination}3"], board.Expressions());
        });

    [Fact]
    public Task ChoosingAnotherReadingFixesOnlyThatSymbol() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(2), 0, 0, 30);
            board.Write(ShapeClasses.X, 26, 8, 16);
            board.Write(ShapeClasses.Digit(3), 48, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Assert.Equal(["2x3"], board.Expressions());

            // O "x" é sempre a variável; quem quiser o "×" escolhe a leitura manualmente.
            Avalonia.Point x = board.Window.Board.GlyphCenters().Single(g => g.Text == "x").Center;
            List<Avalonia.Controls.MenuItem> menu = board.RightClickMenu(x);
            BoardDriver.Choose(menu, "Ler como ×");
            await board.SettleAsync();

            Assert.Equal(["2×3"], board.Expressions());
        });

    [Fact]
    public Task StrokeGroupedWithTheWrongSymbolGoesBackToItsNeighbor() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Plus, 0, 6, 24);
            board.Write(ShapeClasses.Digit(2), 34, 0, 30);
            MGR.Core.Documents.BoardDocument document = board.Window.History.Document;
            MGR.Core.Ink.Stroke[] plus = [.. document.Strokes.OrderBy(s => s.StartTimeMs).Take(2)];
            MGR.Core.Ink.Stroke stem = plus.MaxBy(s => s.Bounds.Height)!;
            MGR.Core.Ink.Stroke bar = plus.Single(s => s != stem);
            MGR.Core.Ink.Stroke two = document.Strokes.OrderBy(s => s.StartTimeMs).Last();

            // Agrupamento errado: o traço vertical do "+" foi junto com o "2" e convertido como "2".
            board.Window.History.Execute(MGR.Core.Commands.DocumentCommands.Regroup(document, [[bar.Id], [stem.Id, two.Id]]));
            board.Window.History.Execute(MGR.Core.Commands.DocumentCommands.ChooseReading(document, [stem.Id, two.Id], "2"));
            board.Key(Key.Enter);
            await board.SettleAsync();
            Avalonia.Point wrong = board.Window.Board.GlyphCenters().MaxBy(g => g.Center.X).Center;

            BoardDriver.Choose(board.RightClickMenu(wrong), "Passar um traço para o símbolo anterior");
            await board.SettleAsync();

            Assert.Equal(["+2"], board.Expressions());
        });

    [Fact]
    public Task CorrectingAReadingTeachesTheProfile() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(2), 0, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Avalonia.Point two = board.Window.Board.GlyphCenters().Single().Center;

            // Qualquer outra leitura oferecida que exista em "Minha caligrafia" (o "×" e o "·" não entram).
            var menu = board.RightClickMenu(two);
            Assert.DoesNotContain(menu, item =>
                item.Header is string header && header.StartsWith("Trocar para ", StringComparison.Ordinal));
            Avalonia.Controls.MenuItem choice = menu.First(m => m.Header is string h
                && h.StartsWith("Ler como ", StringComparison.Ordinal) && !h.EndsWith('×') && !h.EndsWith('·'));
            string reading = ((string)choice.Header!)["Ler como ".Length..];
            choice.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
            await board.SettleAsync();

            MGR.Recognition.Profile.PersonalSample learned = Assert.Single(board.Window.Profile.Samples);
            Assert.Equal(MGR.Recognition.Profile.SampleSource.Correction, learned.Source);
            Assert.Equal(reading, MGR.Recognition.Neural.NeuralShapeClassifier.LabelOf(learned.ShapeClass));
        });

    [Fact]
    public Task CorrectingTheCaseTeachesTheSizeAndNotTheDrawing() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(2), 0, 0, 30);
            board.Write(ShapeClasses.Digit(3), 40, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();
            MGR.Core.Expressions.ConvertedExpression expression = Assert.Single(board.Window.History.Document.Expressions);
            MGR.Core.Ink.StrokeId[] three = [.. MGR.Recognition.Evaluation.RecognitionEvaluator.Leaves(expression.Root).Last().Strokes];

            // Como se o segundo símbolo tivesse saído "v" e a pessoa escolhesse "V".
            board.Window.ChooseReading([new MGR.App.Board.BoardCanvas.SymbolTarget(expression, "v", three, null, 0)], "V");
            await board.SettleAsync();

            Assert.Empty(board.Window.Profile.Samples);
            MGR.Recognition.Profile.CaseExample learned = Assert.Single(board.Window.Profile.Cases);
            Assert.True(learned is { Letter: 'v', Upper: true, Ratio: > 0.5 and < 1.5 });
            Assert.Equal(["2V"], board.Expressions());
        });

    [Fact]
    public Task SimilarSymbolsCanBeCorrectedTogether() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(2), 0, 0, 30);
            board.Write(ShapeClasses.Digit(2), 40, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();
            MGR.Core.Expressions.ConvertedExpression expression = Assert.Single(board.Window.History.Document.Expressions);
            MGR.App.Board.BoardCanvas.SymbolTarget[] twos = [.. MGR.Recognition.Evaluation.RecognitionEvaluator.Leaves(expression.Root)
                .Select(l => new MGR.App.Board.BoardCanvas.SymbolTarget(expression, l.Value, l.Strokes, null, 0))];

            board.Window.ChooseReading(twos, "z");
            await board.SettleAsync();
            Assert.Equal(["zz"], board.Expressions());
            Assert.Equal(2, board.Window.Profile.Samples.Length);

            // Um desfazer só volta as duas leituras.
            board.Window.History.Undo();
            while (board.Window.History.Document.Decisions.Count > 0)
            {
                board.Window.History.Undo();
            }

            Assert.Equal(2, board.Window.History.Document.Strokes.Count);
        });

    [Fact]
    public Task SeparatingStrokesTeachesTheGrouping() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Plus, 0, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();

            BoardDriver.Choose(board.RightClickMenu(board.Window.Board.GlyphCenters().Single().Center), "Separar traços deste símbolo");
            await board.SettleAsync();

            Assert.False(Assert.Single(board.Window.Profile.Pairs).Same);

            // Desfazer a correção desfaz também o que ela ensinou.
            while (board.Window.History.Document.Decisions.Count > 0)
            {
                board.Window.History.Undo();
            }

            Assert.Empty(board.Window.Profile.Pairs);
        });

    [Fact]
    public Task RestoreInkKeepsTheManuscriptEvenAfterConvertNow() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.Digit(4), 0, 0, 30);
            board.Key(Key.Enter);
            await board.SettleAsync();
            Avalonia.Point four = board.Window.Board.GlyphCenters().Single().Center;
            int strokes = board.Window.History.Document.Strokes.Count;

            BoardDriver.Choose(board.RightClickMenu(four), "Restaurar manuscrito");
            board.Key(Key.Enter);
            await board.SettleAsync();

            Assert.Empty(board.Expressions());
            Assert.Equal(strokes, board.Window.History.Document.Strokes.Count);
            Assert.All(board.Window.History.Document.Strokes, s => Assert.Null(board.Window.History.Document.ExpressionFor(s.Id)));
        });
}
