using MGR.Core.Geometry;

namespace MGR.Recognition.SecondOpinion;

internal sealed record Screen2TexImage(int Width, int Height, float[] Pixels)
{
    private const double SymbolSize = 48;
    private const double PenRadius = 3.5 / 2;
    private const int DrawMargin = 20;
    private const int Stride = 16;

    public static Screen2TexImage? Create(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        Bounds area = Bounds.Empty;
        var sizes = new List<double>();
        foreach (IReadOnlyList<InkPoint> stroke in strokes)
        {
            Bounds box = Bounds.Empty;
            foreach (InkPoint point in stroke)
            {
                if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
                {
                    throw new ArgumentException("As coordenadas dos traços precisam ser finitas.", nameof(strokes));
                }

                box = box.Include(point.X, point.Y);
            }

            if (!box.IsEmpty)
            {
                area = area.Union(box);
                sizes.Add(Math.Max(Math.Max(box.Width, box.Height), 1e-6));
            }
        }

        if (area.IsEmpty)
        {
            return null;
        }

        sizes.Sort();
        double typicalSize = (sizes[(sizes.Count - 1) / 2] + sizes[sizes.Count / 2]) / 2;
        double longestSide = Math.Max(Math.Max(area.Width, area.Height), 1e-6);
        double scale = Math.Min(SymbolSize / typicalSize, 1500 / longestSide);
        int width = (int)((area.Width * scale) + (2 * DrawMargin));
        int height = (int)((area.Height * scale) + (2 * DrawMargin));
        var pixels = new byte[width * height];
        Array.Fill(pixels, byte.MaxValue);

        foreach (IReadOnlyList<InkPoint> stroke in strokes)
        {
            if (stroke.Count == 0)
            {
                continue;
            }

            InkPoint from = ToPixel(stroke[0], area, scale);
            if (stroke.Count == 1)
            {
                DrawSegment(pixels, width, height, from, from);
            }

            for (int i = 1; i < stroke.Count; i++)
            {
                InkPoint to = ToPixel(stroke[i], area, scale);
                DrawSegment(pixels, width, height, from, to);
                from = to;
            }
        }

        return CropAndResize(pixels, width, height);
    }

    private static InkPoint ToPixel(InkPoint point, Bounds area, double scale) =>
        new(((point.X - area.Left) * scale) + DrawMargin, ((point.Y - area.Top) * scale) + DrawMargin, 0);

    private static void DrawSegment(byte[] pixels, int width, int height, InkPoint from, InkPoint to)
    {
        const double reach = PenRadius + 0.5;
        int left = Math.Max(0, (int)Math.Floor(Math.Min(from.X, to.X) - reach));
        int top = Math.Max(0, (int)Math.Floor(Math.Min(from.Y, to.Y) - reach));
        int right = Math.Min(width, (int)Math.Ceiling(Math.Max(from.X, to.X) + reach));
        int bottom = Math.Min(height, (int)Math.Ceiling(Math.Max(from.Y, to.Y) + reach));
        double dx = to.X - from.X;
        double dy = to.Y - from.Y;
        double lengthSquared = (dx * dx) + (dy * dy);
        for (int y = top; y < bottom; y++)
        {
            double py = y + 0.5 - from.Y;
            for (int x = left; x < right; x++)
            {
                double px = x + 0.5 - from.X;
                double t = lengthSquared == 0 ? 0 : Math.Clamp(((px * dx) + (py * dy)) / lengthSquared, 0, 1);
                double rx = px - (t * dx);
                double ry = py - (t * dy);
                double distance = Math.Sqrt((rx * rx) + (ry * ry));
                double coverage = Math.Clamp(reach - distance, 0, 1);
                int index = (y * width) + x;
                pixels[index] = Math.Min(pixels[index], (byte)Math.Round(255 * (1 - coverage)));
            }
        }
    }

    private static Screen2TexImage CropAndResize(byte[] pixels, int width, int height)
    {
        int left = width, top = height, right = 0, bottom = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (pixels[(y * width) + x] < 207)
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x + 1);
                    bottom = Math.Max(bottom, y + 1);
                }
            }
        }

        int margin = (int)Math.Round((0.1 * Math.Min(right - left, bottom - top)) + 2);
        left = Math.Max(left - margin, 0);
        top = Math.Max(top - margin, 0);
        int cropWidth = Math.Min(right + margin, width) - left;
        int cropHeight = Math.Min(bottom + margin, height) - top;
        double scale = Math.Min(Math.Sqrt(80000.0 / (cropWidth * cropHeight)), 3);
        scale = Math.Min(Math.Max(scale, 32.0 / cropHeight), 1600.0 / cropWidth);
        int resizedWidth = Math.Max(1, (int)Math.Round(cropWidth * scale));
        int resizedHeight = Math.Max(1, (int)Math.Round(cropHeight * scale));

        var horizontal = new byte[resizedWidth * cropHeight];
        for (int y = 0; y < cropHeight; y++)
        {
            ResizeLine(pixels.AsSpan(((top + y) * width) + left), cropWidth, 1,
                horizontal.AsSpan(y * resizedWidth), resizedWidth);
        }

        int paddedWidth = Pad(resizedWidth);
        int paddedHeight = Pad(resizedHeight);
        var column = new byte[resizedHeight];
        var output = new float[paddedWidth * paddedHeight];
        Array.Fill(output, 1);
        for (int x = 0; x < resizedWidth; x++)
        {
            ResizeLine(horizontal.AsSpan(x), cropHeight, resizedWidth, column, resizedHeight);
            for (int y = 0; y < resizedHeight; y++)
            {
                output[(y * paddedWidth) + x] = (column[y] / 127.5f) - 1;
            }
        }

        return new Screen2TexImage(paddedWidth, paddedHeight, output);
    }

    private static int Pad(int size) => ((size + Stride - 1) / Stride) * Stride;

    private static void ResizeLine(ReadOnlySpan<byte> input, int inputCount, int inputStep,
        Span<byte> output, int outputCount)
    {
        double ratio = (double)inputCount / outputCount;
        // O filtro triangular se alarga na redução para integrar os pixels de origem.
        double radius = Math.Max(1, ratio);
        for (int i = 0; i < outputCount; i++)
        {
            double center = ((i + 0.5) * ratio) - 0.5;
            int start = Math.Max(0, (int)Math.Ceiling(center - radius));
            int end = Math.Min(inputCount - 1, (int)Math.Floor(center + radius));
            double sum = 0, weightSum = 0;
            for (int j = start; j <= end; j++)
            {
                double weight = 1 - (Math.Abs(j - center) / radius);
                sum += weight * input[j * inputStep];
                weightSum += weight;
            }

            output[i] = (byte)Math.Floor((sum / weightSum) + 0.5);
        }
    }
}