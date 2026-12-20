using System.Collections.Immutable;
using System.Globalization;

using Avalonia.Input;

using MGR.App.Board;

namespace MGR.App.Settings;

/// <summary>
/// Teclas que escolhem as ferramentas, configuráveis nas Preferências. Cada ferramenta tem no máximo uma
/// tecla (uma letra ou um algarismo, sem Ctrl, Alt nem Shift) e cada tecla serve a uma ferramenta só.
/// <see cref="Key.None"/> marca uma ferramenta que a pessoa deixou sem atalho.
/// </summary>
public static class ToolShortcuts
{
    /// <summary>Ferramentas que podem ter tecla, na ordem em que aparecem nas Preferências.</summary>
    public static ImmutableArray<BoardTool> Tools { get; } =
    [
        BoardTool.Select, BoardTool.Hand, BoardTool.Laser, BoardTool.Lasso, BoardTool.FormulaPen, BoardTool.FreePen, BoardTool.ShapePen, BoardTool.Highlighter,
        BoardTool.Shapes, BoardTool.Solids, BoardTool.Physics, BoardTool.Chemistry, BoardTool.Circuit, BoardTool.Eraser, BoardTool.TypedFormula, BoardTool.Text,
    ];

    /// <summary>Teclas de fábrica. A Mão começa sem tecla: Espaço segurado já faz o papel dela.</summary>
    public static ImmutableDictionary<BoardTool, Key> Default { get; } = new Dictionary<BoardTool, Key>
    {
        [BoardTool.Select] = Key.V,
        [BoardTool.Hand] = Key.None,
        [BoardTool.Laser] = Key.K,
        [BoardTool.Lasso] = Key.L,
        [BoardTool.FormulaPen] = Key.F,
        [BoardTool.FreePen] = Key.P,
        [BoardTool.ShapePen] = Key.D,
        [BoardTool.Highlighter] = Key.H,
        [BoardTool.Shapes] = Key.G,
        [BoardTool.Solids] = Key.S,
        [BoardTool.Circuit] = Key.C,
        [BoardTool.Chemistry] = Key.Q,
        [BoardTool.Physics] = Key.Y,
        [BoardTool.Eraser] = Key.E,
        [BoardTool.TypedFormula] = Key.M,
        [BoardTool.Text] = Key.T,
    }.ToImmutableDictionary();

    /// <summary>Teclas aceitas como atalho: letras e algarismos da linha de cima.</summary>
    public static bool IsAllowed(Key key) => key is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9);

    /// <summary>Nome curto da tecla ("F", "3"); vazio para nenhuma.</summary>
    public static string Label(Key key) => key switch
    {
        >= Key.D0 and <= Key.D9 => (key - Key.D0).ToString(CultureInfo.InvariantCulture),
        >= Key.A and <= Key.Z => key.ToString(),
        _ => "",
    };

    /// <summary>Ferramenta escolhida pela tecla, se houver.</summary>
    public static BoardTool? ToolFor(IReadOnlyDictionary<BoardTool, Key> keys, Key key)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (!IsAllowed(key))
        {
            return null;
        }

        foreach ((BoardTool tool, Key assigned) in keys)
        {
            if (assigned == key)
            {
                return tool;
            }
        }

        return null;
    }

    /// <summary>
    /// Corrige um mapa lido do arquivo: ferramenta ausente fica com a tecla de fábrica (se estiver livre);
    /// teclas inválidas e repetidas são retiradas, mantendo a primeira ferramenta na ordem de <see cref="Tools"/>.
    /// </summary>
    public static ImmutableDictionary<BoardTool, Key> Sanitize(IReadOnlyDictionary<BoardTool, Key>? keys)
    {
        var result = new Dictionary<BoardTool, Key>();
        var used = new HashSet<Key>();
        foreach (BoardTool tool in Tools)
        {
            Key key = keys is not null && keys.TryGetValue(tool, out Key saved) ? saved : Key.None;
            result[tool] = IsAllowed(key) && used.Add(key) ? key : Key.None;
        }

        // Ferramentas novas (sem entrada no arquivo) ganham a tecla de fábrica se ninguém a usa.
        foreach (BoardTool tool in Tools)
        {
            if (keys is null || !keys.ContainsKey(tool))
            {
                Key key = Default[tool];
                if (IsAllowed(key) && used.Add(key))
                {
                    result[tool] = key;
                }
            }
        }

        return result.ToImmutableDictionary();
    }

    /// <summary>
    /// Dá a tecla à ferramenta. Se outra ferramenta usava essa tecla, as duas trocam: a outra fica com a
    /// tecla antiga desta (ou sem tecla) e é devolvida, para avisar a pessoa.
    /// </summary>
    public static (ImmutableDictionary<BoardTool, Key> Keys, BoardTool? Swapped) Assign(
        ImmutableDictionary<BoardTool, Key> keys, BoardTool tool, Key key)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (key != Key.None && !IsAllowed(key))
        {
            throw new ArgumentOutOfRangeException(nameof(key), key, "Só letras e algarismos podem ser atalhos.");
        }

        Key previous = keys.TryGetValue(tool, out Key current) ? current : Key.None;
        BoardTool? other = key == Key.None ? null : ToolFor(keys, key);
        if (other == tool)
        {
            return (keys, null);
        }

        ImmutableDictionary<BoardTool, Key> result = keys.SetItem(tool, key);
        if (other is BoardTool swapped)
        {
            result = result.SetItem(swapped, previous);
        }

        return (result, other);
    }
}
