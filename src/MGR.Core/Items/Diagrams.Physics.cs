using MGR.Core.Ink;

namespace MGR.Core.Items;

/// <summary>Desenhos prontos de física: óptica, ondas, mecânica montada, campos e gráficos de grandezas.</summary>
public static partial class Diagrams
{
    private static bool BuildPhysics(Diagram diagram, Sketch s)
    {
        switch (diagram)
        {
            case Diagram.ConvergingLens:
                Lens(s, converging: true);
                break;
            case Diagram.DivergingLens:
                Lens(s, converging: false);
                break;
            case Diagram.ConcaveMirror:
                SphericalMirror(s, concave: true);
                break;
            case Diagram.ConvexMirror:
                SphericalMirror(s, concave: false);
                break;
            case Diagram.Reflection:
                Reflection(s);
                break;
            case Diagram.Refraction:
                Refraction(s);
                break;
            case Diagram.Prism:
                Prism(s);
                break;
            case Diagram.Wave:
                Wave(s);
                break;
            case Diagram.Pendulum:
                Pendulum(s);
                break;
            case Diagram.MassSpring:
                MassSpring(s);
                break;
            case Diagram.AtwoodPulley:
                AtwoodPulley(s);
                break;
            case Diagram.TablePulley:
                TablePulley(s);
                break;
            case Diagram.Lever:
                Lever(s);
                break;
            case Diagram.LiquidContainer:
                LiquidContainer(s);
                break;
            case Diagram.HydraulicPress:
                HydraulicPress(s);
                break;
            case Diagram.PositiveCharge:
                PointCharge(s, positive: true);
                break;
            case Diagram.NegativeCharge:
                PointCharge(s, positive: false);
                break;
            case Diagram.Dipole:
                Dipole(s);
                break;
            case Diagram.BarMagnet:
                BarMagnet(s);
                break;
            case Diagram.WireField:
                WireField(s);
                break;
            case Diagram.Solenoid:
                Solenoid(s);
                break;
            case Diagram.PressureVolume:
                PressureVolume(s);
                break;
            case Diagram.HeatingCurve:
                HeatingCurve(s);
                break;
            case Diagram.KinematicsGraphs:
                KinematicsGraphs(s);
                break;
            default:
                return false;
        }

        return true;
    }

    /// <summary>Pontos de um arco de circunferência, do ângulo <paramref name="from"/> ao <paramref name="to"/> (graus, 0 à direita, sentido anti-horário).</summary>
    private static IEnumerable<(double X, double Y)> Arc(double cx, double cy, double r, double from, double to, int steps = 24) =>
        Enumerable.Range(0, steps + 1).Select(i =>
        {
            double a = (from + ((to - from) * i / steps)) * Math.PI / 180;
            return (cx + (r * Math.Cos(a)), cy - (r * Math.Sin(a)));
        });

    /// <summary>Mola em zigue-zague de (x1, y) a (x2, y).</summary>
    private static IEnumerable<(double X, double Y)> Spring(double x1, double x2, double y, int turns = 8, double amplitude = 10)
    {
        yield return (x1, y);
        double step = (x2 - x1) / ((2 * turns) + 2);
        for (int i = 1; i <= 2 * turns; i++)
        {
            yield return (x1 + (step * (i + 0.5)), y + (i % 2 == 0 ? amplitude : -amplitude));
        }

        yield return (x2, y);
    }

    /// <summary>
    /// Lente com eixo principal, focos F e F', pontos antiprincipais A e A', objeto (seta) e os três raios
    /// notáveis até a imagem, calculada pela equação de Gauss (na divergente, imagem virtual e prolongamentos finos).
    /// </summary>
    private static void Lens(Sketch s, bool converging)
    {
        double axis = 150, lx = 260, f = 80, top = 50, bottom = 250;
        s.Line(0, axis, 520, axis, s.Thin);
        s.Line(lx, top, lx, bottom);
        double tip = converging ? -12 : 12;
        s.Curve([(lx - 10, top - tip), (lx, top), (lx + 10, top - tip)]);
        s.Curve([(lx - 10, bottom + tip), (lx, bottom), (lx + 10, bottom + tip)]);
        foreach ((double x, string name) in new[] { (lx - f, "F"), (lx + f, "F'"), (lx - (2 * f), "A"), (lx + (2 * f), "A'") })
        {
            s.Dot(x, axis, 3, filled: true);
            s.Formula(name, x, axis + 8, LabelAnchor.Below, 13);
        }

        s.Formula("O", lx + 6, axis + 8, LabelAnchor.Below, 13);
        double p = 200, h = 60, ox = lx - p;
        s.Arrow(ox, axis, ox, axis - h);
        double focal = converging ? f : -f;
        double image = 1 / ((1 / focal) - (1 / p));
        double height = -h * image / p, ix = lx + image;
        // Raio paralelo ao eixo, que sai passando pelo foco (ou parece vir dele).
        s.Line(ox, axis - h, lx, axis - h, s.Accent);
        // Raio pelo centro óptico, sem desvio (segue além da lente).
        double slopeCenter = h / p;
        s.Line(ox, axis - h, lx + 180, axis + (slopeCenter * 180), s.Accent);
        if (converging)
        {
            s.Line(lx, axis - h, ix, axis - height, s.Accent);
            s.Line(ox, axis - h, lx, axis - height, s.Accent);
            s.Line(lx, axis - height, ix, axis - height, s.Accent);
        }
        else
        {
            double slope = h / f;
            s.Line(lx, axis - h, lx + 160, axis - h - (slope * 160), s.Accent);
            s.Line(lx, axis - h, ix, axis - height, s.Thin);
        }

        s.Arrow(ix, axis, ix, axis - height, converging ? s.Style : s.Thin);
        s.Formula("o", ox - 8, axis - (h / 2), LabelAnchor.Right, 14);
        s.Formula("i", ix + 8, axis - (height / 2), LabelAnchor.Left, 14);
    }

    /// <summary>Espelho esférico (côncavo ou convexo) com eixo, centro C, foco F, vértice V, objeto e os raios notáveis.</summary>
    private static void SphericalMirror(Sketch s, bool concave)
    {
        double axis = 150, vx = 380, r = 240, f = r / 2;
        double axisEnd = concave ? 470 : vx + r + 30;
        s.Line(0, axis, axisEnd, axis, s.Thin);
        double cx = concave ? vx - r : vx + r;
        s.Curve(concave ? Arc(cx, axis, r, -28, 28) : Arc(cx, axis, r, 152, 208));
        foreach ((double x, string name) in concave
            ? new[] { (vx - r, "C"), (vx - f, "F"), (vx, "V") }
            : new[] { (vx + r, "C"), (vx + f, "F"), (vx, "V") })
        {
            if (x <= axisEnd)
            {
                s.Dot(x, axis, 3, filled: true);
                s.Formula(name, x, axis + 8, LabelAnchor.Below, 13);
            }
        }

        double p = concave ? 300 : 180, h = 50, ox = vx - p;
        s.Arrow(ox, axis, ox, axis - h);
        double focal = concave ? f : -f;
        double image = 1 / ((1 / focal) - (1 / p));
        double height = -h * image / p, ix = vx - image;
        s.Line(ox, axis - h, vx, axis - h, s.Accent);
        if (concave)
        {
            s.Line(vx, axis - h, ix, axis - height, s.Accent);
            s.Line(ox, axis - h, vx, axis - height, s.Accent);
            s.Line(vx, axis - height, ix, axis - height, s.Accent);
            s.Arrow(ix, axis, ix, axis - height);
        }
        else
        {
            double slope = h / f;
            s.Line(vx, axis - h, vx - 120, axis - h - (slope * 120), s.Accent);
            s.Line(vx, axis - h, ix, axis - height, s.Thin);
            s.Arrow(ix, axis, ix, axis - height, s.Thin);
        }
    }

    /// <summary>Reflexão: espelho, normal, raio incidente e refletido com os ângulos i e r iguais.</summary>
    private static void Reflection(Sketch s)
    {
        double x = 200, y = 200;
        s.Line(40, y, 360, y);
        for (double k = 50; k <= 350; k += 20)
        {
            s.Line(k, y, k - 10, y + 10, s.Thin);
        }

        s.Line(x, y, x, 50, s.Thin);
        s.Formula("N", x, 44, LabelAnchor.Above, 13);
        s.Arrow(x - 110, 80, x, y, s.Accent);
        s.Arrow(x, y, x + 110, 80, s.Accent);
        s.Curve(Arc(x, y, 45, 90, 132, 8), s.Thin);
        s.Curve(Arc(x, y, 45, 48, 90, 8), s.Thin);
        s.Formula("i", x - 20, y - 60, LabelAnchor.Center, 14);
        s.Formula("r", x + 20, y - 60, LabelAnchor.Center, 14);
    }

    /// <summary>Refração: dois meios (n₁ e n₂), a normal, o raio que se aproxima da normal no meio mais refringente.</summary>
    private static void Refraction(Sketch s)
    {
        double x = 200, y = 160;
        s.Rectangle(40, y, 360, 300, FillStyle.Light, s.Thin);
        s.Line(x, 30, x, 290, s.Thin);
        s.Arrow(x - 100, 40, x, y, s.Accent);
        s.Arrow(x, y, x + 55, 300, s.Accent);
        s.Curve(Arc(x, y, 50, 90, 140, 8), s.Thin);
        s.Curve(Arc(x, y, 50, 270, 292, 8), s.Thin);
        s.Formula("θ_1", x - 22, y - 66, LabelAnchor.Center, 13);
        s.Formula("θ_2", x + 16, y + 70, LabelAnchor.Center, 13);
        s.Formula("n_1", 50, y - 20, LabelAnchor.Left, 14);
        s.Formula("n_2", 50, y + 24, LabelAnchor.Left, 14);
    }

    /// <summary>Prisma: luz branca entrando e saindo separada nas cores (dispersão).</summary>
    private static void Prism(Sketch s)
    {
        s.Polygon([(180, 30), (90, 220), (270, 220)]);
        s.Line(0, 150, 130, 130);
        s.Word("WhiteLight", 10, 125, LabelAnchor.Above, 12);
        uint[] colors = [0xFFD0312D, 0xFFE8812C, 0xFFE3C21C, 0xFF3BA55C, 0xFF2F6FDE, 0xFF7B3FC9];
        for (int i = 0; i < colors.Length; i++)
        {
            double exitY = 150 + (i * 6);
            s.Line(130, 130, 222, exitY - 10, new StrokeStyle(colors[i], s.Style.Width * 0.8));
            s.Line(222, exitY - 10, 380, exitY + 20 + (i * 14), new StrokeStyle(colors[i], s.Style.Width * 0.8));
        }
    }

    /// <summary>Onda: senoide sobre o eixo, com o comprimento de onda λ entre duas cristas e a amplitude A.</summary>
    private static void Wave(Sketch s)
    {
        double y = 120, amplitude = 60, lambda = 160;
        s.Arrow(0, y, 520, y, s.Thin);
        s.Curve(Enumerable.Range(0, 241).Select(i =>
        {
            double x = 10 + (i * 2.0);
            return (x, y - (amplitude * Math.Sin(2 * Math.PI * (x - 10) / lambda)));
        }), s.Accent);
        double crest1 = 10 + (lambda / 4), crest2 = crest1 + lambda;
        s.Line(crest1, y - amplitude - 18, crest2, y - amplitude - 18, s.Thin);
        s.Line(crest1, y - amplitude - 24, crest1, y - amplitude - 12, s.Thin);
        s.Line(crest2, y - amplitude - 24, crest2, y - amplitude - 12, s.Thin);
        s.Formula("λ", (crest1 + crest2) / 2, y - amplitude - 22, LabelAnchor.Above);
        s.Arrow(crest1, y, crest1, y - amplitude + 4, s.Thin);
        s.Formula("A", crest1 + 6, y - (amplitude / 2), LabelAnchor.Left);
    }

    /// <summary>Pêndulo simples: suporte, fio de comprimento L, massa e o arco do movimento, com o ângulo θ.</summary>
    private static void Pendulum(Sketch s)
    {
        double px = 180, py = 30, length = 200, angle = 25 * Math.PI / 180;
        s.Line(100, py, 260, py);
        for (double k = 105; k <= 255; k += 15)
        {
            s.Line(k, py, k + 10, py - 10, s.Thin);
        }

        s.Line(px, py, px, py + length + 10, s.Thin);
        double bx = px + (length * Math.Sin(angle)), by = py + (length * Math.Cos(angle));
        s.Line(px, py, bx, by);
        s.Dot(bx, by, 14, filled: true);
        s.Curve(Arc(px, py, length, -90 - 25, -90 + 25), s.Thin);
        s.Curve(Arc(px, py, 50, -90, -90 + 25, 8), s.Thin);
        s.Formula("θ", px + 12, py + 62, LabelAnchor.Left, 14);
        s.Formula("L", ((px + bx) / 2) + 8, (py + by) / 2, LabelAnchor.Left, 14);
        s.Formula("m", bx + 18, by, LabelAnchor.Left, 14);
    }

    /// <summary>Sistema massa-mola: parede, mola de constante k, bloco de massa m sobre o chão e o eixo x.</summary>
    private static void MassSpring(Sketch s)
    {
        double floor = 160;
        s.Line(20, 40, 20, floor);
        for (double k = 45; k <= floor; k += 15)
        {
            s.Line(20, k, 10, k - 10, s.Thin);
        }

        s.Line(20, floor, 420, floor);
        s.Curve(Spring(20, 220, floor - 30), s.Accent);
        s.Rectangle(220, floor - 60, 300, floor);
        s.Formula("m", 260, floor - 30, LabelAnchor.Center);
        s.Formula("k", 120, floor - 52, LabelAnchor.Above, 14);
        s.Arrow(260, floor + 30, 360, floor + 30, s.Thin);
        s.Formula("x", 360, floor + 36, LabelAnchor.Below, 14);
    }

    /// <summary>Máquina de Atwood: polia presa ao teto e dois blocos pendurados (m₁ e m₂).</summary>
    private static void AtwoodPulley(Sketch s)
    {
        double cx = 200, cy = 80, r = 40;
        s.Line(120, 10, 280, 10);
        s.Line(cx, 10, cx, cy);
        s.Ellipse(cx, cy, r, r);
        s.Dot(cx, cy, 3, filled: true);
        s.Line(cx - r, cy, cx - r, 230);
        s.Line(cx + r, cy, cx + r, 180);
        s.Rectangle(cx - r - 30, 230, cx - r + 30, 290);
        s.Rectangle(cx + r - 25, 180, cx + r + 25, 230);
        s.Formula("m_1", cx - r, 260, LabelAnchor.Center);
        s.Formula("m_2", cx + r, 205, LabelAnchor.Center);
    }

    /// <summary>Bloco sobre a mesa ligado por um fio, que passa por uma polia na beira, a um bloco pendurado.</summary>
    private static void TablePulley(Sketch s)
    {
        double table = 120, edge = 300;
        s.Line(20, table, edge, table);
        s.Line(edge, table, edge, 300);
        s.Rectangle(80, table - 50, 160, table);
        s.Formula("m_A", 120, table - 25, LabelAnchor.Center);
        s.Ellipse(edge + 18, table - 18, 18, 18);
        s.Line(160, table - 36, edge + 18, table - 36);
        s.Line(edge + 36, table - 18, edge + 36, 210);
        s.Rectangle(edge + 11, 210, edge + 61, 260);
        s.Formula("m_B", edge + 36, 235, LabelAnchor.Center);
    }

    /// <summary>Alavanca: barra apoiada num ponto, com a força potente, a resistente e os braços d₁ e d₂.</summary>
    private static void Lever(Sketch s)
    {
        double y = 120, fulcrum = 260;
        s.Line(40, y, 440, y);
        s.Polygon([(fulcrum, y), (fulcrum - 25, y + 45), (fulcrum + 25, y + 45)], FillStyle.Light);
        s.Arrow(60, y - 90, 60, y, s.Accent);
        s.Arrow(420, y - 60, 420, y, s.Accent);
        s.Formula("F", 60, y - 96, LabelAnchor.Above);
        s.Formula("R", 420, y - 66, LabelAnchor.Above);
        s.Line(60, y + 70, fulcrum, y + 70, s.Thin);
        s.Line(fulcrum, y + 70, 420, y + 70, s.Thin);
        s.Formula("d_1", (60 + fulcrum) / 2, y + 76, LabelAnchor.Below, 14);
        s.Formula("d_2", (fulcrum + 420) / 2, y + 76, LabelAnchor.Below, 14);
    }

    /// <summary>Recipiente com líquido: a superfície, a profundidade h até o ponto P (lei de Stevin).</summary>
    private static void LiquidContainer(Sketch s)
    {
        s.Curve([(40, 20), (40, 260), (300, 260), (300, 20)]);
        s.Polygon([(40, 70), (300, 70), (300, 260), (40, 260)], FillStyle.Light, new StrokeStyle(AccentColor, 1.5));
        s.Formula("p_0", 320, 70, LabelAnchor.Left, 14);
        s.Dot(170, 190, 4, filled: true);
        s.Formula("P", 180, 190, LabelAnchor.Left, 14);
        s.Arrow(140, 70, 140, 190, s.Thin);
        s.Formula("h", 132, 130, LabelAnchor.Right, 14);
        s.Formula("ρ", 270, 230, LabelAnchor.Center, 14);
    }

    /// <summary>Prensa hidráulica: dois êmbolos de áreas diferentes ligados por um líquido (princípio de Pascal).</summary>
    private static void HydraulicPress(Sketch s)
    {
        s.Curve([(40, 60), (40, 240), (440, 240), (440, 60)]);
        s.Curve([(100, 60), (100, 180), (320, 180), (320, 60)]);
        s.Polygon([(40, 110), (100, 110), (100, 180), (320, 180), (320, 90), (440, 90), (440, 240), (40, 240)], FillStyle.Light, new StrokeStyle(AccentColor, 1.5));
        s.Rectangle(40, 98, 100, 110);
        s.Rectangle(320, 78, 440, 90);
        s.Arrow(70, 30, 70, 96, s.Accent);
        s.Arrow(380, 76, 380, 20, s.Accent);
        s.Formula("F_1", 80, 30, LabelAnchor.Left);
        s.Formula("F_2", 390, 24, LabelAnchor.Left);
        s.Formula("A_1", 70, 250, LabelAnchor.Below, 14);
        s.Formula("A_2", 380, 250, LabelAnchor.Below, 14);
    }

    /// <summary>Carga puntiforme com as linhas de campo: saindo da positiva, entrando na negativa.</summary>
    private static void PointCharge(Sketch s, bool positive)
    {
        double c = 150, r = 22;
        s.Ellipse(c, c, r, r, FillStyle.Light, s.Accent);
        s.Formula(positive ? "+" : "−", c, c, LabelAnchor.Center, 20);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4, near = r + 8, far = r + 110;
            (double X, double Y) inner = (c + (near * Math.Cos(a)), c - (near * Math.Sin(a)));
            (double X, double Y) outer = (c + (far * Math.Cos(a)), c - (far * Math.Sin(a)));
            if (positive)
            {
                s.Arrow(inner.X, inner.Y, outer.X, outer.Y);
            }
            else
            {
                s.Arrow(outer.X, outer.Y, inner.X, inner.Y);
            }
        }
    }

    /// <summary>Dipolo: carga positiva e negativa com as linhas de campo indo de uma à outra.</summary>
    private static void Dipole(Sketch s)
    {
        double y = 150, left = 110, right = 330, r = 20;
        s.Ellipse(left, y, r, r, FillStyle.Light, s.Accent);
        s.Ellipse(right, y, r, r, FillStyle.Light, s.Accent);
        s.Formula("+", left, y, LabelAnchor.Center, 20);
        s.Formula("−", right, y, LabelAnchor.Center, 20);
        s.Arrow(left + r + 4, y, right - r - 4, y);
        foreach (double bulge in new[] { 45.0, 90, 140 })
        {
            foreach (int side in new[] { -1, 1 })
            {
                s.Curve(Enumerable.Range(0, 25).Select(i =>
                {
                    double t = i / 24.0;
                    return (left + r + ((right - left - (2 * r)) * t), y + (side * bulge * Math.Sin(Math.PI * t)));
                }));
            }
        }
    }

    /// <summary>Ímã em barra (N e S) com as linhas de campo saindo do norte e chegando ao sul.</summary>
    private static void BarMagnet(Sketch s)
    {
        double y = 160, left = 140, right = 300;
        s.Rectangle(left, y - 25, (left + right) / 2, y + 25, FillStyle.Light, new StrokeStyle(0xFFC8324B, s.Style.Width));
        s.Rectangle((left + right) / 2, y - 25, right, y + 25, FillStyle.Light, s.Accent);
        s.Formula("N", (left * 0.75) + (right * 0.25), y, LabelAnchor.Center, 20);
        s.Formula("S", (left * 0.25) + (right * 0.75), y, LabelAnchor.Center, 20);
        foreach (double bulge in new[] { 60.0, 105, 150 })
        {
            foreach (int side in new[] { -1, 1 })
            {
                s.Curve(Enumerable.Range(0, 31).Select(i =>
                {
                    double t = i / 30.0, angle = Math.PI * t;
                    double half = ((right - left) / 2) + 10;
                    return (((left + right) / 2) - (half * Math.Cos(angle)), y + (side * bulge * Math.Sin(angle)));
                }));
            }
        }
    }

    /// <summary>Fio reto com corrente saindo do papel (⊙) e as linhas de campo em circunferências em volta.</summary>
    private static void WireField(Sketch s)
    {
        double c = 150;
        s.Ellipse(c, c, 12, 12);
        s.Dot(c, c, 3, filled: true);
        foreach (double r in new[] { 40.0, 75, 110 })
        {
            s.Ellipse(c, c, r, r, FillStyle.None, s.Accent);
            s.Arrow(c - 4, c - r, c - 12, c - r + 1, s.Accent);
        }

        s.Formula("i", c + 18, c + 18, LabelAnchor.Left, 14);
        s.Formula(@"\vec{B}", c + 118, c - 30, LabelAnchor.Left, 14);
    }

    /// <summary>Solenoide: espiras em volta de um eixo, a corrente i e o campo B uniforme por dentro.</summary>
    private static void Solenoid(Sketch s)
    {
        double y = 140, left = 80, right = 380, r = 50;
        for (double x = left; x <= right; x += 30)
        {
            s.Ellipse(x, y, 12, r, FillStyle.None);
        }

        s.Line(left - 60, y + r, left, y + r);
        s.Line(right, y + r, right + 60, y + r);
        s.Formula("i", left - 60, y + r + 6, LabelAnchor.Below, 14);
        for (int k = -1; k <= 1; k++)
        {
            s.Arrow(left - 30, y + (k * 22), right + 40, y + (k * 22), s.Accent);
        }

        s.Formula(@"\vec{B}", right + 44, y, LabelAnchor.Left, 14);
    }

    /// <summary>Diagrama p×V: eixos, uma isoterma (pV constante) e um ciclo ABCD.</summary>
    private static void PressureVolume(Sketch s)
    {
        double ox = 50, oy = 270;
        s.Arrow(ox, oy, ox + 380, oy);
        s.Arrow(ox, oy, ox, 20);
        s.Formula("V", ox + 380, oy + 6, LabelAnchor.Below);
        s.Formula("p", ox - 8, 20, LabelAnchor.Right);
        s.Curve(Enumerable.Range(0, 41).Select(i =>
        {
            double v = 40 + (i * 7.5);
            return (ox + v, oy - (9000 / v));
        }), s.Thin);
        s.Formula("T", ox + 345, oy - 30, LabelAnchor.Left, 13);
        (double X, double Y)[] cycle = [(ox + 80, oy - 180), (ox + 250, oy - 180), (ox + 250, oy - 70), (ox + 80, oy - 70)];
        s.Polygon(cycle, FillStyle.Light, s.Accent);
        string[] names = ["A", "B", "C", "D"];
        for (int i = 0; i < 4; i++)
        {
            s.Dot(cycle[i].X, cycle[i].Y, 3, filled: true);
            s.Formula(names[i], cycle[i].X + (i is 1 or 2 ? 8 : -8), cycle[i].Y + (i < 2 ? -8 : 8), i is 1 or 2 ? LabelAnchor.Left : LabelAnchor.Right, 13);
        }

        s.Arrow(ox + 150, oy - 180, ox + 175, oy - 180, s.Accent);
        s.Arrow(ox + 175, oy - 70, ox + 150, oy - 70, s.Accent);
    }

    /// <summary>Curva de aquecimento: temperatura × calor, com os patamares de fusão e de ebulição.</summary>
    private static void HeatingCurve(Sketch s)
    {
        double ox = 50, oy = 270;
        s.Arrow(ox, oy, ox + 420, oy);
        s.Arrow(ox, oy, ox, 20);
        s.Formula("Q", ox + 420, oy + 6, LabelAnchor.Below);
        s.Formula("T", ox - 8, 20, LabelAnchor.Right);
        (double X, double Y)[] curve = [(ox, oy - 20), (ox + 60, oy - 90), (ox + 150, oy - 90), (ox + 230, oy - 180), (ox + 340, oy - 180), (ox + 400, oy - 240)];
        s.Curve(curve, s.Accent);
        s.Line(ox - 4, oy - 90, ox + 60, oy - 90, s.Thin);
        s.Line(ox - 4, oy - 180, ox + 230, oy - 180, s.Thin);
        s.Formula("T_F", ox - 8, oy - 90, LabelAnchor.Right, 13);
        s.Formula("T_E", ox - 8, oy - 180, LabelAnchor.Right, 13);
        s.Word("Melting", ox + 105, oy - 96, LabelAnchor.Above, 12);
        s.Word("Boiling", ox + 285, oy - 186, LabelAnchor.Above, 12);
        s.Word("Solid", ox + 26, oy - 40, LabelAnchor.Left, 11);
        s.Word("Liquid", ox + 195, oy - 120, LabelAnchor.Left, 11);
        s.Word("Gas", ox + 372, oy - 200, LabelAnchor.Left, 11);
    }

    /// <summary>Os três gráficos do movimento uniformemente variado: s×t (parábola), v×t (reta, com a área = Δs) e a×t (constante).</summary>
    private static void KinematicsGraphs(Sketch s)
    {
        string[] names = ["s", "v", "a"];
        for (int g = 0; g < 3; g++)
        {
            double ox = 40 + (g * 200), oy = 180, w = 150, h = 140;
            s.Arrow(ox, oy, ox + w + 10, oy);
            s.Arrow(ox, oy, ox, oy - h - 10);
            s.Formula("t", ox + w + 10, oy + 6, LabelAnchor.Below, 14);
            s.Formula(names[g], ox - 8, oy - h - 10, LabelAnchor.Right, 14);
            switch (g)
            {
                case 0:
                    s.Curve(Enumerable.Range(0, 21).Select(i => (ox + (i * 7.0), oy - 15 - (125 * Math.Pow(i / 20.0, 2)))), s.Accent);
                    break;
                case 1:
                    s.Polygon([(ox, oy), (ox, oy - 30), (ox + 140, oy - 130), (ox + 140, oy)], FillStyle.Light, s.Accent);
                    s.Formula("Δs", ox + 80, oy - 35, LabelAnchor.Center, 14);
                    break;
                default:
                    s.Line(ox, oy - 70, ox + 140, oy - 70, s.Accent);
                    break;
            }
        }
    }
}
