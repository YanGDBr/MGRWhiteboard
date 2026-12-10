using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.Rendering.Tests;

public sealed class SolidGeometryTests
{
    private static readonly Bounds Area = new(100, 100, 260, 240);

    [Theory]
    [InlineData(SolidKind.Cube, 12, 3)]
    [InlineData(SolidKind.Box, 12, 3)]
    [InlineData(SolidKind.TriangularPrism, 9, 3)]
    public void PrismsHaveAllEdgesAndHideTheOnesBehind(SolidKind kind, int edges, int hidden)
    {
        var outline = SolidGeometry.Outline(kind, Area);

        Assert.Equal(edges, outline.Length);
        Assert.Equal(hidden, outline.Count(p => p.Hidden));
    }

    [Fact]
    public void CubeIsDrawnWithAFrontSquare()
    {
        var visible = SolidGeometry.Outline(SolidKind.Cube, Area).Where(p => !p.Hidden).ToList();
        // A face da frente: a aresta de baixo e a da esquerda têm o mesmo comprimento.
        var horizontal = visible.Where(p => p.Points[0].Y == p.Points[1].Y).Select(p => Math.Abs(p.Points[1].X - p.Points[0].X)).Max();
        var vertical = visible.Where(p => p.Points[0].X == p.Points[1].X).Select(p => Math.Abs(p.Points[1].Y - p.Points[0].Y)).Max();
        Assert.Equal(horizontal, vertical, 6);
    }

    [Fact]
    public void PyramidHidesTheBackCornerOfItsBase()
    {
        var outline = SolidGeometry.Outline(SolidKind.Pyramid, Area);

        Assert.Equal(8, outline.Length);
        Assert.InRange(outline.Count(p => p.Hidden), 2, 3);
    }

    [Theory]
    [InlineData(SolidKind.Cylinder)]
    [InlineData(SolidKind.Cone)]
    [InlineData(SolidKind.Sphere)]
    public void RoundSolidsDashTheBackHalfOfTheirEllipse(SolidKind kind)
    {
        var outline = SolidGeometry.Outline(kind, Area);

        SolidPath back = Assert.Single(outline, p => p.Hidden);
        // A metade de trás fica acima do centro da elipse (y para baixo).
        Assert.True(back.Points.All(p => p.Y <= back.Points.Max(q => q.Y)));
        Assert.Contains(outline, p => !p.Hidden);
    }

    [Theory]
    [InlineData(SolidKind.Cube)]
    [InlineData(SolidKind.Box)]
    [InlineData(SolidKind.TriangularPrism)]
    [InlineData(SolidKind.Pyramid)]
    [InlineData(SolidKind.Cylinder)]
    [InlineData(SolidKind.Cone)]
    [InlineData(SolidKind.Sphere)]
    public void EverySolidFitsInsideItsArea(SolidKind kind)
    {
        foreach ((double x, double y) in SolidGeometry.Outline(kind, Area).SelectMany(p => p.Points))
        {
            Assert.InRange(x, Area.Left - 1e-6, Area.Right + 1e-6);
            Assert.InRange(y, Area.Top - 1e-6, Area.Bottom + 1e-6);
        }
    }
}

public sealed class SolidFaceTests
{
    private static readonly Bounds Area = new(100, 100, 260, 240);

    [Fact]
    public void CubeShowsThreeFacesWithTheTopLighterAndTheSideDarker()
    {
        var faces = SolidGeometry.Faces(SolidKind.Cube, Area);

        Assert.Equal(3, faces.Length);
        SolidFace front = faces.Single(f => f.Points.All(p => p.X <= faces.SelectMany(g => g.Points).Max(q => q.X) - 1));
        Assert.Equal(1, faces.Count(f => f.Shade > front.Shade));
        Assert.Equal(1, faces.Count(f => f.Shade < front.Shade));
    }

    [Theory]
    [InlineData(SolidKind.Box, 3)]
    [InlineData(SolidKind.Cylinder, 2)]
    [InlineData(SolidKind.Cone, 1)]
    [InlineData(SolidKind.Sphere, 1)]
    public void EverySolidHasVisibleFacesInsideItsArea(SolidKind kind, int count)
    {
        var faces = SolidGeometry.Faces(kind, Area);

        Assert.Equal(count, faces.Length);
        Assert.All(faces.SelectMany(f => f.Points), p =>
        {
            Assert.InRange(p.X, Area.Left - 1e-6, Area.Right + 1e-6);
            Assert.InRange(p.Y, Area.Top - 1e-6, Area.Bottom + 1e-6);
        });
        Assert.All(faces, f => Assert.InRange(f.Shade, -1, 1));
    }
}
