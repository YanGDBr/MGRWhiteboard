using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;

using SkiaSharp;

namespace MGR.RenderingSpike;

internal sealed class SkiaCanvasControl(Action<SKCanvas> draw) : Control
{
    public override void Render(DrawingContext context) => context.Custom(new DrawOperation(new Rect(Bounds.Size), draw));

    private sealed class DrawOperation(Rect bounds, Action<SKCanvas> draw) : ICustomDrawOperation
    {
        public Rect Bounds { get; } = bounds;

        public bool HitTest(Point point) => Bounds.Contains(point);

        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()
                ?? throw new InvalidOperationException("O Avalonia não forneceu uma superfície Skia.");
            using ISkiaSharpApiLease lease = feature.Lease();
            draw(lease.SkCanvas);
        }
    }
}