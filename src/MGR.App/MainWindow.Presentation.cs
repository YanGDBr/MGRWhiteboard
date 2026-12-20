using MGR.App.Board;

namespace MGR.App;

/// <summary>
/// Modo apresentação (F5): esconde os painéis e deixa só a lousa, para explicar para alguém ou se
/// concentrar. As teclas continuam valendo (inclusive a do laser); F5 ou Esc voltam ao normal.
/// </summary>
public partial class MainWindow
{
    /// <summary>Os painéis estão escondidos.</summary>
    internal bool Presenting { get; private set; }

    internal void SetPresenting(bool presenting)
    {
        Presenting = presenting;
        TopLeftPanel.IsVisible = !presenting;
        TopRightPanel.IsVisible = !presenting;
        BottomPanel.IsVisible = !presenting;
        ZoomPanel.IsVisible = !presenting;
        UpdateLibraryVisibility();
        if (presenting)
        {
            PalettePanel.IsVisible = false;
            string laser = KeyLabel(BoardTool.Laser);
            StatusText.Text = Format("Presentation.On", laser.Length > 0 ? laser : "—");
        }
        else
        {
            StatusText.Text = Text("Presentation.Off");
        }

        ShowToast();
    }
}
