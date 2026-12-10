using System.Globalization;

namespace MGR.App;

/// <summary>Rever a resolução: o painel de controle (pausar, velocidade, fechar) e os comandos.</summary>
public partial class MainWindow
{
    private void SetUpReplay()
    {
        ReplayPauseButton.Click += (_, _) => Board.ToggleReplayPause();
        ReplaySpeedButton.Click += (_, _) => Board.CycleReplaySpeed();
        ReplayCloseButton.Click += (_, _) => Board.StopReplay();
        Board.ReplayChanged += (_, _) => UpdateReplayPanel();
    }

    /// <summary>Revê a seleção, ou a lousa inteira se nada estiver selecionado.</summary>
    internal bool StartReplay()
    {
        bool started = Board.StartReplay(Board.Selection);
        if (!started)
        {
            StatusText.Text = Text("Replay.Nothing");
            ShowToast();
        }

        return started;
    }

    private void UpdateReplayPanel()
    {
        ReplayPanel.IsVisible = Board.IsReplaying;
        ReplayPauseButton.Content = Text(Board.ReplayPaused ? "Replay.Play" : "Replay.Pause");
        ReplaySpeedButton.Content = Board.ReplaySpeed.ToString("0", CultureInfo.CurrentCulture) + "×";
    }
}
