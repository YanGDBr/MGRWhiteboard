using Avalonia.Threading;

using MGR.Core.Persistence;

namespace MGR.App;

/// <summary>
/// Salvamento automático das lousas da biblioteca (U16): a lousa é gravada sozinha uns 2 s depois da última mudança
/// (e no máximo a cada 10 s enquanto a pessoa não para), ao trocar de lousa, ao sair da janela e ao fechar, sem
/// perguntar nada. Uma lousa nova ganha casa na biblioteca ("Sem título N") na primeira mudança. A gravação é
/// atômica (arquivo temporário trocado no fim) e, antes de gravar por cima, a versão anterior vai para
/// <c>.versoes</c>. Lousas de fora da biblioteca continuam como antes: cópia de recuperação e pergunta ao fechar.
/// </summary>
public partial class MainWindow
{
    /// <summary>Tempo parado depois da última mudança até salvar.</summary>
    private static readonly TimeSpan LibrarySaveDelay = TimeSpan.FromSeconds(2);

    /// <summary>Intervalo máximo sem salvar enquanto a lousa muda sem parar.</summary>
    private static readonly TimeSpan LibrarySaveMaxDelay = TimeSpan.FromSeconds(10);

    private readonly DispatcherTimer _librarySaveTimer = new() { Interval = LibrarySaveDelay };
    private DateTime? _unsavedSince;
    private bool _versionKept;

    private void SetUpAutoSave()
    {
        _librarySaveTimer.Tick += (_, _) => SaveLibraryBoardNow();
        Deactivated += (_, _) => SaveLibraryBoardNow();
    }

    /// <summary>A lousa aberta mora na biblioteca (ou ainda não tem casa e vai ganhar uma lá).</summary>
    internal bool IsLibraryBoard => _library is not null && (_session.CurrentPath is not { } path || _library.Contains(path));

    /// <summary>Lousa trocada: a primeira gravação dela nesta sessão guarda a versão anterior.</summary>
    private void ResetAutoSave()
    {
        _librarySaveTimer.Stop();
        _unsavedSince = null;
        _versionKept = false;
    }

    /// <summary>O documento mudou: agenda a gravação (ou grava já, se está sem salvar há muito tempo).</summary>
    private void ScheduleLibrarySave()
    {
        if (!IsLibraryBoard || !_session.IsDirty)
        {
            return;
        }

        DateTime now = DateTime.Now;
        _unsavedSince ??= now;
        if (now - _unsavedSince.Value >= LibrarySaveMaxDelay)
        {
            SaveLibraryBoardNow();
            return;
        }

        _librarySaveTimer.Stop();
        _librarySaveTimer.Start();
    }

    /// <summary>
    /// Grava a lousa da biblioteca se houver mudança. Devolve verdadeiro se ela está salva no fim (ou não é da
    /// biblioteca, ou não havia o que salvar). Uma falha (disco cheio, arquivo bloqueado) vira aviso, e a cópia de
    /// recuperação é gravada para não perder nada.
    /// </summary>
    internal bool SaveLibraryBoardNow()
    {
        _librarySaveTimer.Stop();
        if (!IsLibraryBoard || !_session.IsDirty)
        {
            return true;
        }

        bool housed = _session.CurrentPath is null;
        string path = _session.CurrentPath ?? _library.NewBoardPath(Text("Library.NewBoardName"));
        try
        {
            if (!housed && BoardVersions.Snapshot(_library.Root, path, DateTime.Now, firstInSession: !_versionKept) is not null)
            {
                _versionKept = true;
            }

            _session.SaveAs(path);
            _versionKept = true;
            _unsavedSince = null;
            UpdateTitle();
            if (housed)
            {
                _recent.Add(path);
                UpdateRecentMenu();
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText.Text = Format("File.AutoSaveFailed", ex.Message);
            ShowToast();
            AutosaveNow();
            return false;
        }
    }
}
