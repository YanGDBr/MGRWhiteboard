using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Core.Search;

namespace MGR.Core.Tests;

/// <summary>Busca na lousa: fórmulas pelo significado, textos, rótulos e lugares, tolerante ao jeito de digitar.</summary>
public sealed class BoardSearchTests
{
    private readonly BoardDocument _document = new();
    private readonly CommandHistory _history;

    public BoardSearchTests() => _history = new CommandHistory(_document);

    /// <summary>Uma fórmula convertida: cada símbolo com um traço próprio, na área dada.</summary>
    private void Convert(Func<Func<string, SymbolRole, SymbolNode>, MathNode> build, Bounds area)
    {
        var strokes = new List<Stroke>();
        SymbolNode Symbol(string value, SymbolRole role)
        {
            Stroke stroke = Stroke.Create([new InkPoint(area.Left, area.Top, 0), new InkPoint(area.Right, area.Bottom, 10)], StrokeKind.Formula);
            strokes.Add(stroke);
            return new SymbolNode(value, role, [stroke.Id]);
        }

        MathNode root = build(Symbol);
        foreach (Stroke stroke in strokes)
        {
            _history.Execute(DocumentCommands.AddStroke(stroke));
        }

        _history.Execute(DocumentCommands.ApplyRecognition(_document, [new ConvertedExpression(root, area)]));
    }

    private void Fill()
    {
        // Δs = v·t, H₂O e x² em lugares diferentes da lousa.
        Convert(s => new RowNode([s("Δ", SymbolRole.Identifier), s("s", SymbolRole.Identifier), s("=", SymbolRole.Relation),
            s("v", SymbolRole.Identifier), s("·", SymbolRole.Operator), s("t", SymbolRole.Identifier)]), new Bounds(0, 0, 120, 30));
        Convert(s => new RowNode([new ScriptNode(s("H", SymbolRole.Identifier), null, s("2", SymbolRole.Digit)), s("O", SymbolRole.Identifier)]),
            new Bounds(0, 200, 60, 230));
        Convert(s => new ScriptNode(s("x", SymbolRole.Identifier), s("2", SymbolRole.Digit), null), new Bounds(300, 0, 330, 30));
        _history.Execute(DocumentCommands.AddItem(new TextItem(ItemId.New(), "Velocidade média v₀", new Bounds(0, 400, 200, 420), 16, 0xFF000000)));
        _history.Execute(DocumentCommands.PutPlace(BoardPlace.Create("Exercício 3", new Bounds(500, 500, 800, 700))));
    }

    [Theory]
    [InlineData("Δs")]
    [InlineData("delta s")]
    [InlineData("\\Delta s")]
    [InlineData("δS")]
    public void FindsDeltaSHoweverItIsTyped(string query)
    {
        Fill();
        SearchHit hit = Assert.Single(BoardSearch.Find(_document, query));
        Assert.Equal(SearchHitKind.Expression, hit.Kind);
        Assert.Equal(new Bounds(0, 0, 120, 30), hit.Area);
    }

    [Theory]
    [InlineData("H2O", 200)]
    [InlineData("h_2o", 200)]
    [InlineData("H₂O", 200)]
    [InlineData("x^2", 0)]
    [InlineData("x²", 0)]
    public void FindsScriptsByPlainText(string query, double top)
    {
        Fill();
        Assert.Equal(top, Assert.Single(BoardSearch.Find(_document, query)).Area.Top);
    }

    [Fact]
    public void FindsTextsPlacesAndKeepsReadingOrder()
    {
        Fill();
        Assert.Equal(SearchHitKind.Text, Assert.Single(BoardSearch.Find(_document, "v0")).Kind);
        Assert.Equal(SearchHitKind.Place, Assert.Single(BoardSearch.Find(_document, "exercicio")).Kind);

        // "v" está na fórmula do topo e no texto de baixo: primeiro a de cima.
        IReadOnlyList<SearchHit> hits = BoardSearch.Find(_document, "v");
        Assert.Equal([SearchHitKind.Expression, SearchHitKind.Text], hits.Select(h => h.Kind));
        Assert.Empty(BoardSearch.Find(_document, "  "));
        Assert.Empty(BoardSearch.Find(_document, "^{}"));
    }

    [Fact]
    public void MatchCaseSeparatesUpperAndLower()
    {
        Fill();
        Assert.Single(BoardSearch.Find(_document, "h2o", matchCase: false));
        Assert.Empty(BoardSearch.Find(_document, "h2o", matchCase: true));
        Assert.Single(BoardSearch.Find(_document, "H2O", matchCase: true));
        Assert.Single(BoardSearch.Find(_document, "Delta s", matchCase: true));
        Assert.Empty(BoardSearch.Find(_document, "delta s", matchCase: true));
    }
}
