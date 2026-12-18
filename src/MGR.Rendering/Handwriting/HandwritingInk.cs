using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Rendering.Ink;

namespace MGR.Rendering.Handwriting;

/// <summary>Traço da escrita caprichada pronto para desenhar, nas coordenadas do layout.</summary>
/// <param name="Points">Trajetória da caneta. Pontos mais juntos indicam caneta mais lenta, e o traço sai mais grosso ali.</param>
/// <param name="Width">Espessura base da caneta.</param>
/// <param name="SourceStrokes">Traços manuscritos que o símbolo representa (para colorir a seleção e a borracha).</param>
public sealed record HandwrittenStroke(ImmutableArray<InkPoint> Points, double Width, ImmutableArray<StrokeId> SourceStrokes);

/// <summary>
/// Notação escrita à mão: os traços e os glifos que ficam com uma fonte (a manuscrita escolhida, ou a de
/// reserva para os símbolos sem traçado).
/// </summary>
public sealed record HandwrittenFormula(ImmutableArray<HandwrittenStroke> Strokes, ImmutableArray<PlacedGlyph> FallbackGlyphs);

/// <summary>
/// Escreve uma notação já montada (<see cref="MathLayout"/>) com a escrita à mão caprichada.
/// </summary>
/// <remarks>
/// Para não parecer uma fonte, cada símbolo é escrito com pequenas diferenças de tamanho, inclinação,
/// posição e tremor do traço, sorteadas a partir de uma semente: a mesma expressão sai sempre igual, e
/// duas letras iguais nunca saem idênticas. A caneta anda mais devagar no começo e no fim do traço e
/// nas curvas fechadas; o contorno (<see cref="StrokeOutline"/>) engrossa onde ela anda devagar, como
/// uma caneta de verdade.
/// </remarks>
public static class HandwritingInk
{
    /// <summary>Quanto o ponto (pingo do i, multiplicação) é mais grosso que a caneta.</summary>
    private const double DotScale = 1.6;

    /// <summary>Opções do contorno para os traços da caneta escolhida.</summary>
    public static StrokeOutlineOptions OutlineOptions(double width, HandwritingPen pen = HandwritingPen.Neat)
    {
        HandwritingPenStyle style = HandwritingPenStyle.For(pen);
        return new StrokeOutlineOptions
        {
            Size = width,
            Thinning = style.Thinning,
            Smoothing = 0.5,
            Streamline = 0.1,
            SimulatePressure = style.Thinning > 0,
            TaperStart = 0,
            TaperEnd = width * style.TaperEnd,
            Last = true,
        };
    }

    /// <summary>
    /// Escreve a notação com a caneta escolhida. <paramref name="seed"/> decide as pequenas variações (use
    /// algo estável, como o id da expressão). Os glifos aceitos por <paramref name="typedByFont"/> (os que uma
    /// fonte manuscrita escolhida tem) não viram traços: vão para <see cref="HandwrittenFormula.FallbackGlyphs"/>,
    /// e quem desenha os escreve com a fonte. Barras de fração e raízes continuam sendo traços da caneta.
    /// </summary>
    public static HandwrittenFormula Write(
        MathLayout layout, int seed, HandwrittenGlyphs? glyphs = null, HandwritingPen pen = HandwritingPen.Neat, Func<string, bool>? typedByFont = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        glyphs ??= HandwrittenGlyphs.Default;
        HandwritingPenStyle style = HandwritingPenStyle.For(pen);
        var strokes = ImmutableArray.CreateBuilder<HandwrittenStroke>();
        var fallback = ImmutableArray.CreateBuilder<PlacedGlyph>();
        // Uma caneta só para a expressão inteira: expoentes e índices saem com quase a mesma espessura. O tamanho
        // de referência é a mediana: a chave de um sistema, esticada até a altura das linhas, não engrossa o resto.
        double[] sizes = [.. layout.Glyphs.Select(g => g.FontSize).Order()];
        double baseSize = sizes.Length == 0
            ? Math.Max(1e-6, layout.Height / (HandwritingGlyphMeasurer.Ascent + HandwritingGlyphMeasurer.Descent))
            : sizes[sizes.Length / 2];
        int index = 0;
        foreach (PlacedGlyph placed in layout.Glyphs)
        {
            if (typedByFont?.Invoke(placed.Text) == true || !glyphs.CanWrite(placed.Text))
            {
                fallback.Add(placed);
                index++;
                continue;
            }

            double x = placed.X;
            foreach (string character in HandwrittenGlyphs.Characters(placed.Text))
            {
                HandwrittenGlyph glyph = glyphs.TryGet(character, out HandwrittenGlyph? found) ? found : throw new InvalidOperationException(character);
                double width = style.Width * baseSize * Math.Min(1.1, 0.75 + (0.25 * placed.FontSize / baseSize));
                WriteGlyph(strokes, glyph, x, placed.BaselineY, placed.FontSize, width, placed.SourceStrokes, style, new Variation(seed, index++));
                x += glyph.Advance * placed.FontSize;
            }
        }

        foreach (PlacedRule rule in layout.Rules)
        {
            strokes.Add(WriteRule(rule, baseSize, style, new Variation(seed, index++)));
        }

        foreach (PlacedPath placedPath in layout.Paths)
        {
            strokes.Add(WritePath(placedPath, baseSize, style, new Variation(seed, index++)));
        }

        return new HandwrittenFormula(strokes.ToImmutable(), fallback.ToImmutable());
    }

    private static void WriteGlyph(
        ImmutableArray<HandwrittenStroke>.Builder output,
        HandwrittenGlyph glyph,
        double x,
        double baseline,
        double size,
        double width,
        ImmutableArray<StrokeId> sources,
        HandwritingPenStyle pen,
        Variation variation)
    {
        // Variações do símbolo inteiro: tamanho, giro em torno do centro e posição.
        double scale = 1 + (pen.ScaleJitter * variation.Normal());
        double angle = pen.RotationJitterDegrees * Math.PI / 180 * variation.Normal();
        double shiftX = pen.ShiftJitter * 0.6 * variation.Normal();
        double shiftY = pen.ShiftJitter * variation.Normal();
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        double centerX = glyph.Advance / 2, centerY = -0.3;
        double slant = glyph.Symbol.Any(char.IsLetterOrDigit) ? pen.Slant : 0;

        foreach (ImmutableArray<(double X, double Y)> stroke in glyph.Strokes)
        {
            Wobble wobble = variation.NextWobble(pen.Wobble);
            var path = new List<(double X, double Y)>(stroke.Length);
            double along = 0;
            for (int i = 0; i < stroke.Length; i++)
            {
                if (i > 0)
                {
                    along += Distance(stroke[i - 1], stroke[i]);
                }

                (double dx, double dy) = wobble.At(along);
                double ex = ((stroke[i].X - centerX) * scale) + dx;
                double ey = ((stroke[i].Y - centerY) * scale) + dy;
                double rx = (ex * cos) - (ey * sin) + centerX + shiftX;
                double ry = (ex * sin) + (ey * cos) + centerY + shiftY;
                path.Add((x + ((rx - (slant * ry)) * size), baseline + (ry * size)));
            }

            if (HandwrittenGlyph.IsDot(stroke))
            {
                output.Add(new HandwrittenStroke([new InkPoint(path[0].X, path[0].Y, 0)], width * DotScale, sources));
            }
            else
            {
                output.Add(new HandwrittenStroke(Pace(path, size), width, sources));
            }
        }
    }

    /// <summary>Barra de fração à mão: levemente curva, com as pontas um pouco fora do lugar.</summary>
    private static HandwrittenStroke WriteRule(PlacedRule rule, double size, HandwritingPenStyle pen, Variation variation)
    {
        double y = rule.Y + (rule.Thickness / 2);
        double left = rule.X + (0.02 * size * variation.Normal());
        double right = rule.X + rule.Width + (0.02 * size * variation.Normal());
        double startY = y + (0.012 * size * variation.Normal());
        double endY = y + (0.012 * size * variation.Normal());
        double sag = 0.015 * size * variation.Normal();
        var path = new List<(double X, double Y)>();
        int steps = Math.Max(8, (int)((right - left) / (0.008 * size)));
        for (int k = 0; k <= steps; k++)
        {
            double t = (double)k / steps;
            path.Add((left + ((right - left) * t), startY + ((endY - startY) * t) + (sag * 4 * t * (1 - t))));
        }

        return new HandwrittenStroke(Pace(path, size), pen.Width * size, rule.SourceStrokes);
    }

    /// <summary>Sinal da raiz à mão: um traço só, com os cantos um pouco fora do lugar.</summary>
    private static HandwrittenStroke WritePath(PlacedPath placed, double size, HandwritingPenStyle pen, Variation variation)
    {
        var corners = placed.Points
            .Select(p => (X: p.X + (0.012 * size * variation.Normal()), Y: p.Y + (0.012 * size * variation.Normal())))
            .ToList();
        var path = new List<(double X, double Y)> { corners[0] };
        for (int i = 1; i < corners.Count; i++)
        {
            (double X, double Y) from = corners[i - 1], to = corners[i];
            int steps = Math.Max(2, (int)(Distance(from, to) / (0.008 * size)));
            for (int k = 1; k <= steps; k++)
            {
                double t = (double)k / steps;
                path.Add((from.X + ((to.X - from.X) * t), from.Y + ((to.Y - from.Y) * t)));
            }
        }

        return new HandwrittenStroke(Pace(path, size), pen.Width * size, placed.SourceStrokes);
    }

    /// <summary>
    /// Ritmo da caneta: refaz a trajetória com passos curtos onde a caneta anda devagar (começo, fim e
    /// curvas fechadas) e longos onde ela corre. O contorno simula a pressão pela distância entre pontos.
    /// </summary>
    internal static ImmutableArray<InkPoint> Pace(IReadOnlyList<(double X, double Y)> path, double size)
    {
        if (path.Count < 2)
        {
            return [.. path.Select(p => new InkPoint(p.X, p.Y, 0))];
        }

        double[] along = new double[path.Count];
        for (int i = 1; i < path.Count; i++)
        {
            along[i] = along[i - 1] + Distance(path[i - 1], path[i]);
        }

        double total = along[^1];
        if (total <= 1e-9)
        {
            return [new InkPoint(path[0].X, path[0].Y, 0)];
        }

        var result = ImmutableArray.CreateBuilder<InkPoint>();
        result.Add(new InkPoint(path[0].X, path[0].Y, 0));
        double next = Step(0);
        long time = 0;
        for (int i = 1; i < path.Count; i++)
        {
            if (along[i] >= next || i == path.Count - 1)
            {
                time += 8;
                result.Add(new InkPoint(path[i].X, path[i].Y, time));
                next = along[i] + Step(i);
            }
        }

        return result.ToImmutable();

        double Step(int i)
        {
            double u = along[i] / total;
            double ease = Math.Clamp(Math.Min(u / 0.15, (1 - u) / 0.2), 0, 1);
            double speed = Math.Max(0.15, Math.Pow(ease, 0.7)) / (1 + (0.06 * Curvature(i) * size));
            return size * (0.012 + (0.024 * speed));
        }

        // Curvatura pela mudança de direção numa janela em volta do ponto (radianos por unidade de comprimento).
        double Curvature(int i)
        {
            int before = i, after = i;
            double window = 0.02 * size;
            while (before > 0 && along[i] - along[before] < window)
            {
                before--;
            }

            while (after < path.Count - 1 && along[after] - along[i] < window)
            {
                after++;
            }

            if (before == i || after == i)
            {
                return 0;
            }

            double a = Math.Atan2(path[i].Y - path[before].Y, path[i].X - path[before].X);
            double b = Math.Atan2(path[after].Y - path[i].Y, path[after].X - path[i].X);
            double turn = Math.Abs(Math.IEEERemainder(b - a, 2 * Math.PI));
            return turn / Math.Max(1e-9, along[after] - along[before]);
        }
    }

    private static double Distance((double X, double Y) a, (double X, double Y) b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    /// <summary>Tremor suave ao longo do traço: duas ondas de fase e frequência sorteadas, em em.</summary>
    private readonly record struct Wobble(double Ax, double Fx, double Px, double Ay, double Fy, double Py)
    {
        public (double X, double Y) At(double along) =>
            (Ax * Math.Sin((Fx * along) + Px), Ay * Math.Sin((Fy * along) + Py));
    }

    /// <summary>Sorteios determinísticos de um símbolo (SplitMix64 a partir da semente e da posição).</summary>
    private sealed class Variation(int seed, int index)
    {
        private ulong _state = ((ulong)(uint)seed << 32) ^ ((ulong)(uint)index * 0x9E3779B97F4A7C15UL) ^ 0xD1B54A32D192ED03UL;

        /// <summary>Aproximadamente normal, com desvio 1, limitada a ±2,5.</summary>
        public double Normal()
        {
            double sum = 0;
            for (int k = 0; k < 4; k++)
            {
                sum += Uniform();
            }

            return Math.Clamp((sum - 2) * Math.Sqrt(3), -2.5, 2.5);
        }

        public Wobble NextWobble(double amplitude) => new(
            amplitude * (0.5 + Uniform()), 2 * Math.PI * (1.2 + (1.8 * Uniform())), 2 * Math.PI * Uniform(),
            amplitude * (0.5 + Uniform()), 2 * Math.PI * (1.2 + (1.8 * Uniform())), 2 * Math.PI * Uniform());

        private double Uniform()
        {
            ulong z = _state += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            z ^= z >> 31;
            return (z >> 11) * (1.0 / (1UL << 53));
        }
    }
}
