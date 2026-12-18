using MGR.Core.Geometry;

namespace MGR.Recognition.SecondOpinion;

/// <summary>
/// Os dois leitores da segunda opinião (ink2latex r3 e screen2tex), carregados uma vez da pasta do app. Sem os arquivos,
/// a lista fica vazia e o reconhecimento segue só com o app.
/// </summary>
public static class SecondOpinionReaders
{
    private static readonly Lazy<IReadOnlyList<IFormulaReader>> s_default = new(() =>
        Load(Path.Combine(AppContext.BaseDirectory, "assets", "models", "second-opinion")));

    /// <summary>Leitores da pasta do app; vazio se faltar algum (a regra precisa dos dois).</summary>
    public static IReadOnlyList<IFormulaReader> Default => s_default.Value;

    public static IReadOnlyList<IFormulaReader> Load(string folder)
    {
        try
        {
            Ink2LatexReader? ink = Ink2LatexReader.TryCreate(Path.Combine(folder, "ink2latex-r3"));
            Screen2TexReader? image = Screen2TexReader.TryCreate(Path.Combine(folder, "screen2tex"));
            if (ink is null || image is null)
            {
                ink?.Dispose();
                image?.Dispose();
                return [];
            }

            return [new Reader(ink.Read), new Reader(image.Read)];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or System.Text.Json.JsonException)
        {
            // Modelo corrompido ou ilegível: o app segue sem a segunda opinião.
            return [];
        }
    }

    private sealed class Reader(Func<IReadOnlyList<IReadOnlyList<InkPoint>>, SecondOpinionResult> read) : IFormulaReader
    {
        public string? ReadLatex(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) =>
            read(strokes) is { Latex: { Length: > 0 } latex } ? latex : null;
    }
}
