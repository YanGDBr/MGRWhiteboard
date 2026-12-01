using System.Diagnostics;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition;
using MGR.Recognition.Evaluation;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

// Uso: dotnet run --project tools/MGR.RecognitionBench [pasta de amostras] [--detalhes]
// Para cada classificador, lê cada amostra e compara o texto da leitura com o esperado.
// Convertida = todas as expressões confiáveis (o app trocaria o manuscrito sem perguntar).
Console.OutputEncoding = System.Text.Encoding.UTF8;
string root = FindRoot();

// --roteiro: confere data/samples/prompts.txt (forma esperada de cada alvo ou o erro), sem medir nada.
if (args.Contains("--roteiro"))
{
    string script = Path.Combine(root, "data", "samples", "prompts.txt");
    int bad = 0;
    foreach (string line in File.ReadLines(script).Select(l => l.Trim()).Where(l => l.Length > 0))
    {
        bool ok = line == "rabisco" || MathTextParser.TryParse(line, out _, out int _);
        bad += ok ? 0 : 1;
        string shown = line == "rabisco" ? "(rabisco)" : ok ? MathText.Format(MathTextParser.Parse(line)) : "NÃO ENTENDIDO";
        Console.WriteLine($"{line,-32} → {shown}");
    }

    Console.WriteLine(bad == 0 ? "roteiro ok" : $"{bad} linha(s) com erro");
    return;
}

bool details = args.Contains("--detalhes");
string[] paths = [.. args.Where(a => !a.StartsWith("--", StringComparison.Ordinal))];
string directory = paths.Length > 0 ? paths[0] : Path.Combine(root, "data", "samples", "train");
var detailLines = new List<string>();
List<InkSample> samples = [.. InkSampleStore.LoadAll(directory).Where(s => s.Expected.Length > 0)];
HandwritingProfile profile = File.Exists(HandwritingProfileStore.DefaultPath)
    ? HandwritingProfileStore.Load(HandwritingProfileStore.DefaultPath)
    : HandwritingProfile.Empty;
Console.WriteLine($"{samples.Count} amostras em {directory}; perfil com {profile.Samples.Length} exemplos");

NeuralShapeClassifier neural = NeuralShapeClassifier.CreateDefault()
    ?? throw new InvalidOperationException("Modelo neural não encontrado nos recursos de MGR.Recognition.");
(string Name, ISymbolClassifier Classifier)[] configurations =
[
    ("$Q + perfil", profile.CreateRecognizer(DefaultTemplates.Create())),
    ("neural", neural),
    ("neural + perfil", neural.WithProfile(profile)),
];

var lines = samples.Select(s => new List<string> { s.Expected }).ToList();
var summary = new List<string>();
foreach ((string name, ISymbolClassifier classifier) in configurations)
{
    var recognizer = new ExpressionRecognizer(classifier);
    int correct = 0, convertedRight = 0, convertedWrong = 0;
    var clock = Stopwatch.StartNew();
    for (int i = 0; i < samples.Count; i++)
    {
        RegionRecognition result = recognizer.Recognize(Snapshot(samples[i]));
        string text = string.Join(" ", result.Expressions.OrderBy(e => e.InkBounds.Left).Select(e => MathText.Format(e.Root)));
        bool converted = result.Expressions.Length > 0 && result.Expressions.All(e => e.Status == ExpressionStatus.Confident);
        bool right = Normalize(text) == Normalize(samples[i].Expected);
        correct += right ? 1 : 0;
        convertedRight += right && converted ? 1 : 0;
        convertedWrong += !right && converted ? 1 : 0;
        lines[i].Add($"{text} {(converted ? "C" : "?")}{(right ? "✓" : "✗")}");
        if (details && !right)
        {
            // Leituras de cada símbolo da amostra errada: as três primeiras, com probabilidade ou distância.
            detailLines.Add($"[{name}] {samples[i].Expected} → {text}");
            foreach (var symbol in result.Expressions.SelectMany(e => e.Symbols))
            {
                string readings = string.Join(", ", symbol.Candidates.Take(3).Select(c =>
                    c.HasProbability ? $"{c.ShapeClass} {c.Probability:F2}" : $"{c.ShapeClass} d={c.Distance:F3}"));
                detailLines.Add($"    {symbol.Strokes.Length} traço(s): {readings}");
            }
        }
    }

    summary.Add($"{name}: {correct}/{samples.Count} certas; convertidas certas {convertedRight}, convertidas erradas {convertedWrong}; "
        + $"{clock.Elapsed.TotalMilliseconds / Math.Max(1, samples.Count):F0} ms por amostra");
}

Console.WriteLine(string.Join(" | ", ["esperado", .. configurations.Select(c => c.Name)]));
foreach (List<string> line in lines)
{
    Console.WriteLine(string.Join(" | ", line));
}

Console.WriteLine();
summary.ForEach(Console.WriteLine);
if (details)
{
    Console.WriteLine();
    detailLines.ForEach(Console.WriteLine);
}

static RegionSnapshot Snapshot(InkSample sample)
{
    var document = new BoardDocument();
    var history = new CommandHistory(document);
    foreach (SampleStroke stroke in sample.Strokes)
    {
        history.Execute(DocumentCommands.AddStroke(new Stroke(StrokeId.New(), stroke.Points, StrokeStyle.Default, StrokeKind.Formula)));
    }

    return RegionSnapshot.Capture(document, new Bounds(-1e7, -1e7, 1e7, 1e7));
}

// No texto esperado, "×" é a multiplicação, que no app é o ponto.
static string Normalize(string text) => text.Replace(" ", "", StringComparison.Ordinal).Replace("×", "·", StringComparison.Ordinal);

static string FindRoot()
{
    for (string? dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
    {
        if (File.Exists(Path.Combine(dir, "MGRWhiteboard.slnx")))
        {
            return dir;
        }
    }

    return Directory.GetCurrentDirectory();
}
