using MGR.Core.Geometry;

namespace MGR.Recognition.SecondOpinion;

/// <summary>
/// Os dois leitores externos (ink2latex r3 e screen2tex), carregados uma vez da pasta do app. Servem de segunda opinião
/// (os dois juntos) ou de motor principal (um deles). Sem os arquivos, ficam nulos e o reconhecimento segue só com o app.
/// </summary>
public static class SecondOpinionReaders
{
    private static readonly Lazy<(IFormulaReader? Ink, IFormulaReader? Image)> s_loaded = new(() =>
        LoadEach(Path.Combine(AppContext.BaseDirectory, "assets", "models", "second-opinion")));

    /// <summary>Leitores da pasta do app; vazio se faltar algum (a regra da segunda opinião precisa dos dois).</summary>
    public static IReadOnlyList<IFormulaReader> Default =>
        s_loaded.Value is ({ } ink, { } image) ? [ink, image] : [];

    /// <summary>O leitor de um motor principal externo, ou nulo para o app ou se o modelo não estiver na pasta.</summary>
    public static IFormulaReader? For(RecognitionEngine engine) => engine switch
    {
        RecognitionEngine.Ink2Latex => s_loaded.Value.Ink,
        RecognitionEngine.Screen2Tex => s_loaded.Value.Image,
        _ => null,
    };

    /// <summary>Os leitores que votam no modo combinado; vazio nos outros motores ou se faltar algum modelo.</summary>
    public static IReadOnlyList<IFormulaReader> JuryFor(RecognitionEngine engine) =>
        engine == RecognitionEngine.Combined ? Default : [];

    /// <summary>Se o modelo do motor está na pasta do app (sem carregá-lo).</summary>
    public static bool IsAvailable(RecognitionEngine engine)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "assets", "models", "second-opinion");
        return engine switch
        {
            RecognitionEngine.Ink2Latex => File.Exists(Path.Combine(folder, "ink2latex-r3", "encoder.onnx")),
            RecognitionEngine.Screen2Tex => File.Exists(Path.Combine(folder, "screen2tex", "encoder.int8.onnx")),
            RecognitionEngine.Combined => IsAvailable(RecognitionEngine.Ink2Latex) && IsAvailable(RecognitionEngine.Screen2Tex),
            _ => true,
        };
    }

    public static IReadOnlyList<IFormulaReader> Load(string folder) =>
        LoadEach(folder) is ({ } ink, { } image) ? [ink, image] : [];

    /// <summary>O leitor de um motor, carregado da pasta dos modelos da segunda opinião; nulo se faltar ou não abrir.</summary>
    public static IFormulaReader? Create(RecognitionEngine engine, string folder) => engine switch
    {
        RecognitionEngine.Ink2Latex => Try(() => Ink2LatexReader.TryCreate(Path.Combine(folder, "ink2latex-r3")) is { } reader
            ? new Reader(reader.Read, strokes => reader.ReadAll(strokes, 5), reader.ReadGuided) : null),
        RecognitionEngine.Screen2Tex => Try(() => Screen2TexReader.TryCreate(Path.Combine(folder, "screen2tex")) is { } reader ? new Reader(reader.Read) : null),
        _ => null,
    };

    private static (IFormulaReader? Ink, IFormulaReader? Image) LoadEach(string folder) =>
        (Create(RecognitionEngine.Ink2Latex, folder), Create(RecognitionEngine.Screen2Tex, folder));

    private static IFormulaReader? Try(Func<IFormulaReader?> load)
    {
        try
        {
            return load();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or System.Text.Json.JsonException)
        {
            // Modelo corrompido ou ilegível: o app segue sem ele.
            return null;
        }
    }

    private sealed class Reader(Func<IReadOnlyList<IReadOnlyList<InkPoint>>, SecondOpinionResult> read,
        Func<IReadOnlyList<IReadOnlyList<InkPoint>>, IReadOnlyList<SecondOpinionResult>>? readAll = null,
        Func<IReadOnlyList<IReadOnlyList<InkPoint>>, RecognizedExpression, IReadOnlyList<SecondOpinionResult>>? guided = null) : IFormulaReader
    {
        /// <summary>
        /// Com a busca de vários feixes, cada leitura recebe a parte dela na soma das probabilidades das leituras
        /// encontradas; sem ela, a média geométrica da probabilidade de cada parte.
        /// </summary>
        public IReadOnlyList<FormulaReading> ReadCandidates(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
        {
            if (readAll is null)
            {
                return ReadFormula(strokes) is { } single ? [single] : [];
            }

            return Weigh(readAll(strokes));
        }

        public IReadOnlyList<FormulaReading> ReadGuided(IReadOnlyList<IReadOnlyList<InkPoint>> strokes, RecognizedExpression proposal) =>
            guided is null ? ReadCandidates(strokes) : Weigh(guided(strokes, proposal));

        private static FormulaReading[] Weigh(IReadOnlyList<SecondOpinionResult> readings)
        {
            SecondOpinionResult[] results = [.. readings.Where(r => r.Latex.Length > 0)];
            if (results.Length == 0)
            {
                return [];
            }

            double top = results.Max(r => r.Score);
            double total = results.Sum(r => Math.Exp(r.Score - top));
            return [.. results.Select(r => new FormulaReading(r.Latex, Math.Exp(r.Score - top) / total))];
        }

        public string? ReadLatex(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) => ReadFormula(strokes)?.Latex;

        public FormulaReading? ReadFormula(IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
        {
            SecondOpinionResult result = read(strokes);
            if (result.Latex.Length == 0)
            {
                return null;
            }

            // Média geométrica da probabilidade de cada parte gerada (o fim conta como mais uma).
            double confidence = Math.Exp(result.Score / Math.Max(1, result.Tokens.Count + 1));
            return new FormulaReading(result.Latex, Math.Clamp(confidence, 0, 1));
        }
    }
}
