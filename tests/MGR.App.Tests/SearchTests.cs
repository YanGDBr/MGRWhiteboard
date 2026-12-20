using Avalonia.Input;
using Avalonia.Threading;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Tests;

/// <summary>Busca na lousa (Ctrl+F): barra no topo, contagem, próximo e anterior, vista indo até o resultado.</summary>
public sealed class SearchTests
{
    [Fact]
    public Task CtrlFFindsGoesToEachResultAndEscClears() =>
        BoardDriver.RunAsync(board =>
        {
            MainWindow window = board.Window;
            var document = new BoardDocument();
            var history = new CommandHistory(document);
            Stroke delta = Stroke.Create([new InkPoint(0, 0, 0), new InkPoint(20, 30, 10)], StrokeKind.Formula);
            Stroke s = Stroke.Create([new InkPoint(24, 0, 20), new InkPoint(40, 30, 30)], StrokeKind.Formula);
            history.Execute(DocumentCommands.AddStroke(delta));
            history.Execute(DocumentCommands.AddStroke(s));
            var root = new RowNode([new SymbolNode("Δ", SymbolRole.Identifier, [delta.Id]), new SymbolNode("s", SymbolRole.Identifier, [s.Id])]);
            history.Execute(DocumentCommands.ApplyRecognition(document, [new ConvertedExpression(root, new Bounds(0, 0, 40, 30))]));

            // Outro Δs bem longe, num texto digitado.
            history.Execute(DocumentCommands.AddItem(new TextItem(ItemId.New(), "Δs = 12 m", new Bounds(4000, 3000, 4100, 3020), 16, 0xFF000000)));
            window.UseDocumentForTests(document);

            board.Key(Key.F, RawInputModifiers.Control);
            Assert.True(window.SearchPanel.IsVisible);
            window.SearchBox.Text = "delta s";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, window.SearchResults.Count);
            Assert.Equal("1 de 2", window.SearchCount.Text);
            Assert.Equal(2, window.Board.SearchHits.Count);

            // Enter vai para o próximo, e a vista vai até ele (que estava fora da tela).
            board.Key(Key.Enter);
            Assert.Equal(1, window.SearchIndex);
            Assert.Equal("2 de 2", window.SearchCount.Text);
            Bounds visible = window.Board.VisibleArea;
            Assert.True(visible.Contains(4050, 3010));

            // Shift+Enter volta; dá a volta no fim.
            board.Key(Key.Enter, RawInputModifiers.Shift);
            Assert.Equal(0, window.SearchIndex);
            board.Key(Key.Enter, RawInputModifiers.Shift);
            Assert.Equal(1, window.SearchIndex);

            // As letras digitadas na busca não trocam a ferramenta.
            board.Key(Key.P);
            Assert.Equal(MGR.App.Board.BoardTool.FormulaPen, window.Board.Tool);

            window.SearchBox.Text = "nada disso";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Nada encontrado", window.SearchCount.Text);

            board.Key(Key.Escape);
            Assert.False(window.SearchPanel.IsVisible);
            Assert.Empty(window.Board.SearchHits);
            return Task.CompletedTask;
        });
}
