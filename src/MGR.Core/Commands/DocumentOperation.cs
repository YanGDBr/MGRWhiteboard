using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Commands;

/// <summary>Alteração elementar e reversível do documento. Comandos são listas destas operações.</summary>
internal abstract class DocumentOperation
{
    public abstract void Apply(BoardDocument document);

    public abstract void Revert(BoardDocument document);
}

internal sealed class AddStrokeOperation(Stroke stroke) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.InsertStroke(stroke, document.Strokes.Count);

    public override void Revert(BoardDocument document) => document.RemoveStroke(stroke.Id);
}

internal sealed class RemoveStrokeOperation(StrokeId id) : DocumentOperation
{
    private Stroke? _removed;
    private int _index;

    public override void Apply(BoardDocument document)
    {
        _removed = document.RequireStroke(id);
        _index = document.IndexOf(id);
        document.RemoveStroke(id);
    }

    public override void Revert(BoardDocument document) =>
        document.InsertStroke(_removed ?? throw new InvalidOperationException("Operação não aplicada."), _index);
}

internal sealed class ReplaceStrokeOperation(Stroke before, Stroke after) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.ReplaceStroke(after);

    public override void Revert(BoardDocument document) => document.ReplaceStroke(before);
}

internal sealed class AddItemOperation(BoardItem item, byte[]? imageContent) : DocumentOperation
{
    public override void Apply(BoardDocument document)
    {
        if (item is ImageItem image && imageContent is not null)
        {
            document.AddImage(image.ImageKey, imageContent);
        }

        document.InsertItem(item, document.Items.Count);
    }

    public override void Revert(BoardDocument document) => document.RemoveItem(item.Id);
}

internal sealed class RemoveItemOperation(ItemId id) : DocumentOperation
{
    private BoardItem? _removed;
    private int _index;

    public override void Apply(BoardDocument document)
    {
        _removed = document.RequireItem(id);
        _index = document.IndexOf(id);
        document.RemoveItem(id);
    }

    public override void Revert(BoardDocument document) =>
        document.InsertItem(_removed ?? throw new InvalidOperationException("Operação não aplicada."), _index);
}

internal sealed class AddGroupOperation(BoardGroup group) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.AddGroup(group);

    public override void Revert(BoardDocument document) => document.RemoveGroup(group.Id);
}

internal sealed class RemoveGroupOperation(BoardGroup group) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.RemoveGroup(group.Id);

    public override void Revert(BoardDocument document) => document.AddGroup(group);
}

/// <summary>Põe (ou troca) um lugar; desfazer volta ao anterior ou o tira.</summary>
internal sealed class PutPlaceOperation(BoardPlace place) : DocumentOperation
{
    private BoardPlace? _before;

    public override void Apply(BoardDocument document)
    {
        _before = document.FindPlace(place.Id);
        document.PutPlace(place);
    }

    public override void Revert(BoardDocument document)
    {
        if (_before is null)
        {
            document.RemovePlace(place.Id);
        }
        else
        {
            document.PutPlace(_before);
        }
    }
}

internal sealed class RemovePlaceOperation(BoardPlace place) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.RemovePlace(place.Id);

    public override void Revert(BoardDocument document) => document.PutPlace(place);
}

internal sealed class PutLinkOperation(BoardLink link) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.PutLink(link);

    public override void Revert(BoardDocument document) => document.RemoveLink(link.Id);
}

internal sealed class RemoveLinkOperation(BoardLink link) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.RemoveLink(link.Id);

    public override void Revert(BoardDocument document) => document.PutLink(link);
}

internal sealed class LockItemOperation(ItemId id, bool locked) : DocumentOperation
{
    private bool _before;

    public override void Apply(BoardDocument document)
    {
        _before = document.IsLocked(id);
        document.SetLocked(id, locked);
    }

    public override void Revert(BoardDocument document) => document.SetLocked(id, _before);
}

internal sealed class MoveItemOperation(ItemId id, int to) : DocumentOperation
{
    private int _from;

    public override void Apply(BoardDocument document)
    {
        _from = document.IndexOf(id);
        document.MoveItem(id, to);
    }

    public override void Revert(BoardDocument document) => document.MoveItem(id, _from);
}

internal sealed class ReplaceItemOperation(BoardItem before, BoardItem after) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.ReplaceItem(after);

    public override void Revert(BoardDocument document) => document.ReplaceItem(before);
}

internal sealed class AddDecisionOperation(SymbolDecision decision) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.AddDecision(decision);

    public override void Revert(BoardDocument document) => document.RemoveDecision(decision.Id);
}

internal sealed class RemoveDecisionOperation(SymbolDecision decision) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.RemoveDecision(decision.Id);

    public override void Revert(BoardDocument document) => document.AddDecision(decision);
}

internal sealed class AddExpressionOperation(ConvertedExpression expression) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.AddExpression(expression);

    public override void Revert(BoardDocument document) => document.RemoveExpression(expression.Id);
}

internal sealed class RemoveExpressionOperation(ConvertedExpression expression) : DocumentOperation
{
    public override void Apply(BoardDocument document) => document.RemoveExpression(expression.Id);

    public override void Revert(BoardDocument document) => document.AddExpression(expression);
}
