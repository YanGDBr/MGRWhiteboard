using CSharpMath.SkiaSharp;

namespace MGR.RenderingSpike;

internal static class BackendCase
{
    internal static void Run(string output)
    {
        var painter = new MathPainter();
        CSharpMathCase.Run(output, "skia", painter, latex => painter.LaTeX = latex,
            path => Program.Capture(new SkiaCanvasControl(canvas => painter.Draw(canvas, 24, 95)), path));
    }
}