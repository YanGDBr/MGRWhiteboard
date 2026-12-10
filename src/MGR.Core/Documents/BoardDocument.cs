using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Documents;

/// <summary>Aviso de mudança no documento, com a área da lousa afetada.</summary>
public sealed class DocumentChangedEventArgs(Bounds area) : EventArgs
{
    public Bounds Area { get; } = area;
}

/// <summary>
/// Conteúdo de uma lousa: traços, correções manuais e expressões convertidas.
/// Só é alterado por comandos (<see cref="Commands.CommandHistory"/>), para que tudo possa ser desfeito.
/// Não é thread-safe: use na thread da interface. Os objetos que expõe são imutáveis
/// e podem ser lidos em segundo plano.
/// </summary>
public sealed class BoardDocument
{
    private readonly List<Stroke> _strokes = [];
    private readonly Dictionary<StrokeId, Stroke> _strokesById = [];
    private readonly Dictionary<Guid, SymbolDecision> _decisions = [];
    private readonly Dictionary<StrokeId, SymbolDecision> _decisionByStroke = [];
    private readonly Dictionary<Guid, ConvertedExpression> _expressions = [];
    private readonly Dictionary<StrokeId, ConvertedExpression> _expressionByStroke = [];
    private readonly SpatialGrid<StrokeId> _strokeIndex = new();
    private readonly Dictionary<StrokeId, long> _drawingOrder = [];
    private long _nextOrder;
    private readonly List<BoardItem> _items = [];
    private readonly Dictionary<ItemId, BoardItem> _itemsById = [];
    private readonly Dictionary<string, byte[]> _images = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, BoardGroup> _groups = [];
    private readonly HashSet<ItemId> _locked = [];
    private readonly Dictionary<Guid, BoardPlace> _places = [];
    private readonly Dictionary<Guid, BoardLink> _links = [];

    // Registro de mudanças (revisão e área), para saber se uma região mudou desde uma fotografia,
    // mesmo que a mudança tenha sido desfeita depois.
    private const int MaxChangeLog = 50_000;
    private readonly Queue<(long Revision, Bounds Area)> _changeLog = new();
    private long _oldestLoggedRevision = 1;

    public event EventHandler<DocumentChangedEventArgs>? Changed;

    /// <summary>Aumenta a cada mudança; útil para saber se algo mudou desde uma leitura.</summary>
    public long Revision { get; private set; }

    /// <summary>Traços na ordem em que foram desenhados (a ordem de pintura).</summary>
    public IReadOnlyList<Stroke> Strokes => _strokes;

    public IReadOnlyCollection<SymbolDecision> Decisions => _decisions.Values;

    public IReadOnlyCollection<ConvertedExpression> Expressions => _expressions.Values;

    public Stroke? FindStroke(StrokeId id) => _strokesById.GetValueOrDefault(id);

    /// <summary>Imagens, textos e formas, na ordem de pintura (desenhados antes da escrita à mão).</summary>
    public IReadOnlyList<BoardItem> Items => _items;

    public BoardItem? FindItem(ItemId id) => _itemsById.GetValueOrDefault(id);

    public IEnumerable<BoardItem> ItemsIntersecting(Bounds area) => _items.Where(i => i.Bounds.Intersects(area));

    /// <summary>Grupos de traços e itens que andam juntos.</summary>
    public IReadOnlyCollection<BoardGroup> Groups => _groups.Values;

    /// <summary>Itens travados: não são selecionados, movidos nem apagados por engano.</summary>
    public IReadOnlyCollection<ItemId> LockedItems => _locked;

    public bool IsLocked(ItemId id) => _locked.Contains(id);

    /// <summary>Grupo do traço, se ele estiver em um.</summary>
    public BoardGroup? GroupOf(StrokeId id) => _groups.Values.FirstOrDefault(g => g.Strokes.Contains(id));

    /// <summary>Grupo do item, se ele estiver em um.</summary>
    public BoardGroup? GroupOf(ItemId id) => _groups.Values.FirstOrDefault(g => g.Items.Contains(id));

    internal void AddGroup(BoardGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        _groups[group.Id] = group;
        RaiseChanged(Bounds.Empty);
    }

    internal void RemoveGroup(Guid id)
    {
        _groups.Remove(id);
        RaiseChanged(Bounds.Empty);
    }

    /// <summary>Lugares marcados, na ordem em que foram criados.</summary>
    public IReadOnlyList<BoardPlace> Places => [.. _places.Values];

    public BoardPlace? FindPlace(Guid id) => _places.GetValueOrDefault(id);

    /// <summary>Ligações para lugares e outras lousas.</summary>
    public IReadOnlyCollection<BoardLink> Links => _links.Values;

    internal void PutPlace(BoardPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        _places[place.Id] = place;
        RaiseChanged(Bounds.Empty);
    }

    internal void RemovePlace(Guid id)
    {
        _places.Remove(id);
        RaiseChanged(Bounds.Empty);
    }

    internal void PutLink(BoardLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        _links[link.Id] = link;
        RaiseChanged(Bounds.Empty);
    }

    internal void RemoveLink(Guid id)
    {
        _links.Remove(id);
        RaiseChanged(Bounds.Empty);
    }

    internal void SetLocked(ItemId id, bool locked)
    {
        if (locked ? _locked.Add(id) : _locked.Remove(id))
        {
            RaiseChanged(Bounds.Empty);
        }
    }

    /// <summary>Conteúdo das imagens por chave. Imagens ficam guardadas enquanto o documento existir (para desfazer).</summary>
    public IReadOnlyDictionary<string, byte[]> Images => _images;

    /// <summary>
    /// Verdadeiro se alguma mudança depois de <paramref name="revision"/> tocou a área, inclusive
    /// mudanças desfeitas ou refeitas em seguida. Mudanças antigas demais contam como alteração.
    /// </summary>
    public bool HasChangedSince(long revision, Bounds area)
    {
        if (revision < _oldestLoggedRevision - 1)
        {
            return true;
        }

        return _changeLog.Any(c => c.Revision > revision && c.Area.Intersects(area));
    }

    public SymbolDecision? DecisionFor(StrokeId id) => _decisionByStroke.GetValueOrDefault(id);

    public ConvertedExpression? ExpressionFor(StrokeId id) => _expressionByStroke.GetValueOrDefault(id);

    public ConvertedExpression? FindExpression(Guid id) => _expressions.GetValueOrDefault(id);

    /// <summary>Traços que tocam a área, na ordem em que foram desenhados (usa o índice espacial).</summary>
    public IEnumerable<Stroke> StrokesIntersecting(Bounds area, StrokeKind? kind = null) =>
        _strokeIndex.Query(area)
            .Select(id => _strokesById[id])
            .Where(s => (kind is null || s.Kind == kind) && s.Bounds.Intersects(area))
            .OrderBy(s => _drawingOrder[s.Id]);

    internal int IndexOf(StrokeId id) => _strokes.FindIndex(s => s.Id == id);

    internal int IndexOf(ItemId id) => _items.FindIndex(i => i.Id == id);

    internal void AddImage(string key, byte[] content)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(content);
        _images.TryAdd(key, content);
    }

    internal void InsertItem(BoardItem item, int index)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_itemsById.ContainsKey(item.Id))
        {
            throw new InvalidOperationException($"O item {item.Id} já está no documento.");
        }

        if (item is ImageItem image && !_images.ContainsKey(image.ImageKey))
        {
            throw new InvalidOperationException($"A imagem {image.ImageKey} não está no documento.");
        }

        _items.Insert(Math.Clamp(index, 0, _items.Count), item);
        _itemsById[item.Id] = item;
        RaiseChanged(item.Bounds);
    }

    internal void RemoveItem(ItemId id)
    {
        BoardItem item = RequireItem(id);
        _items.RemoveAt(IndexOf(id));
        _itemsById.Remove(id);
        RaiseChanged(item.Bounds);
    }

    /// <summary>Muda a posição do item na ordem de desenho (o último fica por cima).</summary>
    internal void MoveItem(ItemId id, int index)
    {
        BoardItem item = RequireItem(id);
        _items.RemoveAt(IndexOf(id));
        _items.Insert(Math.Clamp(index, 0, _items.Count), item);
        RaiseChanged(item.Bounds);
    }

    internal void ReplaceItem(BoardItem updated)
    {
        ArgumentNullException.ThrowIfNull(updated);
        BoardItem current = RequireItem(updated.Id);
        _items[IndexOf(updated.Id)] = updated;
        _itemsById[updated.Id] = updated;
        RaiseChanged(current.Bounds.Union(updated.Bounds));
    }

    internal BoardItem RequireItem(ItemId id) =>
        _itemsById.TryGetValue(id, out BoardItem? item)
            ? item
            : throw new InvalidOperationException($"O item {id} não está no documento.");

    internal void InsertStroke(Stroke stroke, int index)
    {
        ArgumentNullException.ThrowIfNull(stroke);
        if (_strokesById.ContainsKey(stroke.Id))
        {
            throw new InvalidOperationException($"O traço {stroke.Id} já está no documento.");
        }

        _strokes.Insert(Math.Clamp(index, 0, _strokes.Count), stroke);
        _strokesById[stroke.Id] = stroke;
        _strokeIndex.Add(stroke.Id, stroke.Bounds);

        // A ordem de desenho é mantida ao desfazer e refazer: o traço volta com o número que já tinha.
        if (!_drawingOrder.ContainsKey(stroke.Id))
        {
            _drawingOrder[stroke.Id] = _nextOrder++;
        }
        RaiseChanged(stroke.Bounds);
    }

    internal void RemoveStroke(StrokeId id)
    {
        Stroke stroke = RequireStroke(id);
        if (_decisionByStroke.ContainsKey(id) || _expressionByStroke.ContainsKey(id))
        {
            throw new InvalidOperationException(
                $"O traço {id} ainda pertence a uma decisão ou expressão; remova-as antes.");
        }

        _strokes.RemoveAt(IndexOf(id));
        _strokesById.Remove(id);
        _strokeIndex.Remove(id, stroke.Bounds);
        RaiseChanged(stroke.Bounds);
    }

    internal void ReplaceStroke(Stroke updated)
    {
        ArgumentNullException.ThrowIfNull(updated);
        Stroke current = RequireStroke(updated.Id);
        _strokes[IndexOf(updated.Id)] = updated;
        _strokesById[updated.Id] = updated;
        _strokeIndex.Remove(updated.Id, current.Bounds);
        _strokeIndex.Add(updated.Id, updated.Bounds);
        RaiseChanged(current.Bounds.Union(updated.Bounds));
    }

    internal void AddDecision(SymbolDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        foreach (StrokeId id in decision.StrokeIds)
        {
            RequireStroke(id);
            if (_decisionByStroke.ContainsKey(id))
            {
                throw new InvalidOperationException($"O traço {id} já tem uma decisão; substitua-a.");
            }
        }

        _decisions[decision.Id] = decision;
        foreach (StrokeId id in decision.StrokeIds)
        {
            _decisionByStroke[id] = decision;
        }

        RaiseChanged(BoundsOf(decision.StrokeIds));
    }

    internal void RemoveDecision(Guid decisionId)
    {
        if (!_decisions.Remove(decisionId, out SymbolDecision? decision))
        {
            throw new InvalidOperationException($"A decisão {decisionId} não está no documento.");
        }

        foreach (StrokeId id in decision.StrokeIds)
        {
            _decisionByStroke.Remove(id);
        }

        RaiseChanged(BoundsOf(decision.StrokeIds));
    }

    internal void AddExpression(ConvertedExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        foreach (StrokeId id in expression.Strokes)
        {
            RequireStroke(id);
            if (_expressionByStroke.ContainsKey(id))
            {
                throw new InvalidOperationException($"O traço {id} já pertence a outra expressão.");
            }
        }

        _expressions[expression.Id] = expression;
        foreach (StrokeId id in expression.Strokes)
        {
            _expressionByStroke[id] = expression;
        }

        RaiseChanged(expression.InkBounds);
    }

    internal void RemoveExpression(Guid expressionId)
    {
        if (!_expressions.Remove(expressionId, out ConvertedExpression? expression))
        {
            throw new InvalidOperationException($"A expressão {expressionId} não está no documento.");
        }

        foreach (StrokeId id in expression.Strokes)
        {
            _expressionByStroke.Remove(id);
        }

        RaiseChanged(expression.InkBounds);
    }

    internal Stroke RequireStroke(StrokeId id) =>
        _strokesById.TryGetValue(id, out Stroke? stroke)
            ? stroke
            : throw new InvalidOperationException($"O traço {id} não está no documento.");

    /// <summary>Área ocupada pelos traços indicados que ainda estão no documento.</summary>
    public Bounds BoundsOf(IEnumerable<StrokeId> ids)
    {
        Bounds area = Bounds.Empty;
        foreach (StrokeId id in ids)
        {
            if (_strokesById.TryGetValue(id, out Stroke? stroke))
            {
                area = area.Union(stroke.Bounds);
            }
        }

        return area;
    }

    private void RaiseChanged(Bounds area)
    {
        Revision++;
        _changeLog.Enqueue((Revision, area));
        while (_changeLog.Count > MaxChangeLog)
        {
            _oldestLoggedRevision = _changeLog.Dequeue().Revision + 1;
        }

        Changed?.Invoke(this, new DocumentChangedEventArgs(area));
    }
}
