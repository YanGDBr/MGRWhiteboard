namespace MGR.Rendering.Ink;

/// <summary>Interpolação da linha central do traço e de sua largura.</summary>
public enum InkCurve
{
    Automatic,
    Linear,
    CubicBezier,
    CatmullRom,
    BSpline,
}
