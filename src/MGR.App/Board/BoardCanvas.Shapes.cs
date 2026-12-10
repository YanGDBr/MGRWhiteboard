using Avalonia;
using Avalonia.Media;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Board;

/// <summary>
/// Ferramenta Formas com uma forma escolhida no painel: arrastar desenha a forma pronta (reta e seta do
/// começo ao fim do arraste; as outras encaixadas na caixa), sem depender do reconhecimento. Também o
/// preenchimento das formas (contorno, claro ou cheio) e a cor das expressões convertidas.
/// </summary>
public sealed partial class BoardCanvas
{
    private bool _placingShape;
    private Point _shapeStart;
    private Point _shapeEnd;

    /// <summary>Forma que a ferramenta Formas desenha; <see cref="ShapePreset.Freehand"/> reconhece o desenho livre.</summary>
    public ShapePreset ShapePreset { get; set; } = ShapePreset.Freehand;

    /// <summary>Preenchimento das próximas formas e sólidos.</summary>
    public FillStyle ShapeFill { get; set; } = FillStyle.None;

    /// <summary>A seleção do laço mudou (o painel mostra cores e preenchimento para mudar o que está selecionado).</summary>
    public event EventHandler? SelectionChanged;

    private void BeginShape(Point board)
    {
        _placingShape = true;
        _shapeStart = board;
        _shapeEnd = board;
        InvalidateVisual();
    }

    private void FinishShape(CommandHistory history)
    {
        _placingShape = false;
        if (PlacedItem() is { } item)
        {
            history.Execute(DocumentCommands.AddItem(item));
        }
    }

    /// <summary>A forma (ou a tabela) sendo arrastada.</summary>
    private BoardItem? PlacedItem() =>
        ShapePreset == ShapePreset.Table
            ? ShapePresets.BuildTable((_shapeStart.X, _shapeStart.Y), (_shapeEnd.X, _shapeEnd.Y), PenStyle with { Width = Math.Min(PenStyle.Width, 1.5) })
            : PlacedShape();

    /// <summary>A forma sendo arrastada; um clique sem arrastar põe uma de tamanho padrão (a reta, para a direita).</summary>
    private ShapeItem? PlacedShape()
    {
        (double X, double Y) start = (_shapeStart.X, _shapeStart.Y), end = (_shapeEnd.X, _shapeEnd.Y);
        double minimum = 12 / _viewport.Scale;
        if (Math.Abs(end.X - start.X) < minimum && Math.Abs(end.Y - start.Y) < minimum)
        {
            double size = 120 / _viewport.Scale;
            (start, end) = ShapePreset is ShapePreset.Line or ShapePreset.Arrow
                ? (start, (start.X + size, start.Y))
                : ((start.X - (size / 2), start.Y - (size / 2)), (start.X + (size / 2), start.Y + (size / 2)));
        }

        return ShapePresets.Build(ShapePreset, start, end) is { } built
            ? new ShapeItem(ItemId.New(), built.Kind, built.Points, PenStyle, fill: ShapeFill)
            : null;
    }

    private void DrawShapePreview(DrawingContext context)
    {
        if (_placingShape && PlacedItem() is { } item)
        {
            if (item is TableItem table)
            {
                DrawTable(context, table, AccentBrush);
            }
            else if (item is ShapeItem shape)
            {
                DrawShape(context, shape, AccentBrush);
            }
        }
    }

    /// <summary>Pinta o interior de uma forma: claro (translúcido) ou cheio, na cor da forma.</summary>
    private static void FillInterior(DrawingContext context, FillStyle fill, IBrush brush, Geometry geometry)
    {
        if (fill == FillStyle.None)
        {
            return;
        }

        using (context.PushOpacity(fill == FillStyle.Light ? LightFillOpacity : 1))
        {
            context.DrawGeometry(brush, null, geometry);
        }
    }

    private const double LightFillOpacity = 0.22;

    /// <summary>Cor de uma expressão convertida: a dos traços dela, se todos têm a mesma cor escolhida; senão, a tinta.</summary>
    private IBrush ExpressionBrush(ConvertedExpression expression)
    {
        BoardDocument? document = Document;
        uint? color = null;
        foreach (StrokeId id in expression.Strokes)
        {
            uint argb = document?.FindStroke(id)?.Style.ColorArgb ?? StrokeStyle.Default.ColorArgb;
            if (color is { } first && first != argb)
            {
                return InkBrush;
            }

            color = argb;
        }

        return color is { } shared ? BrushFor(new StrokeStyle(shared, 1)) : InkBrush;
    }
}
