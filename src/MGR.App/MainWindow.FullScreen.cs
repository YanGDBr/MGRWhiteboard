using Avalonia.Controls;

namespace MGR.App;

/// <summary>
/// Tela cheia (F11): a janela ocupa a tela toda, sem a barra de título nem a do Windows. F11 de novo, ou
/// Esc quando não há outra coisa para fechar, volta ao tamanho de antes (normal ou maximizada).
/// </summary>
public partial class MainWindow
{
    private WindowState _beforeFullScreen = WindowState.Normal;

    /// <summary>A janela está em tela cheia.</summary>
    internal bool IsFullScreen => WindowState == WindowState.FullScreen;

    internal void ToggleFullScreen()
    {
        if (IsFullScreen)
        {
            WindowState = _beforeFullScreen;
            StatusText.Text = Text("FullScreen.Off");
        }
        else
        {
            _beforeFullScreen = WindowState == WindowState.Minimized ? WindowState.Normal : WindowState;
            WindowState = WindowState.FullScreen;
            StatusText.Text = Text("FullScreen.On");
        }

        FullScreenMenuItem.IsChecked = IsFullScreen;
        UpdateLibraryVisibility();
        ShowToast();
    }
}
