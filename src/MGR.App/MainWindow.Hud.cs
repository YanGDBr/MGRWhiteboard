using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using MGR.App.Settings;

namespace MGR.App;

/// <summary>
/// Tamanho da interface: os painéis flutuantes crescem ou encolhem a partir do canto em que estão presos
/// (a barra de ferramentas, a partir de baixo e do meio), então continuam no mesmo lugar.
/// </summary>
public partial class MainWindow
{
    internal static double HudScale(HudSize size) => size switch
    {
        HudSize.Small => 0.85,
        HudSize.Large => 1.15,
        HudSize.ExtraLarge => 1.3,
        _ => 1,
    };

    private void ApplyHudSize(HudSize size)
    {
        double scale = HudScale(size);
        (Control Panel, RelativePoint Origin)[] panels =
        [
            (TopLeftPanel, new RelativePoint(0, 0, RelativeUnit.Relative)),
            (TopRightPanel, new RelativePoint(1, 0, RelativeUnit.Relative)),
            (BottomPanel, new RelativePoint(0.5, 1, RelativeUnit.Relative)),
            (ZoomPanel, new RelativePoint(0, 1, RelativeUnit.Relative)),
            (PalettePanel, new RelativePoint(0.5, 0, RelativeUnit.Relative)),
            (StatusToast, new RelativePoint(0.5, 0, RelativeUnit.Relative)),
            (ReplayPanel, new RelativePoint(0.5, 0, RelativeUnit.Relative)),
            (RecoveryBanner, new RelativePoint(0.5, 0, RelativeUnit.Relative)),
        ];
        foreach ((Control panel, RelativePoint origin) in panels)
        {
            panel.RenderTransformOrigin = origin;
            panel.RenderTransform = Math.Abs(scale - 1) < 1e-9 ? null : new ScaleTransform(scale, scale);
        }

        PositionGuide();
    }
}
