using MGR.Core.Geometry;

namespace MGR.Recognition.Layout;

public static partial class LayoutParser
{
    // Trabalha na linha já separada de raízes e frações, antes de confundir a perna do q com um índice.
    private static void ReadLineProportions(List<Unit> units, Dictionary<Unit, (Unit Base, bool Superscript)> prescripts)
    {
        Unit[] row = [.. units.Where(u => u.Node is null && u.Bounds.Height > 0 && !prescripts.ContainsKey(u))];
        Bounds[] certain = [.. row.Where(u => IsTallReference(u) && (ValueOf(u) != "9" || u.ForcedLabel is not null))
            .Select(u => u.Bounds)];
        // Um 9 que começa no topo dos demais algarismos também ajuda a localizar a linha (90q, 93q).
        Bounds[] references = [.. certain, .. row.Where(u => u.Shape == "9" && u.ForcedLabel is null
            && certain.Any(r => Math.Abs(r.Top - u.Bounds.Top) < 0.24 * r.Height && r.DistanceTo(u.Bounds) < r.Height))
            .Select(u => u.Bounds)];
        foreach (Unit unit in row.Where(u => u.ForcedLabel is null && u.Shape is "9" or "q"))
        {
            Bounds b = unit.Bounds;
            // Não usar o próprio 9 em dúvida como régua. Num par isolado 9q, a forma mais alta serve de referência.
            Bounds[] near = [.. references.Where(r => r != b && r.Height >= 0.65 * b.Height && r.Height <= 1.95 * b.Height)
                .OrderBy(r => Math.Abs(r.CenterX - b.CenterX)).Take(3)];
            Bounds? preceding = row.Where(o => o != unit && o.Shape is "9" or "q"
                && o.Bounds.Right <= b.CenterX && b.Left - o.Bounds.Right <= b.Height
                && o.Bounds.Top < b.Top - (0.3 * b.Height) && o.Bounds.Bottom < b.Bottom
                && o.Bounds.Height >= b.Height && o.Bounds.Height <= 1.8 * b.Height)
                .Select(o => (Bounds?)o.Bounds).FirstOrDefault();
            if (preceding is { } reference && (near.Length == 0 || b.DistanceTo(reference) < b.DistanceTo(near[0])))
            {
                near = [reference];
            }

            if (near.Length == 0)
            {
                continue;
            }

            double height = Median([.. near.Select(r => r.Height)]);
            double baseline = (near[0].Bottom + Median([.. near.Select(r => r.Bottom)])) / 2;
            double below = (b.Bottom - baseline) / height;
            double body = (baseline - b.Top) / height;
            if (below is >= 0.20 and <= 1.0 && body is >= 0.14 and <= 0.80 && b.Height >= 0.55 * height)
            {
                unit.Shape = "q";
                unit.OnBaseline = true;
                unit.LineBox = new Bounds(b.Left, baseline - height, b.Right, baseline);
            }
            else if (unit.Shape == "q" && body is >= 0.78 and <= 1.28 && unit.Candidates.Any(c => c.ShapeClass == "9"))
            {
                // Em 90q a haste do 9 pode passar um pouco do zero, mas começa no topo dele.
                // Exigir um algarismo colado à direita evita usar uma régua distante para trocar um q.
                bool startsNumber = row.Any(o => o != unit && ValueOf(o) is [char digit] && char.IsAsciiDigit(digit)
                    && o.Bounds.CenterX > b.CenterX && o.Bounds.Left - b.Right <= 0.55 * height
                    && Math.Abs(o.Bounds.Top - b.Top) <= 0.14 * height && o.Bounds.Height >= 0.8 * height);
                if (Math.Abs(below) <= 0.16 || (startsNumber && below is > 0 and <= 0.40))
                {
                    unit.Shape = "9";
                }
            }
        }

        // V·v = Vv pode não ter um único algarismo. Compara as duas alturas só se os pés coincidirem.
        foreach (IGrouping<char, Unit> group in row.Where(u => ValueOf(u) is [char c] && CaseBySizeLetters.Contains(char.ToLowerInvariant(c)))
            .GroupBy(u => char.ToLowerInvariant(ValueOf(u)![0])))
        {
            foreach (Unit unit in group.Where(u => u.ForcedLabel is null))
            {
                Bounds b = unit.Bounds;
                foreach (Unit other in group.Where(o => o != unit).OrderBy(o => Math.Abs(b.CenterX - o.Bounds.CenterX)))
                {
                    double large = Math.Max(b.Height, other.Bounds.Height);
                    double ratio = Math.Min(b.Height, other.Bounds.Height) / large;
                    if (ratio is < 0.26 or > 0.74 || Math.Abs(b.Bottom - other.Bounds.Bottom) > 0.20 * large
                        || Math.Abs(b.CenterX - other.Bounds.CenterX) > 4 * large)
                    {
                        continue;
                    }

                    bool upper = b.Height > other.Bounds.Height;
                    if (other.ForcedLabel is [char fixedLetter] && char.IsUpper(fixedLetter) == upper)
                    {
                        continue;
                    }

                    unit.ContrastCase = (upper ? char.ToUpperInvariant(group.Key) : group.Key).ToString();
                    unit.OnBaseline = true;
                    break;
                }
            }
        }
    }
}
