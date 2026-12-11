using MGR.Core.Ink;

namespace MGR.Core.Items;

/// <summary>Desenhos prontos de química: estruturas, geometria molecular, energia, vidraria, pilhas, isomeria e átomo.</summary>
public static partial class Diagrams
{
    private static bool BuildChemistry(Diagram diagram, Sketch s)
    {
        switch (diagram)
        {
            case Diagram.LewisWater:
                LewisWater(s);
                break;
            case Diagram.MolecularGeometries:
                MolecularGeometries(s);
                break;
            case Diagram.Exothermic:
                Enthalpy(s, exothermic: true);
                break;
            case Diagram.Endothermic:
                Enthalpy(s, exothermic: false);
                break;
            case Diagram.ActivationEnergy:
                ActivationEnergy(s);
                break;
            case Diagram.Glassware:
                Glassware(s);
                break;
            case Diagram.Titration:
                Titration(s);
                break;
            case Diagram.DaniellCell:
                DaniellCell(s);
                break;
            case Diagram.Electrolysis:
                Electrolysis(s);
                break;
            case Diagram.ChiralCarbon:
                ChiralCarbon(s);
                break;
            case Diagram.CisTrans:
                CisTrans(s);
                break;
            case Diagram.BohrAtom:
                BohrAtom(s);
                break;
            case Diagram.PaulingDiagram:
                PaulingDiagram(s);
                break;
            default:
                return false;
        }

        return true;
    }

    /// <summary>Ligação em cunha cheia (vem para a frente do papel), de (x1, y1) a (x2, y2).</summary>
    private static void Wedge(Sketch s, double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1, dy = y2 - y1, length = Math.Sqrt((dx * dx) + (dy * dy)), half = 6;
        double nx = -dy / length * half, ny = dx / length * half;
        s.Polygon([(x1, y1), (x2 + nx, y2 + ny), (x2 - nx, y2 - ny)], FillStyle.Solid);
    }

    /// <summary>Ligação tracejada (vai para trás do papel): traços cada vez mais largos.</summary>
    private static void Hashed(Sketch s, double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1, dy = y2 - y1, length = Math.Sqrt((dx * dx) + (dy * dy));
        double nx = -dy / length, ny = dx / length;
        for (int k = 1; k <= 6; k++)
        {
            double t = k / 6.0, half = 6 * t;
            double px = x1 + (dx * t), py = y1 + (dy * t);
            s.Line(px - (nx * half), py - (ny * half), px + (nx * half), py + (ny * half), s.Thin);
        }
    }

    /// <summary>Par de elétrons livres: dois pontos lado a lado, perpendiculares à direção dada.</summary>
    private static void LonePair(Sketch s, double cx, double cy, double angle)
    {
        double a = angle * Math.PI / 180, x = cx + (22 * Math.Cos(a)), y = cy - (22 * Math.Sin(a));
        double nx = -Math.Sin(a) * 5, ny = -Math.Cos(a) * 5;
        s.Dot(x + nx, y + ny, 2.5, filled: true);
        s.Dot(x - nx, y - ny, 2.5, filled: true);
    }

    /// <summary>Água pela estrutura de Lewis: H–O–H angular, com os dois pares livres do oxigênio.</summary>
    private static void LewisWater(Sketch s)
    {
        double ox = 160, oy = 90;
        s.Formula("O", ox, oy, LabelAnchor.Center, 22);
        s.Formula("H", ox - 80, oy + 60, LabelAnchor.Center, 22);
        s.Formula("H", ox + 80, oy + 60, LabelAnchor.Center, 22);
        s.Line(ox - 14, oy + 10, ox - 66, oy + 50);
        s.Line(ox + 14, oy + 10, ox + 66, oy + 50);
        LonePair(s, ox, oy, 125);
        LonePair(s, ox, oy, 55);
    }

    /// <summary>As cinco geometrias do ensino médio, lado a lado, cada uma com o nome: linear, angular, trigonal plana, piramidal e tetraédrica.</summary>
    private static void MolecularGeometries(Sketch s)
    {
        // Linear: O=C=O.
        double y = 90;
        s.Formula("O", 20, y, LabelAnchor.Center, 18);
        s.Formula("C", 80, y, LabelAnchor.Center, 18);
        s.Formula("O", 140, y, LabelAnchor.Center, 18);
        foreach (double x in new[] { 30.0, 90 })
        {
            s.Line(x, y - 4, x + 40, y - 4);
            s.Line(x, y + 4, x + 40, y + 4);
        }

        s.Word("Linear", 80, y + 60, LabelAnchor.Below, 13);

        // Angular: H₂O.
        double ax = 250;
        s.Formula("O", ax, y - 20, LabelAnchor.Center, 18);
        s.Formula("H", ax - 45, y + 30, LabelAnchor.Center, 18);
        s.Formula("H", ax + 45, y + 30, LabelAnchor.Center, 18);
        s.Line(ax - 10, y - 10, ax - 38, y + 20);
        s.Line(ax + 10, y - 10, ax + 38, y + 20);
        s.Word("Bent", ax, y + 60, LabelAnchor.Below, 13);

        // Trigonal plana: BF₃.
        double tx = 400;
        s.Formula("B", tx, y, LabelAnchor.Center, 18);
        foreach (double angle in new[] { 90.0, 210, 330 })
        {
            double a = angle * Math.PI / 180;
            s.Line(tx + (12 * Math.Cos(a)), y - (12 * Math.Sin(a)), tx + (40 * Math.Cos(a)), y - (40 * Math.Sin(a)));
            s.Formula("F", tx + (52 * Math.Cos(a)), y - (52 * Math.Sin(a)), LabelAnchor.Center, 16);
        }

        s.Word("TrigonalPlanar", tx, y + 60, LabelAnchor.Below, 13);

        // Piramidal: NH₃, com o par livre em cima.
        double px = 550;
        s.Formula("N", px, y - 10, LabelAnchor.Center, 18);
        LonePair(s, px, y - 10, 90);
        s.Line(px - 8, y, px - 40, y + 30);
        Wedge(s, px + 6, y + 2, px + 38, y + 32);
        Hashed(s, px, y + 4, px, y + 40);
        s.Formula("H", px - 50, y + 38, LabelAnchor.Center, 16);
        s.Formula("H", px + 48, y + 40, LabelAnchor.Center, 16);
        s.Formula("H", px, y + 52, LabelAnchor.Center, 16);
        s.Word("Pyramidal", px, y + 60, LabelAnchor.Below, 13);

        // Tetraédrica: CH₄, duas ligações no plano, uma para a frente e outra para trás.
        double cx = 700;
        s.Formula("C", cx, y, LabelAnchor.Center, 18);
        s.Line(cx, y - 12, cx, y - 45);
        s.Line(cx - 10, y + 6, cx - 42, y + 26);
        Wedge(s, cx + 10, y + 6, cx + 42, y + 26);
        Hashed(s, cx + 8, y - 6, cx + 40, y - 26);
        s.Formula("H", cx, y - 56, LabelAnchor.Center, 16);
        s.Formula("H", cx - 52, y + 32, LabelAnchor.Center, 16);
        s.Formula("H", cx + 52, y + 34, LabelAnchor.Center, 16);
        s.Formula("H", cx + 50, y - 32, LabelAnchor.Center, 16);
        s.Word("Tetrahedral", cx, y + 60, LabelAnchor.Below, 13);
    }

    /// <summary>Eixos de energia × caminho da reação, com os nomes.</summary>
    private static void EnergyAxes(Sketch s, double ox, double oy, double width, double height)
    {
        s.Arrow(ox, oy, ox + width, oy);
        s.Arrow(ox, oy, ox, oy - height);
        s.Word("Energy", ox - 8, oy - height, LabelAnchor.Right, 12);
        s.Word("ReactionPath", ox + width, oy + 8, LabelAnchor.Below, 12);
    }

    /// <summary>Diagrama de entalpia: nível dos reagentes e dos produtos e a seta do ΔH (negativo na exotérmica).</summary>
    private static void Enthalpy(Sketch s, bool exothermic)
    {
        double ox = 70, oy = 260;
        EnergyAxes(s, ox, oy, 360, 230);
        double high = oy - 180, low = oy - 70;
        double reactants = exothermic ? high : low, products = exothermic ? low : high;
        s.Line(ox + 30, reactants, ox + 140, reactants, s.Accent);
        s.Line(ox + 210, products, ox + 320, products, s.Accent);
        s.Word("Reactants", ox + 85, reactants - 6, LabelAnchor.Above, 12);
        s.Word("Products", ox + 265, products - 6, LabelAnchor.Above, 12);
        s.Line(ox + 140, reactants, ox + 175, reactants, s.Thin);
        s.Arrow(ox + 175, reactants, ox + 175, products);
        s.Formula(exothermic ? "ΔH<0" : "ΔH>0", ox + 183, (reactants + products) / 2, LabelAnchor.Left, 14);
    }

    /// <summary>Caminho da reação: a "montanha" com a energia de ativação Eₐ, e a montanha mais baixa com catalisador.</summary>
    private static void ActivationEnergy(Sketch s)
    {
        double ox = 70, oy = 270;
        EnergyAxes(s, ox, oy, 380, 240);
        double reactants = oy - 110, products = oy - 50;
        // Do nível dos reagentes ao dos produtos (degrau suave), com a montanha no meio até o pico.
        IEnumerable<(double X, double Y)> Hill(double peak) => Enumerable.Range(0, 61).Select(i =>
        {
            double t = i / 60.0, x = ox + 30 + (t * 320);
            double bump = Math.Exp(-Math.Pow((t - 0.5) / 0.14, 2));
            double baseline = reactants + ((products - reactants) / (1 + Math.Exp(-(t - 0.5) * 20)));
            return (x, baseline - ((baseline - peak) * bump));
        });
        s.Curve(Hill(oy - 230), s.Style);
        s.Curve(Hill(oy - 170), s.Accent);
        s.Line(ox + 30, reactants, ox + 160, reactants, s.Thin);
        s.Arrow(ox + 150, reactants, ox + 150, oy - 228, s.Thin);
        s.Formula("E_a", ox + 142, (reactants + oy - 228) / 2, LabelAnchor.Right, 14);
        s.Word("WithCatalyst", ox + 200, oy - 172, LabelAnchor.Left, 12);
        s.Word("Reactants", ox + 40, reactants + 6, LabelAnchor.Below, 11);
        s.Word("Products", ox + 320, products + 6, LabelAnchor.Below, 11);
    }

    /// <summary>Vidraria: béquer, erlenmeyer, proveta, balão volumétrico, funil e bureta, cada um com o nome.</summary>
    private static void Glassware(Sketch s)
    {
        double floor = 200;

        // Béquer: paredes retas com bico.
        s.Curve([(20, 80), (30, 90), (30, floor), (110, floor), (110, 80)]);
        s.Line(40, 120, 52, 120, s.Thin);
        s.Line(40, 150, 52, 150, s.Thin);
        s.Word("Beaker", 70, floor + 10, LabelAnchor.Below, 12);

        // Erlenmeyer: gargalo e base larga.
        s.Curve([(170, 60), (170, 110), (140, floor), (240, floor), (210, 110), (210, 60)]);
        s.Word("Erlenmeyer", 190, floor + 10, LabelAnchor.Below, 12);

        // Proveta: tubo alto com base.
        s.Curve([(290, 30), (290, floor - 10), (320, floor - 10), (320, 30)]);
        s.Line(270, floor - 10, 340, floor - 10);
        s.Line(270, floor, 340, floor);
        for (double y = 50; y < floor - 20; y += 20)
        {
            s.Line(290, y, 300, y, s.Thin);
        }

        s.Word("Cylinder", 305, floor + 10, LabelAnchor.Below, 12);

        // Balão volumétrico: gargalo longo com marca e bulbo.
        s.Curve([(405, 30), (405, 120), .. Arc(415, 160, 42, 104, 436, 30), (425, 120), (425, 30)]);
        s.Line(400, 70, 430, 70, s.Thin);
        s.Word("VolumetricFlask", 415, floor + 10, LabelAnchor.Below, 12);

        // Funil.
        s.Curve([(490, 80), (530, 140), (530, floor - 10)]);
        s.Curve([(590, 80), (550, 140), (550, floor - 10)]);
        s.Line(490, 80, 590, 80);
        s.Word("Funnel", 540, floor + 10, LabelAnchor.Below, 12);

        // Bureta: tubo graduado com torneira.
        s.Curve([(640, 20), (640, 160), (645, 170), (645, floor - 5)]);
        s.Curve([(660, 20), (660, 160), (655, 170), (655, floor - 5)]);
        s.Line(632, 160, 668, 160);
        for (double y = 40; y < 150; y += 20)
        {
            s.Line(640, y, 648, y, s.Thin);
        }

        s.Word("Burette", 650, floor + 10, LabelAnchor.Below, 12);
    }

    /// <summary>Titulação: bureta presa ao suporte, gotejando sobre um erlenmeyer com a solução.</summary>
    private static void Titration(Sketch s)
    {
        s.Line(40, 330, 220, 330);
        s.Line(60, 330, 60, 20);
        s.Line(60, 60, 140, 60);
        s.Curve([(140, 20), (140, 200), (145, 210), (145, 230)]);
        s.Curve([(160, 20), (160, 200), (155, 210), (155, 230)]);
        s.Polygon([(140, 70), (160, 70), (160, 200), (140, 200)], FillStyle.Light, new StrokeStyle(AccentColor, 1));
        s.Line(132, 200, 168, 200);
        s.Dot(150, 245, 3, filled: true, s.Accent);
        s.Curve([(135, 250), (135, 280), (105, 330), (195, 330), (165, 280), (165, 250)]);
        s.Polygon([(120, 305), (180, 305), (195, 330), (105, 330)], FillStyle.Light, new StrokeStyle(0xFFC8324B, 1));
        s.Word("Burette", 170, 120, LabelAnchor.Left, 12);
        s.Word("Erlenmeyer", 205, 300, LabelAnchor.Left, 12);
    }

    /// <summary>
    /// Pilha de Daniell: zinco em sulfato de zinco (ânodo, −) e cobre em sulfato de cobre (cátodo, +), a ponte
    /// salina, o fio com o voltímetro e o sentido dos elétrons.
    /// </summary>
    private static void DaniellCell(Sketch s)
    {
        double floor = 300;
        foreach (double left in new[] { 40.0, 300 })
        {
            s.Curve([(left, 160), (left, floor), (left + 160, floor), (left + 160, 160)]);
            s.Polygon([(left, 190), (left + 160, 190), (left + 160, floor), (left, floor)], FillStyle.Light, new StrokeStyle(left < 100 ? 0xFF8A9AAE : AccentColor, 1));
        }

        s.Rectangle(100, 100, 120, 270, FillStyle.Light);
        s.Rectangle(360, 100, 380, 270, FillStyle.Light, new StrokeStyle(0xFFB5651D, s.Style.Width));
        s.Formula("Zn", 110, 280, LabelAnchor.Below, 14);
        s.Formula("Cu", 370, 280, LabelAnchor.Below, 14);
        s.Formula("ZnSO_4", 70, floor - 18, LabelAnchor.Center, 12);
        s.Formula("CuSO_4", 430, floor - 18, LabelAnchor.Center, 12);
        s.Curve([(170, 230), (170, 140), (330, 140), (330, 230)], new StrokeStyle(s.Style.ColorArgb, s.Style.Width * 4));
        s.Word("SaltBridge", 250, 134, LabelAnchor.Above, 12);
        s.Line(110, 100, 110, 40);
        s.Line(110, 40, 225, 40);
        s.Line(275, 40, 370, 40);
        s.Line(370, 40, 370, 100);
        s.Ellipse(250, 40, 25, 25);
        s.Formula("V", 250, 40, LabelAnchor.Center, 16);
        s.Arrow(140, 25, 200, 25, s.Accent);
        s.Formula("e^{−}", 170, 20, LabelAnchor.Above, 13);
        s.Word("Anode", 110, floor + 30, LabelAnchor.Below, 12);
        s.Word("Cathode", 370, floor + 30, LabelAnchor.Below, 12);
    }

    /// <summary>Eletrólise: cuba com dois eletrodos ligados a um gerador (o traço maior é o polo positivo).</summary>
    private static void Electrolysis(Sketch s)
    {
        double floor = 300;
        s.Curve([(60, 140), (60, floor), (340, floor), (340, 140)]);
        s.Polygon([(60, 170), (340, 170), (340, floor), (60, floor)], FillStyle.Light, new StrokeStyle(AccentColor, 1));
        s.Rectangle(120, 100, 140, 270, FillStyle.Light);
        s.Rectangle(260, 100, 280, 270, FillStyle.Light);
        s.Line(130, 100, 130, 40);
        s.Line(270, 100, 270, 40);
        s.Line(130, 40, 190, 40);
        s.Line(210, 40, 270, 40);
        // Polo negativo (traço curto) ligado ao cátodo, à esquerda; positivo (traço longo) ao ânodo.
        s.Line(190, 30, 190, 50);
        s.Line(210, 22, 210, 58);
        s.Formula("−", 130, 280, LabelAnchor.Below, 18);
        s.Formula("+", 270, 280, LabelAnchor.Below, 18);
        s.Word("Cathode", 130, floor + 26, LabelAnchor.Below, 12);
        s.Word("Anode", 270, floor + 26, LabelAnchor.Below, 12);
    }

    /// <summary>Carbono quiral (C*): quatro grupos diferentes, um em cunha (frente) e um tracejado (trás).</summary>
    private static void ChiralCarbon(Sketch s)
    {
        double cx = 170, cy = 130;
        s.Text("C*", cx, cy, LabelAnchor.Center, 22);
        s.Line(cx, cy - 16, cx, cy - 70);
        s.Formula("OH", cx, cy - 82, LabelAnchor.Center, 18);
        s.Line(cx - 14, cy + 8, cx - 70, cy + 45);
        s.Formula("CH_3", cx - 92, cy + 56, LabelAnchor.Center, 18);
        Wedge(s, cx + 14, cy + 8, cx + 70, cy + 45);
        s.Formula("C_2H_5", cx + 96, cy + 56, LabelAnchor.Center, 18);
        Hashed(s, cx + 12, cy - 8, cx + 66, cy - 40);
        s.Formula("H", cx + 80, cy - 48, LabelAnchor.Center, 18);
    }

    /// <summary>Isomeria cis-trans no but-2-eno: os dois CH₃ do mesmo lado da dupla (cis) ou em lados opostos (trans).</summary>
    private static void CisTrans(Sketch s)
    {
        for (int k = 0; k < 2; k++)
        {
            double ox = 30 + (k * 300), y = 110;
            double c1 = ox + 90, c2 = ox + 170;
            s.Formula("C", c1, y, LabelAnchor.Center, 18);
            s.Formula("C", c2, y, LabelAnchor.Center, 18);
            s.Line(c1 + 12, y - 4, c2 - 12, y - 4);
            s.Line(c1 + 12, y + 4, c2 - 12, y + 4);
            s.Line(c1 - 8, y - 12, c1 - 40, y - 50);
            s.Line(c1 - 8, y + 12, c1 - 40, y + 50);
            s.Line(c2 + 8, y - 12, c2 + 40, y - 50);
            s.Line(c2 + 8, y + 12, c2 + 40, y + 50);
            bool cis = k == 0;
            s.Formula("CH_3", c1 - 56, y - 62, LabelAnchor.Center, 16);
            s.Formula("H", c1 - 50, y + 62, LabelAnchor.Center, 16);
            s.Formula(cis ? "CH_3" : "H", c2 + 56, y - 62, LabelAnchor.Center, 16);
            s.Formula(cis ? "H" : "CH_3", c2 + 56, y + 62, LabelAnchor.Center, 16);
            s.Word(cis ? "Cis" : "Trans", (c1 + c2) / 2, y + 95, LabelAnchor.Below, 14);
        }
    }

    /// <summary>Átomo de Bohr: núcleo e as camadas K, L e M com os elétrons (2, 8 e 1, como o sódio).</summary>
    private static void BohrAtom(Sketch s)
    {
        double c = 160;
        s.Dot(c, c, 16, filled: true, s.Accent);
        s.Formula("+", c, c, LabelAnchor.Center, 16);
        (double Radius, int Electrons, string Name)[] shells = [(45, 2, "K"), (90, 8, "L"), (135, 1, "M")];
        foreach ((double r, int electrons, string name) in shells)
        {
            s.Ellipse(c, c, r, r, FillStyle.None, s.Thin);
            for (int e = 0; e < electrons; e++)
            {
                double a = (2 * Math.PI * e / electrons) + 0.3;
                s.Dot(c + (r * Math.Cos(a)), c - (r * Math.Sin(a)), 4, filled: true);
            }

            s.Formula(name, c + (r * Math.Cos(-0.6)) + 8, c - (r * Math.Sin(-0.6)), LabelAnchor.Left, 13);
        }
    }

    /// <summary>Diagrama de Linus Pauling: os subníveis por camada e as diagonais na ordem de energia.</summary>
    private static void PaulingDiagram(Sketch s)
    {
        string[] letters = ["s", "p", "d", "f"];
        int[] count = [1, 2, 3, 4, 4, 3, 2];
        double dx = 60, dy = 42;
        for (int n = 1; n <= 7; n++)
        {
            for (int l = 0; l < count[n - 1]; l++)
            {
                s.Formula($"{n}{letters[l]}", 30 + (l * dx), 20 + ((n - 1) * dy), LabelAnchor.Center, 16);
            }
        }

        // Diagonais: cada seta passa pelos subníveis com o mesmo n + l, de cima à direita para baixo à esquerda.
        for (int sum = 1; sum <= 8; sum++)
        {
            List<(double X, double Y)> cells = [];
            for (int l = 3; l >= 0; l--)
            {
                int n = sum - l;
                if (n >= 1 && n <= 7 && l < count[n - 1])
                {
                    cells.Add((30 + (l * dx), 20 + ((n - 1) * dy)));
                }
            }

            if (cells.Count == 0)
            {
                continue;
            }

            (double X, double Y) first = cells[0], last = cells[^1];
            s.Arrow(first.X + 22, first.Y - 16, last.X - 20, last.Y + 16, s.Accent);
        }
    }
}
