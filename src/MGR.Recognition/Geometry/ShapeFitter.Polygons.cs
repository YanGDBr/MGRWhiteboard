namespace MGR.Recognition.Geometry;

/// <summary>
/// Polígonos desenhados com o mouse: cantos achados pela virada do traço (e não pela distância entre
/// pontos), então cantos arredondados, tremor e um fim que passa do começo não atrapalham. Cada lado vira
/// uma reta ajustada pela parte do meio dele, e os vértices são os cruzamentos dessas retas. Depois o
/// polígono é classificado e regularizado: quadrado, retângulo, losango, paralelogramo, trapézio;
/// triângulo equilátero, isósceles, retângulo ou escaleno; pentágono e hexágono regulares.
/// </summary>
public static partial class ShapeFitter
{
    private const int LoopSamples = 128;
    private const int TurnWindow = 6;
    private const double CornerTurn = 40 * Math.PI / 180;
    private const double RightTolerance = 10 * Math.PI / 180;
    private const double ParallelTolerance = 10 * Math.PI / 180;
    private const double PolygonSnap = 7 * Math.PI / 180;
    private const double EqualSides = 1.12;
    private const double EqualTriangleSides = 1.08;

    private static Candidate? FitPolygon(Point[] contour)
    {
        Point[] loop = ResampleLoop(contour, LoopSamples);
        List<int>? corners = FindCorners(loop);
        if (corners is null || corners.Count is < 3 or > 6)
        {
            return null;
        }

        int n = corners.Count;
        var lines = new (Point Origin, Point Direction)[n];
        double sumSquared = 0;
        int counted = 0;
        for (int s = 0; s < n; s++)
        {
            List<Point> side = SideSamples(loop, corners[s], corners[(s + 1) % n]);
            if (side.Count < 3)
            {
                return null;
            }

            lines[s] = FitLine(side);
            foreach (Point p in side)
            {
                double distance = Math.Abs((p - lines[s].Origin).Cross(lines[s].Direction));
                if (distance > 0.06)
                {
                    return null;
                }

                sumSquared += distance * distance;
                counted++;
            }
        }

        // Um gesto rápido pode cortar a ponta de um triângulo mesmo com três lados bem retos.
        double cornerLimit = n == 3 && sumSquared / counted < 0.015 * 0.015 ? 0.21 : 0.15;
        var vertices = new Point[n];
        for (int i = 0; i < n; i++)
        {
            (Point Origin, Point Direction) before = lines[(i + n - 1) % n], after = lines[i];
            if (Intersect(before, after) is not { } vertex || (vertex - loop[corners[i]]).Length > cornerLimit)
            {
                return null;
            }

            vertices[i] = vertex;
        }

        if (!IsConvex(vertices) || Enumerable.Range(0, n).Any(i => (vertices[(i + 1) % n] - vertices[i]).Length < 0.06))
        {
            return null;
        }

        (GeometricShapeKind kind, ShapeDetail detail, Point[] regular) = Regularize(vertices);
        return Accept(kind, regular, Math.Sqrt(sumSquared / counted)) is { } candidate ? candidate with { Detail = detail } : null;
    }

    /// <summary>Cantos: picos da virada do traço numa janela de ±<see cref="TurnWindow"/> amostras, acima de 40°.</summary>
    private static List<int>? FindCorners(Point[] loop)
    {
        int n = loop.Length;
        double[] turn = new double[n];
        for (int i = 0; i < n; i++)
        {
            Point incoming = loop[i] - loop[(i - TurnWindow + n) % n];
            Point outgoing = loop[(i + TurnWindow) % n] - loop[i];
            turn[i] = Math.Abs(Math.Atan2(incoming.Cross(outgoing), incoming.Dot(outgoing)));
        }

        var corners = new List<int>();
        for (int i = 0; i < n; i++)
        {
            if (turn[i] < CornerTurn)
            {
                continue;
            }

            bool peak = true;
            for (int d = 1; d <= TurnWindow && peak; d++)
            {
                peak = turn[i] >= turn[(i + d) % n] && turn[i] > turn[(i - d + n) % n];
            }

            if (peak)
            {
                corners.Add(i);
            }
        }

        return corners.Count == 0 ? null : corners;
    }

    /// <summary>Amostras do meio de um lado, sem as pontas arredondadas perto dos cantos.</summary>
    private static List<Point> SideSamples(Point[] loop, int from, int to)
    {
        int n = loop.Length;
        int count = ((to - from + n) % n) - 1;
        int margin = Math.Max(1, Math.Min(TurnWindow / 2, count / 5));
        var side = new List<Point>();
        for (int k = 1 + margin; k <= count - margin; k++)
        {
            side.Add(loop[(from + k) % n]);
        }

        return side;
    }

    /// <summary>Reta pelos pontos (mínimos quadrados totais): o centro e a direção de maior espalhamento.</summary>
    private static (Point Origin, Point Direction) FitLine(List<Point> points)
    {
        var center = new Point(points.Average(p => p.X), points.Average(p => p.Y));
        double xx = 0, xy = 0, yy = 0;
        foreach (Point p in points)
        {
            Point d = p - center;
            xx += d.X * d.X;
            xy += d.X * d.Y;
            yy += d.Y * d.Y;
        }

        double angle = 0.5 * Math.Atan2(2 * xy, xx - yy);
        return (center, new Point(Math.Cos(angle), Math.Sin(angle)));
    }

    private static Point? Intersect((Point Origin, Point Direction) a, (Point Origin, Point Direction) b)
    {
        double denominator = a.Direction.Cross(b.Direction);
        if (Math.Abs(denominator) < Math.Sin(8 * Math.PI / 180))
        {
            return null;
        }

        double t = (b.Origin - a.Origin).Cross(b.Direction) / denominator;
        return a.Origin + (a.Direction * t);
    }

    private static bool IsConvex(Point[] vertices)
    {
        int n = vertices.Length;
        double sign = 0;
        for (int i = 0; i < n; i++)
        {
            double cross = (vertices[(i + 1) % n] - vertices[i]).Cross(vertices[(i + 2) % n] - vertices[(i + 1) % n]);
            if (Math.Abs(cross) < 1e-9 || (sign != 0 && Math.Sign(cross) != sign))
            {
                return false;
            }

            sign = Math.Sign(cross);
        }

        return true;
    }

    /// <summary>Classifica o polígono e o deixa regular dentro das tolerâncias (ângulos de 10°, lados 12%).</summary>
    private static (GeometricShapeKind Kind, ShapeDetail Detail, Point[] Vertices) Regularize(Point[] v) => v.Length switch
    {
        3 => RegularizeTriangle(v),
        4 => RegularizeQuadrilateral(v),
        _ => RegularizeMany(v),
    };

    private static (GeometricShapeKind, ShapeDetail, Point[]) RegularizeTriangle(Point[] v)
    {
        double[] sides = [.. Enumerable.Range(0, 3).Select(i => (v[(i + 1) % 3] - v[i]).Length)];
        Point centroid = (v[0] + v[1] + v[2]) / 3;
        if (sides.Max() / sides.Min() <= EqualTriangleSides)
        {
            // Equilátero: o lado mais horizontal decide o giro, e o vértice oposto fica do lado em que estava.
            int baseIndex = Enumerable.Range(0, 3).MinBy(i => Math.Abs(Math.Sin(Angle(v[(i + 1) % 3] - v[i]))));
            Point baseDirection = SnapDirection(Unit(v[(baseIndex + 1) % 3] - v[baseIndex]));
            double side = sides.Average();
            Point midpoint = centroid - (Toward(baseDirection.Perpendicular, v[(baseIndex + 2) % 3] - centroid) * (side / (2 * Math.Sqrt(3))));
            Point[] regular = new Point[3];
            regular[baseIndex] = midpoint - (baseDirection * (side / 2));
            regular[(baseIndex + 1) % 3] = midpoint + (baseDirection * (side / 2));
            regular[(baseIndex + 2) % 3] = midpoint + (Toward(baseDirection.Perpendicular, v[(baseIndex + 2) % 3] - centroid) * (side * Math.Sqrt(3) / 2));
            return (GeometricShapeKind.Triangle, ShapeDetail.EquilateralTriangle, regular);
        }

        int right = Enumerable.Range(0, 3).MinBy(i => Math.Abs(InteriorAngle(v, i) - (Math.PI / 2)));
        if (Math.Abs(InteriorAngle(v, right) - (Math.PI / 2)) <= RightTolerance)
        {
            // Retângulo: os catetos giram metade do erro cada um até ficarem perpendiculares.
            Point corner = v[right];
            Point a = v[(right + 1) % 3] - corner, b = v[(right + 2) % 3] - corner;
            double turn = Math.Atan2(a.Cross(b), a.Dot(b));
            double error = Math.Sign(turn) * ((Math.PI / 2) - Math.Abs(turn));
            Point ua = Rotate(Unit(a), -error / 2), ub = Rotate(Unit(b), error / 2);
            double snap = SnapCorrection(ua);
            ua = Rotate(ua, snap);
            ub = Rotate(ub, snap);
            double la = a.Length, lb = b.Length;
            bool isosceles = Math.Max(la, lb) / Math.Min(la, lb) <= EqualTriangleSides;
            if (isosceles)
            {
                la = lb = (la + lb) / 2;
            }

            Point[] regular = new Point[3];
            regular[right] = corner;
            regular[(right + 1) % 3] = corner + (ua * la);
            regular[(right + 2) % 3] = corner + (ub * lb);
            return (GeometricShapeKind.Triangle, isosceles ? ShapeDetail.RightIsoscelesTriangle : ShapeDetail.RightTriangle, regular);
        }

        for (int apex = 0; apex < 3; apex++)
        {
            double left = (v[(apex + 1) % 3] - v[apex]).Length, rightSide = (v[(apex + 2) % 3] - v[apex]).Length;
            if (Math.Max(left, rightSide) / Math.Min(left, rightSide) > EqualTriangleSides)
            {
                continue;
            }

            // Isósceles: o vértice entre os lados iguais vai para a mediatriz da base.
            Point q = v[(apex + 1) % 3], r = v[(apex + 2) % 3];
            Point direction = SnapDirection(Unit(r - q));
            Point middle = (q + r) / 2;
            double half = (r - q).Length / 2;
            double height = (v[apex] - middle).Dot(direction.Perpendicular);
            Point[] regular = new Point[3];
            regular[(apex + 1) % 3] = middle - (direction * half);
            regular[(apex + 2) % 3] = middle + (direction * half);
            regular[apex] = middle + (direction.Perpendicular * height);
            return (GeometricShapeKind.Triangle, ShapeDetail.IsoscelesTriangle, regular);
        }

        return (GeometricShapeKind.Triangle, ShapeDetail.ScaleneTriangle, RotateAbout(v, centroid, SnapCorrectionOfSides(v)));
    }

    private static (GeometricShapeKind, ShapeDetail, Point[]) RegularizeQuadrilateral(Point[] v)
    {
        // Uma quina mais torta não transforma o retângulo em trapézio. Nos casos limítrofes,
        // conferimos o conjunto de ângulos e se as duas diagonais têm comprimentos próximos.
        double[] deviations = [.. Enumerable.Range(0, 4).Select(i => Math.Abs(InteriorAngle(v, i) - (Math.PI / 2)))];
        double d02 = (v[0] - v[2]).Length, d13 = (v[1] - v[3]).Length;
        bool rightAngles = deviations.Max() <= RightTolerance ||
            (deviations.Max() <= 1.65 * RightTolerance && deviations.Average() <= RightTolerance
                && Math.Max(d02, d13) < 1.14 * Math.Min(d02, d13));
        double[] sides = [.. Enumerable.Range(0, 4).Select(i => (v[(i + 1) % 4] - v[i]).Length)];
        bool equal = sides.Max() / sides.Min() <= EqualSides;
        double winding = Math.Sign((v[1] - v[0]).Cross(v[2] - v[1]));
        if (rightAngles)
        {
            Point[] rectangle = FitRectangle(v, winding);
            double width = (rectangle[1] - rectangle[0]).Length, height = (rectangle[2] - rectangle[1]).Length;
            if (Math.Max(width, height) / Math.Min(width, height) > EqualSides)
            {
                return (GeometricShapeKind.Rectangle, ShapeDetail.Rectangle, rectangle);
            }

            Point center = (rectangle[0] + rectangle[2]) / 2;
            double side = (width + height) / 2;
            Point x = Unit(rectangle[1] - rectangle[0]), y = Unit(rectangle[3] - rectangle[0]);
            return (GeometricShapeKind.Rectangle, ShapeDetail.Square,
                [center - ((x + y) * (side / 2)), center + ((x - y) * (side / 2)), center + ((x + y) * (side / 2)), center - ((x - y) * (side / 2))]);
        }

        bool firstPair = Parallel(v[1] - v[0], v[2] - v[3]);
        bool secondPair = Parallel(v[2] - v[1], v[3] - v[0]);
        Point centroid = (v[0] + v[1] + v[2] + v[3]) / 4;
        if (firstPair && secondPair && equal)
        {
            // Losango: diagonais perpendiculares, cada uma com o comprimento desenhado.
            Point d1 = SnapDirection(Unit(v[2] - v[0]));
            double h1 = (v[2] - v[0]).Length / 2, h2 = (v[3] - v[1]).Length / 2;
            Point d2 = Toward(d1.Perpendicular, v[1] - centroid);
            return (GeometricShapeKind.Polygon, ShapeDetail.Rhombus, [centroid - (d1 * h1), centroid + (d2 * h2), centroid + (d1 * h1), centroid - (d2 * h2)]);
        }

        if (firstPair && secondPair)
        {
            // Paralelogramo: lados opostos iguais e paralelos, com o mesmo centro.
            Point a = ((v[1] - v[0]) + (v[2] - v[3])) / 2, b = ((v[3] - v[0]) + (v[2] - v[1])) / 2;
            double snap = SnapCorrection(Unit(a));
            a = Rotate(a, snap);
            b = Rotate(b, snap);
            Point start = centroid - ((a + b) / 2);
            return (GeometricShapeKind.Polygon, ShapeDetail.Parallelogram, [start, start + a, start + a + b, start + b]);
        }

        if (firstPair || secondPair)
        {
            return (GeometricShapeKind.Polygon, RegularizeTrapezoid(firstPair ? v : [v[1], v[2], v[3], v[0]], out Point[] trapezoid), firstPair ? trapezoid : [trapezoid[3], trapezoid[0], trapezoid[1], trapezoid[2]]);
        }

        return (GeometricShapeKind.Polygon, ShapeDetail.Quadrilateral, v);
    }

    /// <summary>Trapézio com as bases v0–v1 e v3–v2: bases exatamente paralelas e, se as pernas são iguais, simétrico.</summary>
    private static ShapeDetail RegularizeTrapezoid(Point[] v, out Point[] result)
    {
        Point u = SnapDirection(Unit((v[1] - v[0]) + (v[2] - v[3])));
        Point n = u.Perpendicular;
        double top = ((v[0] + v[1]) / 2).Dot(n), bottom = ((v[2] + v[3]) / 2).Dot(n);
        Point OnLine(Point p, double level) => p + (n * (level - p.Dot(n)));
        result = [OnLine(v[0], top), OnLine(v[1], top), OnLine(v[2], bottom), OnLine(v[3], bottom)];
        double leftLeg = (result[3] - result[0]).Length, rightLeg = (result[2] - result[1]).Length;
        if (Math.Max(leftLeg, rightLeg) / Math.Min(leftLeg, rightLeg) > EqualSides)
        {
            return ShapeDetail.Trapezoid;
        }

        // Isósceles: as duas bases centradas no mesmo eixo.
        double axis = (result.Sum(p => p.Dot(u)) / 4);
        double halfTop = (result[1] - result[0]).Length / 2, halfBottom = (result[2] - result[3]).Length / 2;
        double topSign = Math.Sign((result[1] - result[0]).Dot(u)), bottomSign = Math.Sign((result[2] - result[3]).Dot(u));
        Point Place(double along, double level) => (u * along) + (n * level);
        result = [Place(axis - (topSign * halfTop), top), Place(axis + (topSign * halfTop), top),
            Place(axis + (bottomSign * halfBottom), bottom), Place(axis - (bottomSign * halfBottom), bottom)];
        return ShapeDetail.IsoscelesTrapezoid;
    }

    /// <summary>Pentágono e hexágono: regulares se lados e ângulos quase iguais; senão, como desenhados.</summary>
    private static (GeometricShapeKind, ShapeDetail, Point[]) RegularizeMany(Point[] v)
    {
        int n = v.Length;
        double[] sides = [.. Enumerable.Range(0, n).Select(i => (v[(i + 1) % n] - v[i]).Length)];
        double expected = Math.PI * (n - 2) / n;
        bool regular = sides.Max() / sides.Min() <= 1.25 && Enumerable.Range(0, n).All(i => Math.Abs(InteriorAngle(v, i) - expected) <= 15 * Math.PI / 180);
        ShapeDetail detail = (n, regular) switch
        {
            (5, true) => ShapeDetail.RegularPentagon,
            (5, false) => ShapeDetail.Pentagon,
            (_, true) => ShapeDetail.RegularHexagon,
            _ => ShapeDetail.Hexagon,
        };
        if (!regular)
        {
            return (GeometricShapeKind.Polygon, detail, v);
        }

        Point center = v.Aggregate(new Point(0, 0), (sum, p) => sum + p) / n;
        double radius = v.Average(p => (p - center).Length);
        double winding = Math.Sign((v[1] - v[0]).Cross(v[2] - v[1]));
        double start = Angle(v[0] - center);
        // Um lado na horizontal quando quase: o vértice mais perto do topo (ou da direita, no hexágono) vai para o eixo.
        double step = 2 * Math.PI / n;
        double target = n == 5 ? -Math.PI / 2 : 0;
        double offset = Math.IEEERemainder(start - target, step);
        if (Math.Abs(offset) <= PolygonSnap)
        {
            start -= offset;
        }

        return (GeometricShapeKind.Polygon, detail, [.. Enumerable.Range(0, n).Select(i =>
            center + (new Point(Math.Cos(start + (winding * i * step)), Math.Sin(start + (winding * i * step))) * radius))]);
    }

    private static double InteriorAngle(Point[] v, int i)
    {
        int n = v.Length;
        Point a = v[(i + n - 1) % n] - v[i], b = v[(i + 1) % n] - v[i];
        return Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b)));
    }

    private static bool Parallel(Point a, Point b) => Math.Abs(Math.Atan2(a.Cross(b), a.Dot(b))) <= ParallelTolerance;

    private static Point Unit(Point p) => p / p.Length;

    private static double Angle(Point p) => Math.Atan2(p.Y, p.X);

    private static Point Rotate(Point p, double angle)
    {
        (double sine, double cosine) = Math.SinCos(angle);
        return new Point((p.X * cosine) - (p.Y * sine), (p.X * sine) + (p.Y * cosine));
    }

    private static Point[] RotateAbout(Point[] points, Point center, double angle) =>
        [.. points.Select(p => center + Rotate(p - center, angle))];

    /// <summary>A direção ou a sua perpendicular, com o sentido que aponta para o mesmo lado de <paramref name="reference"/>.</summary>
    private static Point Toward(Point direction, Point reference) => direction.Dot(reference) >= 0 ? direction : direction * -1;

    /// <summary>Giro que leva a direção ao eixo horizontal ou vertical mais próximo, se ela estiver a até 7° dele.</summary>
    private static double SnapCorrection(Point unit)
    {
        double angle = Math.Atan2(unit.Y, unit.X);
        double nearest = Math.Round(angle / (Math.PI / 2)) * (Math.PI / 2);
        return Math.Abs(nearest - angle) <= PolygonSnap ? nearest - angle : 0;
    }

    private static Point SnapDirection(Point unit) => Rotate(unit, SnapCorrection(unit));

    /// <summary>No triângulo escaleno, o lado mais perto de um eixo fica exatamente nele (se a até 7°).</summary>
    private static double SnapCorrectionOfSides(Point[] v) =>
        Enumerable.Range(0, v.Length).Select(i => SnapCorrection(Unit(v[(i + 1) % v.Length] - v[i]))).Where(c => c != 0).DefaultIfEmpty(0).MinBy(Math.Abs);
}

/// <summary>Nome da forma reconhecida, para mostrar à pessoa o que o app entendeu.</summary>
public enum ShapeDetail
{
    None,
    Line,
    Arrow,
    Circle,
    Ellipse,
    Square,
    Rectangle,
    Rhombus,
    Parallelogram,
    Trapezoid,
    IsoscelesTrapezoid,
    Quadrilateral,
    EquilateralTriangle,
    IsoscelesTriangle,
    RightTriangle,
    RightIsoscelesTriangle,
    ScaleneTriangle,
    RegularPentagon,
    Pentagon,
    RegularHexagon,
    Hexagon,
}
