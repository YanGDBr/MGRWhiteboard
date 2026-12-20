using System.Globalization;

namespace MGR.Core.Documents;

/// <summary>
/// Escolha de páginas de um PDF como a pessoa digita: vazio ou "todas" = todas; "1-3, 5" = 1, 2, 3 e 5. Os números
/// começam em 1; o resultado é a lista de índices (começando em 0), sem repetir e na ordem do documento.
/// </summary>
public static class PageRange
{
    /// <summary>Lê a escolha; nulo se o texto não é válido ou cita uma página que não existe.</summary>
    public static IReadOnlyList<int>? Parse(string? text, int pageCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageCount);
        string trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0 || trimmed.Equals("todas", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            return [.. Enumerable.Range(0, pageCount)];
        }

        var pages = new SortedSet<int>();
        foreach (string part in trimmed.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] ends = part.Split(['-', '–', '—'], StringSplitOptions.TrimEntries);
            if (ends.Length is < 1 or > 2 || !TryPage(ends[0], pageCount, out int first))
            {
                return null;
            }

            int last = first;
            if (ends.Length == 2 && (!TryPage(ends[1], pageCount, out last) || last < first))
            {
                return null;
            }

            for (int page = first; page <= last; page++)
            {
                pages.Add(page - 1);
            }
        }

        return pages.Count == 0 ? null : [.. pages];
    }

    private static bool TryPage(string text, int pageCount, out int page) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out page) && page >= 1 && page <= pageCount;
}
