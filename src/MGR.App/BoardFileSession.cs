using MGR.Core.Documents;
using MGR.Core.Persistence;

namespace MGR.App;

/// <summary>
/// Estado de arquivo da lousa aberta: caminho, se há alterações não salvas e a cópia de recuperação.
/// O salvamento automático grava só a cópia de recuperação; "Salvar" grava o arquivo da pessoa e
/// apaga a cópia. Se o app fechar com alterações não salvas, a cópia fica para ser recuperada.
/// </summary>
public sealed class BoardFileSession(string recoveryPath)
{
    private BoardDocument? _document;
    private long _savedRevision;
    private long _recoveredRevision;

    /// <summary>%LocalAppData%\MGRWhiteboard\recovery\autosave.mgrwb</summary>
    public static string DefaultRecoveryPath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MGRWhiteboard",
            "recovery",
            "autosave" + BoardFile.Extension);

    public string RecoveryPath { get; } = recoveryPath;

    public string? CurrentPath { get; private set; }

    public bool IsDirty => _document is not null && _document.Revision != _savedRevision;

    public bool HasRecovery => File.Exists(RecoveryPath);

    /// <summary>Nome para o título da janela.</summary>
    public string? FileName => CurrentPath is null ? null : Path.GetFileNameWithoutExtension(CurrentPath);

    public void Opened(BoardDocument document, string? path)
    {
        _document = document ?? throw new ArgumentNullException(nameof(document));
        CurrentPath = path;
        _savedRevision = document.Revision;
        _recoveredRevision = document.Revision;
    }

    /// <summary>Documento recuperado: tem conteúdo, mas ainda não foi salvo em lugar nenhum.</summary>
    public void Recovered(BoardDocument document)
    {
        Opened(document, null);
        _savedRevision = -1;
    }

    /// <summary>O arquivo aberto mudou de nome ou de lugar (pela biblioteca); o conteúdo é o mesmo.</summary>
    public void Relocated(string path) => CurrentPath = path ?? throw new ArgumentNullException(nameof(path));

    public void SaveAs(string path)
    {
        ArgumentNullException.ThrowIfNull(_document);
        BoardFile.Save(_document, path);
        CurrentPath = path;
        _savedRevision = _document.Revision;
        DiscardRecovery();
    }

    /// <summary>Grava a cópia de recuperação se houve mudança desde a última. Devolve se gravou.</summary>
    public bool Autosave()
    {
        if (_document is null || !IsDirty || _document.Revision == _recoveredRevision)
        {
            return false;
        }

        BoardFile.Save(_document, RecoveryPath);
        _recoveredRevision = _document.Revision;
        return true;
    }

    public BoardDocument LoadRecovery() => BoardFile.Load(RecoveryPath);

    public void DiscardRecovery()
    {
        if (File.Exists(RecoveryPath))
        {
            File.Delete(RecoveryPath);
        }
    }
}
