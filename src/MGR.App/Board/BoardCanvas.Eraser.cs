using System.Collections.Immutable;

using Avalonia;
using Avalonia.Media;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Board;

/// <summary>O que a borracha apaga de um traço manuscrito.</summary>
public enum EraserMode
{
    /// <summary>O traço inteiro que ela tocar.</summary>
    Stroke,

    /// <summary>Só a parte do traço por onde ela passar (o traço se parte em pedaços).</summary>
    Partial,
}

/// <summary>
/// Borracha: apaga o traço inteiro ou só o pedaço por onde passa. Em expressões convertidas, apaga sempre
/// o símbolo atingido (o glifo desenhado não é o traço). Itens (imagens, textos, formas) saem inteiros.
/// Tudo o que uma passada apagou vira um único passo de desfazer, aplicado ao soltar o mouse.
/// </summary>
public sealed partial class BoardCanvas
{
    // Pedaços que sobram de cada traço cortado pela borracha parcial durante a passada atual.
    private readonly Dictionary<StrokeId, List<ImmutableArray<InkPoint>>> _partialPieces = [];
    private Point _eraserLast;

    public EraserMode EraserMode { get; set; } = EraserMode.Stroke;

    /// <summary>Raio da borracha em pixels da tela (o mesmo em qualquer zoom).</summary>
    public double EraserSize { get; set; } = EraserDefaults.Size;

    private void BeginErasing(Point board)
    {
        _erasingNow = true;
        _erasing.Clear();
        _erasingItems.Clear();
        _partialPieces.Clear();
        _lastPointerBoard = _eraserLast = board;
        EraseAt(board, board);
    }

    /// <summary>Apaga ao longo do caminho da borracha, de <paramref name="from"/> a <paramref name="to"/> (coordenadas da lousa).</summary>
    private void EraseAt(Point from, Point to)
    {
        BoardDocument? document = Document;
        if (document is null)
        {
            return;
        }

        double radius = EraserSize / _viewport.Scale;
        Bounds probe = new Bounds(Math.Min(from.X, to.X), Math.Min(from.Y, to.Y), Math.Max(from.X, to.X), Math.Max(from.Y, to.Y)).Inflate(radius);
        // A borracha não apaga cartões de resposta (apagar um é com o laço e Delete).
        foreach (BoardItem item in document.ItemsIntersecting(probe).Where(i => i is not CoverItem && !document.IsLocked(i.Id)))
        {
            _erasingItems.Add(item.Id);
        }

        foreach (Stroke stroke in document.StrokesIntersecting(probe))
        {
            if (document.ExpressionFor(stroke.Id) is not null || _erasing.Contains(stroke.Id))
            {
                continue;
            }

            if (EraserMode == EraserMode.Partial)
            {
                Cut(stroke, from, to, radius + (stroke.Style.Width / 2));
            }
            else if (IsNearPath(stroke, from, to, radius))
            {
                _erasing.Add(stroke.Id);
            }
        }

        // Em expressões convertidas, a borracha apaga só o símbolo atingido diretamente; a margem do
        // raio serve apenas para desempatar pelo símbolo mais próximo (mirar no expoente não apaga a base).
        List<SymbolTarget> hits = [.. SymbolTargets(to, radius)];
        List<SymbolTarget> direct = [.. hits.Where(h => h.Distance == 0)];
        if (direct.Count > 0)
        {
            direct.ForEach(h => _erasing.UnionWith(h.Strokes));
        }
        else if (hits.Count > 0)
        {
            _erasing.UnionWith(hits.MinBy(h => h.Distance)!.Strokes);
        }

        InvalidateVisual();
    }

    /// <summary>Corta os pedaços atuais do traço pela passada da borracha.</summary>
    private void Cut(Stroke stroke, Point from, Point to, double radius)
    {
        List<ImmutableArray<InkPoint>> pieces = _partialPieces.TryGetValue(stroke.Id, out List<ImmutableArray<InkPoint>>? current) ? current : [stroke.Points];
        var result = new List<ImmutableArray<InkPoint>>(pieces.Count + 1);
        bool changed = false;
        foreach (ImmutableArray<InkPoint> piece in pieces)
        {
            IReadOnlyList<ImmutableArray<InkPoint>>? cut = StrokeCutter.Cut(piece, (from.X, from.Y), (to.X, to.Y), radius);
            if (cut is null)
            {
                result.Add(piece);
            }
            else
            {
                result.AddRange(cut);
                changed = true;
            }
        }

        if (changed)
        {
            _partialPieces[stroke.Id] = result;
        }
    }

    /// <summary>Aplica, num passo só de desfazer, o que a passada da borracha apagou.</summary>
    private void FinishErasing(BoardDocument document)
    {
        if (_erasingItems.Count > 0)
        {
            _history!.Execute(DocumentCommands.EraseSelection(document, [], _erasingItems));
            _erasingItems.Clear();
        }

        Bounds reanalyze = MGR.Core.Geometry.Bounds.Empty;
        var cut = _partialPieces.Where(p => !_erasing.Contains(p.Key) && document.FindStroke(p.Key) is not null)
            .ToDictionary(p => p.Key, p => (IReadOnlyList<ImmutableArray<InkPoint>>)p.Value);
        _partialPieces.Clear();
        if (cut.Count > 0)
        {
            // Pedaços de traços de fórmula voltam a ser analisados.
            if (cut.Keys.Any(id => document.FindStroke(id)?.Kind == StrokeKind.Formula))
            {
                reanalyze = document.BoundsOf(cut.Keys);
            }

            _history!.Execute(DocumentCommands.ErasePartially(document, cut).Command);
        }

        if (_erasing.Count > 0)
        {
            Bounds area = document.BoundsOf(_erasing);
            HashSet<StrokeId> touchedExpressions = [.. _erasing.Select(document.ExpressionFor).OfType<ConvertedExpression>().SelectMany(x => x.Strokes)];
            _history!.Execute(DocumentCommands.EraseStrokes(document, _erasing));
            _erasing.Clear();

            // O que sobrou de uma expressão apagada em parte volta a ser analisado.
            if (touchedExpressions.Count > 0)
            {
                reanalyze = reanalyze.Union(area.Union(document.BoundsOf(touchedExpressions)));
            }
        }

        if (!reanalyze.IsEmpty)
        {
            _recognition?.MarkPending(reanalyze);
        }
    }

    /// <summary>Pedaços de um traço sendo cortado (prévia enquanto a borracha passa).</summary>
    private void DrawPieces(DrawingContext context, Stroke stroke, List<ImmutableArray<InkPoint>> pieces)
    {
        IBrush brush = BrushFor(stroke.Style);
        foreach (ImmutableArray<InkPoint> piece in pieces)
        {
            StreamGeometry geometry = stroke.Kind == StrokeKind.Highlighter
                ? InkGeometry.Build(piece, InkGeometry.HighlighterOptions(stroke.Style.Width, finished: true))
                : InkGeometry.Build(piece, stroke.Style.Width, finished: true, InkLook, Stabilizer, InkCurve);
            context.DrawGeometry(brush, null, geometry);
        }
    }

    /// <summary>Círculo do tamanho da borracha em volta do mouse.</summary>
    private void DrawEraserCursor(DrawingContext context)
    {
        if ((Tool != BoardTool.Eraser && !_erasingNow) || !_pointerInside)
        {
            return;
        }

        double radius = EraserSize / _viewport.Scale;
        context.DrawEllipse(null, new Pen(MutedBrush, 1.2 / _viewport.Scale), new Point(_lastPointerBoard.X, _lastPointerBoard.Y), radius, radius);
    }

    /// <summary>O traço passa a até <paramref name="radius"/> do caminho da borracha.</summary>
    private static bool IsNearPath(Stroke stroke, Point from, Point to, double radius)
    {
        double length = Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
        int steps = Math.Max(1, (int)Math.Ceiling(length / Math.Max(radius, 1e-6)));
        for (int k = 0; k <= steps; k++)
        {
            double t = (double)k / steps;
            if (IsNear(stroke, new Point(from.X + ((to.X - from.X) * t), from.Y + ((to.Y - from.Y) * t)), radius))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Tamanhos da borracha, em pixels da tela.</summary>
internal static class EraserDefaults
{
    public const double Size = 10;

    public static readonly (string Key, double Size)[] Sizes =
    [
        ("Eraser.Size.Small", 5),
        ("Eraser.Size.Medium", Size),
        ("Eraser.Size.Large", 22),
    ];
}
