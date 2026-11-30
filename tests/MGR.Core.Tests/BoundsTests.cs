using MGR.Core.Geometry;

namespace MGR.Core.Tests;

public sealed class BoundsTests
{
    [Fact]
    public void EmptyIsNeutralForUnion()
    {
        var box = new Bounds(1, 2, 3, 4);

        Assert.Equal(box, Bounds.Empty.Union(box));
        Assert.Equal(box, box.Union(Bounds.Empty));
        Assert.True(Bounds.Empty.IsEmpty);
    }

    [Fact]
    public void DistanceIsZeroWhenTouchingAndEuclideanOtherwise()
    {
        var a = new Bounds(0, 0, 10, 10);

        Assert.Equal(0, a.DistanceTo(new Bounds(10, 0, 20, 10)));
        Assert.Equal(5, a.DistanceTo(new Bounds(13, 14, 20, 20)), precision: 9);
    }

    [Fact]
    public void OverlapRatiosAreRelativeToTheSmallerBox()
    {
        var wide = new Bounds(0, 0, 100, 10);
        var narrow = new Bounds(40, 20, 60, 30);

        Assert.Equal(1, wide.HorizontalOverlapRatio(narrow));
        Assert.Equal(0, wide.VerticalOverlapRatio(narrow));
    }
}
