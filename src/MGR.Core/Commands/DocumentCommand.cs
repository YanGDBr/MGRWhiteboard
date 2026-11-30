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

/// <summary>
/// Comando formado por uma sequência de operações elementares; desfaz na ordem inversa.
/// É atômico: se uma operação falhar, as já aplicadas são revertidas e o documento volta
/// ao estado anterior antes de a exceção seguir adiante.
/// </summary>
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

    internal IReadOnlyList<DocumentOperation> Operations => _operations;

    public void Apply(BoardDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        int applied = 0;
        try
        {
            for (; applied < _operations.Count; applied++)
            {
                _operations[applied].Apply(document);
            }
        }
        catch
        {
            for (int i = applied - 1; i >= 0; i--)
            {
                _operations[i].Revert(document);
            }

            throw;
        }
    }

    public void Revert(BoardDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        int reverted = _operations.Count;
        try
        {
            for (; reverted > 0; reverted--)
            {
                _operations[reverted - 1].Revert(document);
            }
        }
        catch
        {
            for (int i = reverted; i < _operations.Count; i++)
            {
                _operations[i].Apply(document);
            }

            throw;
        }
    }
}
