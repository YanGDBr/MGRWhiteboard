using System.Collections.Immutable;

using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Documents;

/// <summary>
/// Grupo: traços e itens que são selecionados e movidos juntos. Membros apagados depois continuam
/// listados, mas não contam (o grupo vale pelo que ainda existe na lousa).
/// </summary>
public sealed record BoardGroup(Guid Id, ImmutableHashSet<StrokeId> Strokes, ImmutableHashSet<ItemId> Items)
{
    public static BoardGroup Create(IEnumerable<StrokeId> strokes, IEnumerable<ItemId> items) =>
        new(Guid.NewGuid(), [.. strokes], [.. items]);
}
