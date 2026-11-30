using MGR.Core.Documents;

namespace MGR.Core.Commands;

/// <summary>Pilhas de desfazer e refazer de um documento. Todo comando passa por aqui.</summary>
public sealed class CommandHistory(BoardDocument document)
{
    private readonly Stack<IDocumentCommand> _undo = new();
    private readonly Stack<IDocumentCommand> _redo = new();

    public event EventHandler? Changed;

    public BoardDocument Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public string? UndoDescription => CanUndo ? _undo.Peek().Description : null;

    public string? RedoDescription => CanRedo ? _redo.Peek().Description : null;

    /// <summary>Aplica o comando e o coloca na pilha de desfazer. Comandos vazios são ignorados.</summary>
    public void Execute(IDocumentCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command is DocumentCommand { IsEmpty: true })
        {
            return;
        }

        command.Apply(Document);
        _undo.Push(command);
        _redo.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public bool Undo()
    {
        if (!_undo.TryPop(out IDocumentCommand? command))
        {
            return false;
        }

        command.Revert(Document);
        _redo.Push(command);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (!_redo.TryPop(out IDocumentCommand? command))
        {
            return false;
        }

        command.Apply(Document);
        _undo.Push(command);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
