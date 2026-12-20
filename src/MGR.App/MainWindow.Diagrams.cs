using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Core.Items;

using GeoBounds = MGR.Core.Geometry.Bounds;

namespace MGR.App;

/// <summary>Menu "Desenhos prontos": desenhos de matemática, física e química inseridos como formas editáveis.</summary>
public partial class MainWindow
{
    /// <summary>Os desenhos ficam no menu ☰ e no botão da barra de baixo, com "Marcar assunto" no fim.</summary>
    private void SetUpDiagrams()
    {
        DiagramMenuItem.ItemsSource = DiagramSubjectMenus();
        DiagramsButton.Flyout = new MenuFlyout
        {
            Placement = PlacementMode.TopEdgeAlignedLeft,
            ItemsSource = new List<Control>([.. DiagramSubjectMenus(), new Separator(), new MenuItem { Header = Text("Menu.Subject"), ItemsSource = SubjectMenus() }]),
        };
        DiagramMenuItem.IsVisible = FeatureFlags.Diagrams;
        DiagramsButton.IsVisible = FeatureFlags.Diagrams;
    }

    /// <summary>Um submenu por matéria (um controle só pode estar num menu, então cada menu ganha os seus).</summary>
    private List<MenuItem> DiagramSubjectMenus() =>
        Enum.GetValues<DiagramSubject>()
            .Select(subject => (subject, diagrams: Enum.GetValues<Diagram>().Where(d => Diagrams.SubjectOf(d) == subject).ToList()))
            .Where(group => group.diagrams.Count > 0)
            .Select(group => new MenuItem
            {
                Header = Text($"Diagram.Subject.{group.subject}"),
                ItemsSource = group.diagrams.Select(d => Item(Text($"Diagram.{d}"), () => InsertDiagram(d))).ToList(),
            })
            .ToList();

    /// <summary>Comandos da paleta para os desenhos prontos.</summary>
    private static IEnumerable<AppCommand> NoCommands => [];

    private IEnumerable<AppCommand> DiagramCommands() => !FeatureFlags.Diagrams ? NoCommands :
        Enum.GetValues<Diagram>().Select(d => new AppCommand(Format("Command.Diagram", Text($"Diagram.{d}")), string.Empty, () => InsertDiagram(d)));

    private StrokeStyle DiagramStyle => StrokeStyle.Default with { ColorArgb = Board.PenStyle.ColorArgb };

    /// <summary>Insere o desenho no meio da área visível, como um grupo selecionado (um desfazer tira tudo).</summary>
    internal List<BoardItem> InsertDiagram(Diagram diagram)
    {
        GeoBounds visible = Board.VisibleArea;
        (double X, double Y) origin = (visible.CenterX - 200, Math.Max(visible.Top + 20, visible.CenterY - 200));
        return InsertSketch(Diagrams.Build(diagram, origin, DiagramStyle), "Inserir desenho");
    }

    private List<BoardItem> InsertSketch(DiagramSketch sketch, string description)
    {
        List<BoardItem> items = [.. sketch.Items, .. sketch.Labels.Select(l => LabelItem(l, DiagramStyle.ColorArgb))];
        _history.Execute(DocumentCommands.AddItems(items, description, group: true));
        Board.Select([], items.Select(i => i.Id));
        Board.EnsureVisible(items.Aggregate(GeoBounds.Empty, (b, i) => b.Union(i.Bounds)));
        return items;
    }

    /// <summary>Gráfico de estatística dos dados da tabela, à direita dela.</summary>
    internal List<BoardItem> DrawChart(ItemId tableId, ChartKind kind)
    {
        if (_history.Document.FindItem(tableId) is not TableItem table || Charts.Data(_history.Document, table) is not { Count: > 0 } data)
        {
            return [];
        }

        return InsertSketch(Charts.Build(kind, data, (table.Bounds.Right + 50, table.Bounds.Top), DiagramStyle), "Desenhar gráfico");
    }

    /// <summary>A fórmula selecionada (digitada ou convertida da escrita) e onde ela está, ou nulo.</summary>
    private (MathNode Root, GeoBounds Where)? SelectedFormula()
    {
        var document = _history.Document;
        if (Board.Selection.Count == 0 && Board.SelectedItems.Count == 1
            && document.FindItem(Board.SelectedItems.First()) is TextItem { IsFormula: true } text
            && MathTextParser.TryParse(text.Text, out MathNode? node, out string? _) && node is not null)
        {
            return (node, text.Bounds);
        }

        if (Board.SelectedItems.Count == 0 && Board.Selection.Count > 0
            && Board.Selection.Select(document.ExpressionFor).Distinct().ToList() is [{ } expression])
        {
            return (expression.Root, expression.InkBounds);
        }

        return null;
    }

    /// <summary>Com uma fórmula que é função de x selecionada: desenhar o gráfico.</summary>
    private List<MenuItem> GraphMenu() =>
        SelectedFormula() is { } formula && MathEvaluator.FunctionOfX(formula.Root) is not null
            ? [Item(Text("Graph.Draw"), () => DrawGraph())]
            : [];

    /// <summary>Gráfico da fórmula selecionada num plano cartesiano novo, à direita dela.</summary>
    internal List<BoardItem> DrawGraph()
    {
        if (SelectedFormula() is not { } formula || MathEvaluator.FunctionOfX(formula.Root) is not { } function)
        {
            StatusText.Text = Text("Graph.NotAFunction");
            return [];
        }

        double half = Diagrams.CartesianHalf * Diagrams.CartesianUnit;
        (double X, double Y) origin = (formula.Where.Right + 40, formula.Where.CenterY - half);
        return InsertSketch(Diagrams.FunctionGraph(function, origin, DiagramStyle), "Desenhar gráfico");
    }

    /// <summary>Rótulo do desenho como texto (palavra) ou fórmula digitada, apoiado no ponto como o desenho pede.</summary>
    private TextItem LabelItem(DiagramLabel label, uint color)
    {
        string text = label.Kind == LabelKind.Key ? Text(label.Text) : label.Text;
        MathNode? formula = label.IsFormula ? MathTextParser.Parse(text) : null;
        GeoBounds Measure(double left, double top) => formula is not null
            ? Board.MeasureFormula(formula, label.FontSize, new Point(left, top))
            : TextLayout.Measure(text, label.FontSize, left, top);

        GeoBounds size = Measure(0, 0);
        (double left, double top) = label.Anchor switch
        {
            LabelAnchor.Left => (label.X, label.Y - (size.Height / 2)),
            LabelAnchor.Right => (label.X - size.Width, label.Y - (size.Height / 2)),
            LabelAnchor.Above => (label.X - (size.Width / 2), label.Y - size.Height),
            LabelAnchor.Below => (label.X - (size.Width / 2), label.Y),
            _ => (label.X - (size.Width / 2), label.Y - (size.Height / 2)),
        };
        return new TextItem(ItemId.New(), text, Measure(left, top), label.FontSize, color, isFormula: label.IsFormula);
    }
}
