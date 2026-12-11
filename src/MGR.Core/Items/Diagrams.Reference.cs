using MGR.Core.Geometry;

namespace MGR.Core.Items;

/// <summary>Fichas de consulta: tabelas prontas com fórmulas, constantes, valores notáveis e potenciais de redução.</summary>
public static partial class Diagrams
{
    private static bool BuildReference(Diagram diagram, Sketch s)
    {
        switch (diagram)
        {
            case Diagram.TrigValues:
                Card(s, "TrigValues", 90,
                [
                    [T(""), T("30°"), T("45°"), T("60°")],
                    [F(@"\sin"), F(@"\frac{1}{2}"), F(@"\frac{\sqrt{2}}{2}"), F(@"\frac{\sqrt{3}}{2}")],
                    [F(@"\cos"), F(@"\frac{\sqrt{3}}{2}"), F(@"\frac{\sqrt{2}}{2}"), F(@"\frac{1}{2}")],
                    [F(@"\tan"), F(@"\frac{\sqrt{3}}{3}"), F("1"), F(@"\sqrt{3}")],
                ], 50);
                break;
            case Diagram.Constants:
                Card(s, "Constants", 190,
                [
                    [F("g"), T("9,8 m/s²"), K("Gravity")],
                    [F("c"), T("3,0·10⁸ m/s"), K("LightSpeed")],
                    [F("G"), T("6,67·10⁻¹¹ N·m²/kg²"), K("GravitationalConstant")],
                    [F("k"), T("9,0·10⁹ N·m²/C²"), K("CoulombConstant")],
                    [F("h"), T("6,63·10⁻³⁴ J·s"), K("Planck")],
                    [F("R"), T("0,082 atm·L/(mol·K)"), K("GasConstant")],
                    [F("N_A"), T("6,02·10²³ mol⁻¹"), K("Avogadro")],
                    [F("e"), T("1,6·10⁻¹⁹ C"), K("ElementaryCharge")],
                ], 34);
                break;
            case Diagram.SiPrefixes:
                Card(s, "SiPrefixes", 110,
                [
                    [F("G"), F("10^{9}"), K("Giga")],
                    [F("M"), F("10^{6}"), K("Mega")],
                    [F("k"), F("10^{3}"), K("Kilo")],
                    [F("c"), F("10^{−2}"), K("Centi")],
                    [F("m"), F("10^{−3}"), K("Milli")],
                    [F("μ"), F("10^{−6}"), K("Micro")],
                    [F("n"), F("10^{−9}"), K("Nano")],
                    [F("p"), F("10^{−12}"), K("Pico")],
                ], 34);
                break;
            case Diagram.KinematicsFormulas:
                Formulas(s, "KinematicsFormulas",
                    [@"v=\frac{Δs}{Δt}", "s=s_{0}+vt", "v=v_{0}+at", @"s=s_{0}+v_{0}t+\frac{at^{2}}{2}", "v^{2}=v_{0}^{2}+2aΔs", @"a_{c}=\frac{v^{2}}{R}"]);
                break;
            case Diagram.DynamicsFormulas:
                Formulas(s, "DynamicsFormulas",
                    ["F_{R}=ma", "P=mg", "F_{at}=μN", "F_{el}=kx", @"τ=Fd\cos θ", @"E_{c}=\frac{mv^{2}}{2}", "E_{p}=mgh", @"P=\frac{τ}{Δt}", "Q=mv", "I=FΔt"]);
                break;
            case Diagram.ElectricityFormulas:
                Formulas(s, "ElectricityFormulas",
                    [@"i=\frac{ΔQ}{Δt}", "U=Ri", "P=Ui", "R_{eq}=R_{1}+R_{2}", @"\frac{1}{R_{eq}}=\frac{1}{R_{1}}+\frac{1}{R_{2}}", @"F=\frac{k|q_{1}q_{2}|}{d^{2}}", @"E=\frac{F}{q}"]);
                break;
            case Diagram.AreaFormulas:
                Formulas(s, "AreaFormulas",
                    ["A=bh", @"A=\frac{bh}{2}", @"A=\frac{(B+b)h}{2}", "A=πr^{2}", "C=2πr", "V=A_{b}h", @"V=\frac{A_{b}h}{3}", @"V=\frac{4}{3}πr^{3}"]);
                break;
            case Diagram.ChemistryFormulas:
                Formulas(s, "ChemistryFormulas",
                    [@"n=\frac{m}{M}", @"C=\frac{m}{V}", @"M=\frac{n}{V}", "C_{1}V_{1}=C_{2}V_{2}", "pV=nRT", @"\frac{p_{1}V_{1}}{T_{1}}=\frac{p_{2}V_{2}}{T_{2}}", @"pH=−\log[H^{+}]", "pH+pOH=14"]);
                break;
            case Diagram.ReductionPotentials:
                Card(s, "ReductionPotentials", 230,
                [
                    [K("HalfReaction"), T("E° (V)")],
                    [F("Li^{+}+e^{−}⇌Li"), F("−3,04")],
                    [F("K^{+}+e^{−}⇌K"), F("−2,93")],
                    [F("Na^{+}+e^{−}⇌Na"), F("−2,71")],
                    [F("Mg^{2+}+2e^{−}⇌Mg"), F("−2,37")],
                    [F("Al^{3+}+3e^{−}⇌Al"), F("−1,66")],
                    [F("Zn^{2+}+2e^{−}⇌Zn"), F("−0,76")],
                    [F("Fe^{2+}+2e^{−}⇌Fe"), F("−0,44")],
                    [F("2H^{+}+2e^{−}⇌H_{2}"), F("0,00")],
                    [F("Cu^{2+}+2e^{−}⇌Cu"), F("+0,34")],
                    [F("Ag^{+}+e^{−}⇌Ag"), F("+0,80")],
                    [F("Au^{3+}+3e^{−}⇌Au"), F("+1,50")],
                ], 34);
                break;
            default:
                return false;
        }

        return true;
    }

    private static (string Text, LabelKind Kind) F(string formula) => (formula, LabelKind.Formula);

    private static (string Text, LabelKind Kind) T(string text) => (text, LabelKind.Text);

    private static (string Text, LabelKind Kind) K(string key) => ($"Diagram.Label.{key}", LabelKind.Key);

    /// <summary>Ficha: título e uma tabela com o conteúdo de cada célula centrado nela.</summary>
    private static void Card(Sketch s, string titleKey, double cellWidth, (string Text, LabelKind Kind)[][] rows, double cellHeight)
    {
        s.Word(titleKey, 0, 12, LabelAnchor.Left, 16);
        int columns = rows.Max(r => r.Length);
        (double left, double top) = s.At(0, 32);
        s.Item(new TableItem(ItemId.New(), new Bounds(left, top, left + (columns * cellWidth), top + (rows.Length * cellHeight)), rows.Length, columns, s.Thin));
        for (int r = 0; r < rows.Length; r++)
        {
            for (int c = 0; c < rows[r].Length; c++)
            {
                (string text, LabelKind kind) = rows[r][c];
                if (text.Length > 0)
                {
                    s.Label(text, kind, (c + 0.5) * cellWidth, 32 + ((r + 0.5) * cellHeight), LabelAnchor.Center, kind == LabelKind.Formula ? 15 : 13);
                }
            }
        }
    }

    /// <summary>Formulário: as fórmulas de um assunto, uma por linha.</summary>
    private static void Formulas(Sketch s, string titleKey, string[] formulas) =>
        Card(s, titleKey, 300, [.. formulas.Select(f => new[] { F(f) })], 54);
}
