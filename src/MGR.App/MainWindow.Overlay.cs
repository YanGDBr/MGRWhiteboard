using Avalonia.Controls;
using Avalonia.Input;

namespace MGR.App;

/// <summary>
/// Camada para painéis grandes dentro da janela (preferências, caligrafia): fundo escurecido sobre a lousa e um cartão
/// no meio. Fecha pelo ✕ do painel, pela Esc ou pelo clique fora do cartão. Um painel por vez.
/// </summary>
public partial class MainWindow
{
    private Action? _closeOverlay;

    /// <summary>Há um painel aberto por cima da lousa.</summary>
    internal bool IsOverlayOpen => OverlayLayer.IsVisible;

    /// <summary>O painel aberto por cima da lousa, se houver.</summary>
    internal Control? OverlayContent => OverlayCard.Child as Control;

    private void SetUpOverlay()
    {
        OverlayBackdrop.PointerPressed += (_, e) =>
        {
            CloseOverlay();
            e.Handled = true;
        };

        // Na volta do evento: se o painel não usou a Esc (por exemplo, para cancelar um atalho), ela fecha o painel.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (IsOverlayOpen && e.Key == Key.Escape && !e.Handled)
            {
                CloseOverlay();
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Bubble);
    }

    /// <summary>Mostra o painel; <paramref name="close"/> é chamado para fechá-lo (Esc ou clique fora).</summary>
    private void ShowOverlay(Control content, Action close)
    {
        CloseOverlay();
        CloseDoubtPanel();
        _closeOverlay = close;

        // Painel com largura própria (uma escolha rápida) fica no tamanho dele, no meio; os grandes ocupam o cartão.
        bool compact = !double.IsNaN(content.Width);
        OverlayCard.HorizontalAlignment = compact ? Avalonia.Layout.HorizontalAlignment.Center : Avalonia.Layout.HorizontalAlignment.Stretch;
        OverlayCard.VerticalAlignment = compact ? Avalonia.Layout.VerticalAlignment.Center : Avalonia.Layout.VerticalAlignment.Stretch;
        OverlayCard.Child = content;
        OverlayLayer.IsVisible = true;
        content.Focusable = true;
        content.Focus();
    }

    /// <summary>Pede ao painel aberto que feche (ele chama <see cref="HideOverlay"/>).</summary>
    internal void CloseOverlay()
    {
        Action? close = _closeOverlay;
        _closeOverlay = null;
        close?.Invoke();
        if (OverlayLayer.IsVisible)
        {
            HideOverlay(OverlayCard.Child as Control);
        }
    }

    /// <summary>Tira o painel da tela e devolve o foco à lousa.</summary>
    private void HideOverlay(Control? content)
    {
        if (content is not null && !ReferenceEquals(OverlayCard.Child, content))
        {
            return;
        }

        _closeOverlay = null;
        OverlayCard.Child = null;
        OverlayLayer.IsVisible = false;
        Board.Focus(NavigationMethod.Unspecified);
    }
}
