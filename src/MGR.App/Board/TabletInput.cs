using Avalonia.Controls;
using Avalonia.Input;

namespace MGR.App.Board;

/// <summary>Regras comuns à lousa e às áreas de treino de caligrafia.</summary>
internal static class TabletInput
{
    public static bool BlockTouch(Control area, IPointer pointer) =>
        pointer.Type == PointerType.Touch && TopLevel.GetTopLevel(area) is MainWindow { Settings.IgnoreTouch: true };

    // A palma pode encostar um instante antes da ponta. Ao perder a captura, a área
    // descarta só o gesto de toque em andamento, sem alterar o documento.
    public static void PrioritizePen(IPointer? active, IPointer incoming)
    {
        if (incoming.Type == PointerType.Pen && active?.Type == PointerType.Touch)
        {
            active.Capture(null);
        }
    }

    public static bool UsePressure(Control area, IPointer pointer) =>
        pointer.Type == PointerType.Pen && TopLevel.GetTopLevel(area) is not MainWindow { Settings.PenPressure: false };

    public static float? Pressure(PointerPoint point, bool enabled) => !enabled ? null :
        float.IsFinite(point.Properties.Pressure) ? Math.Clamp(point.Properties.Pressure, 0, 1) : 0.5f;

    public static bool IsEraser(PointerPoint point) => point.Pointer.Type == PointerType.Pen
        && (point.Properties.IsEraser || point.Properties.IsInverted);
}
