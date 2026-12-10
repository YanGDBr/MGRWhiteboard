using System.Collections.Immutable;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Documents;

/// <summary>
/// Cópia de uma seleção, para colar ou duplicar dentro do app. Guarda os traços, as expressões
/// convertidas que estavam inteiras na seleção (continuam convertidas na cópia), as decisões manuais
/// sobre esses traços, os itens e o conteúdo das imagens. É imutável: a lousa pode mudar depois.
/// </summary>
public sealed class BoardClip
{
    private BoardClip(
        ImmutableArray<Stroke> strokes,
        ImmutableArray<ConvertedExpression> expressions,
        ImmutableArray<SymbolDecision> decisions,
        ImmutableArray<BoardItem> items,
        ImmutableDictionary<string, byte[]> images)
    {
        Strokes = strokes;
        Expressions = expressions;
        Decisions = decisions;
        Items = items;
        Images = images;
        Bounds = strokes.Select(s => s.Bounds).Concat(items.Select(i => i.Bounds)).Aggregate(Bounds.Empty, (all, b) => all.Union(b));
    }

    public ImmutableArray<Stroke> Strokes { get; }

    public ImmutableArray<ConvertedExpression> Expressions { get; }

    public ImmutableArray<SymbolDecision> Decisions { get; }

    public ImmutableArray<BoardItem> Items { get; }

    public ImmutableDictionary<string, byte[]> Images { get; }

    /// <summary>Área ocupada pela cópia, nas coordenadas de onde ela foi copiada.</summary>
    public Bounds Bounds { get; }

    public bool IsEmpty => Strokes.IsEmpty && Items.IsEmpty;

    /// <summary>Copia os traços e itens indicados. Uma expressão só entra convertida se todos os traços dela foram copiados.</summary>
    public static BoardClip Capture(BoardDocument document, IEnumerable<StrokeId> strokeIds, IEnumerable<ItemId> itemIds)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(strokeIds);
        ArgumentNullException.ThrowIfNull(itemIds);
        HashSet<StrokeId> ids = [.. strokeIds.Where(id => document.FindStroke(id) is not null)];
        // Na ordem do documento, para a cópia ficar empilhada como o original.
        ImmutableArray<Stroke> strokes = [.. document.Strokes.Where(s => ids.Contains(s.Id))];
        ImmutableArray<ConvertedExpression> expressions = [.. document.Expressions.Where(e => e.Strokes.IsSubsetOf(ids))];
        ImmutableArray<SymbolDecision> decisions = [.. document.Decisions.Where(d => d.StrokeIds.IsSubsetOf(ids))];
        HashSet<ItemId> wanted = [.. itemIds];
        ImmutableArray<BoardItem> items = [.. document.Items.Where(i => wanted.Contains(i.Id))];
        ImmutableDictionary<string, byte[]> images = items.OfType<ImageItem>()
            .Select(i => i.ImageKey)
            .Distinct(StringComparer.Ordinal)
            .Where(document.Images.ContainsKey)
            .ToImmutableDictionary(key => key, key => document.Images[key], StringComparer.Ordinal);
        return new BoardClip(strokes, expressions, decisions, items, images);
    }
}
