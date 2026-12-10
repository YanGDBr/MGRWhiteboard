using Avalonia;
using Avalonia.Input;

using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App.Board;

/// <summary>Seleção vinda de fora do laço: selecionar tudo, selecionar o que foi colado e onde colar.</summary>
public sealed partial class BoardCanvas
{
    private bool _pointerInside;

    /// <summary>Há traços ou itens selecionados.</summary>
    internal bool HasAnySelection => HasSelection;

    /// <summary>Onde colar: no mouse, se ele está sobre a lousa; senão, no centro da área visível.</summary>
    internal Point PasteTarget
    {
        get
        {
            Bounds visible = VisibleArea;
            return _pointerInside && visible.Contains(_lastPointerBoard.X, _lastPointerBoard.Y)
                ? _lastPointerBoard
                : new Point(visible.CenterX, visible.CenterY);
        }
    }

    /// <summary>Troca a seleção (expressões convertidas entram inteiras, como no laço).</summary>
    internal void Select(IEnumerable<StrokeId> strokes, IEnumerable<ItemId> items)
    {
        ClearSelection();
        BoardDocument? document = Document;
        if (document is null)
        {
            return;
        }

        foreach (StrokeId id in strokes.Where(id => document.FindStroke(id) is not null))
        {
            _selection.Add(id);
            if (document.ExpressionFor(id) is { } expression)
            {
                _selection.UnionWith(expression.Strokes);
            }
        }

        _selectedItems.UnionWith(items.Where(id => document.FindItem(id) is not null));
        InvalidateVisual();
    }

    /// <summary>Seleciona tudo o que há na lousa.</summary>
    internal void SelectAll()
    {
        if (Document is { } document)
        {
            Select(document.Strokes.Select(s => s.Id), document.Items.Select(i => i.Id));
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _pointerInside = true;
        Point board = _viewport.ToBoard(e.GetPosition(this));
        _lastPointerBoard = board;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerInside = false;
    }
}
