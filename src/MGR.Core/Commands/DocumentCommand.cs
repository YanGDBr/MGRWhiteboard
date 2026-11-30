using MGR.Core.Documents;

namespace MGR.Core.Commands;

/// <summary>Ação do usuário que pode ser desfeita e refeita.</summary>
public interface IDocumentCommand
{
    /// <summary>Descrição curta, em português, para menus como "Desfazer conversão".</summary>
    string Description { get; }

    void Apply(BoardDocument document);

    void Revert(BoardDocument document);
}

/// <summary>Comando formado por uma sequência de operações elementares; desfaz na ordem inversa.</summary>
public sealed class DocumentCommand : IDocumentCommand
{
    private readonly IReadOnlyList<DocumentOperation> _operations;

    internal DocumentCommand(string description, IReadOnlyList<DocumentOperation> operations)
    {
        Description = description;
        _operations = operations;
    }

    public string Description { get; }

    /// <summary>Verdadeiro quando o comando não muda nada (por exemplo, apagar uma seleção vazia).</summary>
    public bool IsEmpty => _operations.Count == 0;

    public void Apply(BoardDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        foreach (DocumentOperation operation in _operations)
        {
            operation.Apply(document);
        }
    }

    public void Revert(BoardDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        for (int i = _operations.Count - 1; i >= 0; i--)
        {
            _operations[i].Revert(document);
        }
    }
}
