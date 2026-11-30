using CSharpMath.Avalonia;

namespace MGR.RenderingSpike;

internal static class BackendCase
{
    internal static void Run(string output)
    {
        var view = new MathView();
        CSharpMathCase.Run(output, "avalonia", view.Painter, latex => view.LaTeX = latex,
            path => Program.Capture(view, path));
    }
}