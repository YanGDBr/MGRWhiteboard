using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Documents;

/// <summary>Lugar marcado na lousa ("Exercício 3"): um nome e a área para onde a vista vai.</summary>
public sealed record BoardPlace(Guid Id, string Name, Bounds Area)
{
    public static BoardPlace Create(string name, Bounds area) => new(Guid.NewGuid(), name, area);
}

/// <summary>
/// Ligação: traços e itens que levam a um lugar desta lousa (<see cref="PlaceId"/>) ou a outra lousa
/// (<see cref="BoardPath"/>, o caminho do arquivo .mgrwb). Exatamente um dos dois é preenchido.
/// </summary>
public sealed record BoardLink(Guid Id, ImmutableHashSet<StrokeId> Strokes, ImmutableHashSet<ItemId> Items, Guid? PlaceId, string? BoardPath)
{
    public static BoardLink ToPlace(IEnumerable<StrokeId> strokes, IEnumerable<ItemId> items, Guid placeId) =>
        new(Guid.NewGuid(), [.. strokes], [.. items], placeId, null);

    public static BoardLink ToBoard(IEnumerable<StrokeId> strokes, IEnumerable<ItemId> items, string path) =>
        new(Guid.NewGuid(), [.. strokes], [.. items], null, path);
}
