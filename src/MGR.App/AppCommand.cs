namespace MGR.App;

/// <summary>
/// Uma ação da paleta de comandos: o nome, o atalho (para a lista de atalhos) e o que fazer. Sem ação,
/// a linha só informa um gesto (por exemplo, "Espaço + arrastar" para mover a lousa).
/// </summary>
public sealed record AppCommand(string Title, string Shortcut, Action? Run)
{
    /// <summary>Busca sem diferença de maiúsculas e acentos: todas as palavras digitadas precisam aparecer.</summary>
    public bool Matches(string query)
    {
        string title = Simplify(Title + " " + Shortcut);
        return Simplify(query).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(title.Contains);
    }

    private static string Simplify(string text)
    {
        string decomposed = text.Normalize(System.Text.NormalizationForm.FormD);
        var builder = new System.Text.StringBuilder(decomposed.Length);
        foreach (char c in decomposed)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }
}
