using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Rendering.Handwriting;

namespace MGR.Rendering.Tests.Handwriting;

public sealed class HandDrawnFrameTests
{
    private static readonly Bounds Area = new(100, 50, 300, 110);

    [Fact]
    public void BoxSurroundsTheAreaWithAMarginAndClosesPastItsStart()
    {
        ImmutableArray<InkPoint> box = HandDrawnFrames.Draw(FrameKind.Box, Area, seed: 1);
        Bounds bounds = Bounds.FromPoints(box);

        Assert.True(bounds.Left < Area.Left - 5 && bounds.Right > Area.Right + 5);
        Assert.True(bounds.Top < Area.Top - 5 && bounds.Bottom > Area.Bottom + 5);
        Assert.True(bounds.Width < Area.Width + 60, "a margem é discreta");
        // Começa e termina na linha de cima, com o fim passando do começo (para a direita).
        Assert.True(box[^1].X > box[0].X + 10);
        Assert.InRange(box[^1].Y - box[0].Y, -8, 2);
        Assert.True(box.Zip(box.Skip(1)).All(p => p.Second.TimestampMs > p.First.TimestampMs));
    }

    [Fact]
    public void SameSeedDrawsTheSameFrame() =>
        Assert.Equal(HandDrawnFrames.Draw(FrameKind.Box, Area, 7), HandDrawnFrames.Draw(FrameKind.Box, Area, 7));

    [Fact]
    public void BracesSitBesideTheAreaAndSpanItsHeight()
    {
        Bounds left = Bounds.FromPoints(HandDrawnFrames.Draw(FrameKind.BraceLeft, Area, 3));
        Bounds right = Bounds.FromPoints(HandDrawnFrames.Draw(FrameKind.BraceRight, Area, 3));

        Assert.True(left.Right < Area.Left);
        Assert.True(right.Left > Area.Right);
        Assert.True(left.Top <= Area.Top && left.Bottom >= Area.Bottom);
        Assert.InRange(left.Width, 5, 25);
    }

    [Fact]
    public void EmptyAreaIsRejected() =>
        Assert.Throws<ArgumentException>(() => HandDrawnFrames.Draw(FrameKind.Box, Bounds.Empty, 1));
}
