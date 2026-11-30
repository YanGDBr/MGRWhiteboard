namespace MGR.Core.Geometry;

/// <summary>
/// Índice espacial em grade uniforme: cada chave é registrada nas células que a sua caixa toca.
/// Consultas por área custam proporcionalmente ao que está perto, não ao tamanho da lousa.
/// </summary>
public sealed class SpatialGrid<TKey>(double cellSize = 128)
    where TKey : notnull
{
    private readonly Dictionary<(long X, long Y), HashSet<TKey>> _cells = [];

    public double CellSize { get; } = cellSize > 0 ? cellSize : throw new ArgumentOutOfRangeException(nameof(cellSize));

    public void Add(TKey key, Bounds bounds)
    {
        foreach ((long, long) cell in Cells(bounds))
        {
            if (!_cells.TryGetValue(cell, out HashSet<TKey>? set))
            {
                set = [];
                _cells[cell] = set;
            }

            set.Add(key);
        }
    }

    public void Remove(TKey key, Bounds bounds)
    {
        foreach ((long, long) cell in Cells(bounds))
        {
            if (_cells.TryGetValue(cell, out HashSet<TKey>? set) && set.Remove(key) && set.Count == 0)
            {
                _cells.Remove(cell);
            }
        }
    }

    public void Clear() => _cells.Clear();

    /// <summary>Chaves cujas células tocam a área (candidatas; confira a caixa exata depois).</summary>
    public HashSet<TKey> Query(Bounds area)
    {
        var result = new HashSet<TKey>();
        if (area.IsEmpty)
        {
            return result;
        }

        (long X, long Y) min = Cell(area.Left, area.Top);
        (long X, long Y) max = Cell(area.Right, area.Bottom);
        long cellCount = (max.X - min.X + 1) * (max.Y - min.Y + 1);
        if (cellCount > _cells.Count)
        {
            // Área maior que o conteúdo: percorrer as células ocupadas é mais barato.
            foreach (KeyValuePair<(long X, long Y), HashSet<TKey>> entry in _cells)
            {
                if (entry.Key.X >= min.X && entry.Key.X <= max.X && entry.Key.Y >= min.Y && entry.Key.Y <= max.Y)
                {
                    result.UnionWith(entry.Value);
                }
            }

            return result;
        }

        for (long x = min.X; x <= max.X; x++)
        {
            for (long y = min.Y; y <= max.Y; y++)
            {
                if (_cells.TryGetValue((x, y), out HashSet<TKey>? set))
                {
                    result.UnionWith(set);
                }
            }
        }

        return result;
    }

    private IEnumerable<(long X, long Y)> Cells(Bounds bounds)
    {
        if (bounds.IsEmpty)
        {
            yield break;
        }

        (long X, long Y) min = Cell(bounds.Left, bounds.Top);
        (long X, long Y) max = Cell(bounds.Right, bounds.Bottom);
        for (long x = min.X; x <= max.X; x++)
        {
            for (long y = min.Y; y <= max.Y; y++)
            {
                yield return (x, y);
            }
        }
    }

    private (long X, long Y) Cell(double x, double y) =>
        ((long)Math.Floor(x / CellSize), (long)Math.Floor(y / CellSize));
}
