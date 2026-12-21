using MGR.Core.Geometry;

namespace MGR.Rendering.Ink;

internal static class InkEngines
{
    private const double NominalIntervalMs = 8;

    internal static List<CenterlineSample> PointerSamples(IReadOnlyList<InkPoint> points, double width)
    {
        var samples = new List<CenterlineSample>(points.Count);
        InkPoint previous = points[0];
        double time = 0;
        double Radius(InkPoint p) => width * (0.5 + (0.6 * ((p.Pressure ?? 0.5) - 0.5)));
        samples.Add(new(previous.X, previous.Y, time, Radius(previous)));
        for (int i = 1; i < points.Count; i++)
        {
            InkPoint point = points[i];
            if (point.X == previous.X && point.Y == previous.Y)
            {
                continue;
            }

            double elapsed = (double)point.TimestampMs - previous.TimestampMs;
            time = Math.Max(time + (elapsed > 0 ? elapsed : NominalIntervalMs), Math.BitIncrement(time));
            samples.Add(new(point.X, point.Y, time, Radius(point)));
            previous = point;
        }

        return samples;
    }

    internal static IReadOnlyList<CenterlineSample> SignaturePad(
        IReadOnlyList<CenterlineSample> input, double width, double stabilizer)
    {
        // Signature Pad (Szymon Nowak, MIT), a partir de Smoother Signatures da Square.
        // https://github.com/szimek/signature_pad
        // https://developer.squareup.com/blog/smoother-signatures/
        double filteredSpeed = 0;
        double minRadius = 0.25 * width / 2;
        double maxRadius = 1.25 * width / 2;
        CenterlineSample tip = input[0] with { Radius = (minRadius + maxRadius) / 2 };
        var path = new List<CenterlineSample>(input.Count + 1) { tip };
        for (int i = 1; i < input.Count; i++)
        {
            CenterlineSample target = input[i];
            filteredSpeed = CenterlineSample.Mix(filteredSpeed, Speed(input[i - 1], target), 0.7);
            tip = Follow(target, tip, stabilizer * 0.45, width * 0.45) with
            {
                Radius = Math.Max(maxRadius / (1 + filteredSpeed), minRadius),
            };
            path.Add(tip);
        }

        return ReachPointer(path, input[^1]);
    }

    internal static IReadOnlyList<CenterlineSample> Atrament(
        IReadOnlyList<CenterlineSample> input, double width, double stabilizer)
    {
        // O Atrament (Jakub Fiala, MIT) inspira o filtro de posição e a transição gradual da largura.
        // https://github.com/jakubfiala/atrament
        // O estabilizador padrão da lousa (0,5) corresponde à retenção 0,85 do Atrament.
        double retention = stabilizer <= 0.5 ? stabilizer * 1.7 : 0.85 + ((stabilizer - 0.5) * 0.25);
        CenterlineSample tip = input[0];
        var path = new List<CenterlineSample>(input.Count + 1) { tip };
        for (int i = 1; i < input.Count; i++)
        {
            CenterlineSample target = input[i];
            double speed = Speed(input[i - 1], target);
            double targetRadius = width * (0.24 + (0.39 / (1 + (speed / 0.45))));
            double maxChange = width * Math.Min(0.12, (target.TimeMs - tip.TimeMs) * 0.005);
            double radius = tip.Radius + Math.Clamp(targetRadius - tip.Radius, -maxChange, maxChange);
            tip = Follow(target, tip, retention, width * 0.65) with { Radius = radius };
            path.Add(tip);
        }

        return ReachPointer(path, input[^1]);
    }

    internal static IReadOnlyList<CenterlineSample> GoogleInk(
        IReadOnlyList<CenterlineSample> input, double width, double stabilizer)
    {
        // O Ink Stroke Modeler (Google, Apache 2.0) inspira a média móvel dependente da velocidade e
        // a ponta puxada por uma mola com amortecimento. A pressão segue a ideia da pressurePen do Jetpack Ink.
        // https://github.com/google/ink-stroke-modeler
        // https://developer.android.com/reference/androidx/ink/brush/StockBrushes
        CenterlineSample tip = input[0];
        double modelX = tip.X, modelY = tip.Y, velocityX = 0, velocityY = 0;
        double sumX = tip.X, sumY = tip.Y, travel = 0;
        int firstInWindow = 0;
        var path = new List<CenterlineSample>(input.Count + 1) { tip };
        for (int i = 1; i < input.Count; i++)
        {
            CenterlineSample target = input[i];
            double distance = target.DistanceTo(input[i - 1]);
            double elapsed = target.TimeMs - input[i - 1].TimeMs;
            sumX += target.X;
            sumY += target.Y;
            travel += distance;
            while (target.TimeMs - input[firstInWindow].TimeMs > 28)
            {
                CenterlineSample oldest = input[firstInWindow++];
                sumX -= oldest.X;
                sumY -= oldest.Y;
                travel -= oldest.DistanceTo(input[firstInWindow]);
            }

            int count = i - firstInWindow + 1;
            double speed = count == 1 ? distance / elapsed : Math.Max(0, travel) / (target.TimeMs - input[firstInWindow].TimeMs);
            double smoothing = stabilizer * Math.Clamp(1 - (speed / 0.65), 0, 1);
            double anchorX = CenterlineSample.Mix(target.X, sumX / count, smoothing);
            double anchorY = CenterlineSample.Mix(target.Y, sumY / count, smoothing);
            (modelX, velocityX) = AdvanceSpring(modelX, velocityX, anchorX, elapsed);
            (modelY, velocityY) = AdvanceSpring(modelY, velocityY, anchorY, elapsed);
            double targetRadius = width * (0.36 + (0.20 / (1 + (speed / 0.65))));
            tip = LimitLag(target, modelX, modelY, width * 0.65) with
            {
                Radius = CenterlineSample.Mix(tip.Radius, targetRadius, 0.45),
            };
            path.Add(tip);
        }

        return ReachPointer(path, input[^1]);
    }

    internal static IReadOnlyList<CenterlineSample> CatmullRom(
        IReadOnlyList<CenterlineSample> input, double width, double stabilizer)
    {
        // O pipeline WILL documenta a spline centrípeta e inclui a largura nos pontos do caminho.
        // Aqui o estabilizador filtra a largura pela velocidade, mantendo as posições nos nós.
        // https://developer-docs.wacom.com/docs/sdk-for-ink/tech/pipeline/
        CenterlineSample tip = input[0];
        var path = new List<CenterlineSample>(input.Count) { tip };
        for (int i = 1; i < input.Count; i++)
        {
            CenterlineSample point = input[i];
            double speed = Speed(input[i - 1], point);
            double radius = width * (0.29 + (0.31 / (1 + (speed / 0.6))));
            tip = point with { Radius = CenterlineSample.Mix(tip.Radius, radius, 1 - stabilizer) };
            path.Add(tip);
        }

        return path;
    }

    private static double Speed(CenterlineSample previous, CenterlineSample current) =>
        previous.DistanceTo(current) / (current.TimeMs - previous.TimeMs);

    private static CenterlineSample Follow(CenterlineSample target, CenterlineSample previous, double retention, double maxLag) =>
        LimitLag(target, CenterlineSample.Mix(target.X, previous.X, retention),
            CenterlineSample.Mix(target.Y, previous.Y, retention), maxLag);

    private static CenterlineSample LimitLag(CenterlineSample target, double x, double y, double maxLag)
    {
        double distance = double.Hypot(x - target.X, y - target.Y);
        double fraction = distance > maxLag ? maxLag / distance : 1;
        return target with { X = CenterlineSample.Mix(target.X, x, fraction), Y = CenterlineSample.Mix(target.Y, y, fraction) };
    }

    private static List<CenterlineSample> ReachPointer(List<CenterlineSample> path, CenterlineSample pointer)
    {
        // A mesma ponta é desenhada durante e depois do gesto, sem acrescentar um trecho ao soltar.
        if (path[^1].X != pointer.X || path[^1].Y != pointer.Y)
        {
            path.Add(pointer with { Radius = path[^1].Radius });
        }

        return path;
    }

    private static (double Position, double Velocity) AdvanceSpring(double position, double velocity, double anchor, double elapsed)
    {
        // Solução da mola criticamente amortecida com âncora fixa neste intervalo. O limite de
        // tempo descarta a cauda já desprezível da exponencial quando houve uma pausa longa.
        const double frequency = 0.18;
        double dt = Math.Min(elapsed, 160);
        double offset = position - anchor;
        double motion = (velocity + (frequency * offset)) * dt;
        double decay = Math.Exp(-frequency * dt);
        return (anchor + ((offset + motion) * decay), (velocity - (frequency * motion)) * decay);
    }
}
