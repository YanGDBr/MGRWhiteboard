using System.Diagnostics;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition;
using MGR.Recognition.Evaluation;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

// Uso: dotnet run --project tools/MGR.RecognitionBench [pasta de amostras] [--detalhes] [--analise] [--rapido] [--sem-perfil]
// --rapido: só os classificadores neurais (o $Q leva meio segundo por amostra).
// --comparar: original e experimental na mesma escrita, ambos com o perfil completo.
// --experimental: ativa só o caminho novo na medição comum. --teto: diagnostica as hipóteses disponíveis.
// --sem-perfil: a análise usa só o modelo neural (para escrita de outras pessoas, como o conjunto sintético).
// --analise: compara cada símbolo anotado com o que o app (neural + perfil) fez e separa os erros em
// leitura, caixa (maiúscula/minúscula), agrupamento e estrutura. Com --grupos, mostra também, para cada
// símbolo de vários traços partido, como os traços se tocam e as leituras do símbolo inteiro e das partes.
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
// --opcao Nome=valor (pode repetir): muda um limiar de RecognitionOptions só nesta medição, para calibrar.
RecognitionOptions options = RecognitionOptions.Default with { Experimental = args.Contains("--experimental") };
for (int i = 0; i + 1 < args.Length; i++)
{
    if (args[i] == "--opcao")
    {
        string[] pair = args[i + 1].Split('=', 2);
        System.Reflection.PropertyInfo property = typeof(RecognitionOptions).GetProperty(pair[0])
            ?? throw new ArgumentException($"Opção desconhecida: {pair[0]}");
        property.SetValue(options, Convert.ChangeType(pair[1], property.PropertyType, System.Globalization.CultureInfo.InvariantCulture));
        Console.WriteLine($"opção {pair[0]} = {pair[1]}");
    }
}

// --motor ink2latex|screen2tex|combinado: mede com um motor principal externo (a leitura dele quando o app a alinha aos
// traços) ou com os três votando (peso da semelhança: --opcao CombinedFitWeight=N).
int engineAt = Array.IndexOf(args, "--motor");
bool combined = engineAt >= 0 && args[engineAt + 1] == "combinado";
IReadOnlyList<MGR.Recognition.SecondOpinion.IFormulaReader> jury = combined
    ? MGR.Recognition.SecondOpinion.SecondOpinionReaders.Load(Path.Combine(root, "assets", "models", "second-opinion"))
    : [];
if (combined && jury.Count < 2)
{
    throw new InvalidOperationException("O Combinado precisa dos dois modelos externos para uma comparação válida.");
}
MGR.Recognition.SecondOpinion.IFormulaReader? primary = engineAt < 0 || combined ? null : MGR.Recognition.SecondOpinion.SecondOpinionReaders.Create(
    args[engineAt + 1] == "screen2tex" ? MGR.Recognition.SecondOpinion.RecognitionEngine.Screen2Tex : MGR.Recognition.SecondOpinion.RecognitionEngine.Ink2Latex,
    Path.Combine(root, "assets", "models", "second-opinion")) ?? throw new InvalidOperationException("Motor não encontrado em assets/models/second-opinion.");
// --segunda: mede com a segunda opinião ligada, como no app (os dois leitores externos precisam concordar).
IReadOnlyList<MGR.Recognition.SecondOpinion.IFormulaReader> second = args.Contains("--segunda")
    ? MGR.Recognition.SecondOpinion.SecondOpinionReaders.Load(Path.Combine(root, "assets", "models", "second-opinion"))
    : [];
if (second.Count > 0)
{
    Console.WriteLine("segunda opinião ligada");
}

if (primary is not null)
{
    Console.WriteLine($"motor principal: {args[engineAt + 1]}");
}

string[] paths = [.. args.Where((a, i) => !a.StartsWith("--", StringComparison.Ordinal) && (i == 0 || args[i - 1] is not ("--opcao" or "--modelo" or "--motor")))];
string directory = paths.Length > 0 ? paths[0] : Path.Combine(root, "data", "samples", "train");
var detailLines = new List<string>();
List<InkSample> samples = [.. InkSampleStore.LoadAll(directory).Where(s => s.Expected.Length > 0)];
HandwritingProfile profile = !args.Contains("--sem-perfil") && File.Exists(HandwritingProfileStore.DefaultPath)
    ? HandwritingProfileStore.Load(HandwritingProfileStore.DefaultPath)
    : HandwritingProfile.Empty;
Console.WriteLine($"{samples.Count} amostras em {directory}; perfil com {profile.Samples.Length} exemplos");

// --modelo pasta: mede com outro modelo (symbol-classifier.onnx e .json da pasta), sem trocar o do app.
int modelAt = Array.IndexOf(args, "--modelo");
NeuralShapeClassifier neural = modelAt >= 0
    ? new NeuralShapeClassifier(new MGR.Recognition.Neural.NeuralSymbolClassifier(
        Path.Combine(args[modelAt + 1], "symbol-classifier.onnx"), Path.Combine(args[modelAt + 1], "symbol-classifier.json")))
    : NeuralShapeClassifier.CreateDefault()
        ?? throw new InvalidOperationException("Modelo neural não encontrado nos recursos de MGR.Recognition.");
RecognitionOptions personal = options with
{
    UppercaseThresholds = CaseSizes.Thresholds(profile.Cases),
    PersonalPairs = profile.Pairs,
};
ISymbolClassifier personalized = neural.WithProfile(profile);
var configurations = new List<(string Name, ISymbolClassifier Classifier, RecognitionOptions Options)>();
if (args.Contains("--comparar"))
{
    configurations.Add(("original", personalized, personal with { Experimental = false }));
    if (args.Contains("--etapas"))
    {
        var previous = personal with { Experimental = true, ReviewDisagreements = false, CompareWholeExpression = false };
        configurations.Add(("R39", new TrajectoryClassifier(personalized, profile), previous));
    }
    configurations.Add(("experimental", new TrajectoryClassifier(personalized, profile), personal with { Experimental = true }));
}
else
{
    if (!args.Contains("--rapido"))
    {
        configurations.Add(("$Q + perfil", profile.CreateRecognizer(DefaultTemplates.Create()), personal));
    }

    configurations.Add(("neural", neural, options));
    configurations.Add(("neural + perfil", options.Experimental ? new TrajectoryClassifier(personalized, profile) : personalized, personal));
}

if (args.Contains("--teto"))
{
    var readers = MGR.Recognition.SecondOpinion.SecondOpinionReaders.Load(Path.Combine(root, "assets", "models", "second-opinion"));
    if (readers.Count < 2)
    {
        throw new InvalidOperationException("A análise do teto precisa do r3 e do screen2tex.");
    }

    var app = new ExpressionRecognizer(personalized, personal with { Experimental = false });
    int local = 0, top = 0, any = 0, joined = 0, lost = 0, novel = 0, parts = 0, grouped = 0, annotated = 0;
    foreach (InkSample sample in samples)
    {
        var ids = sample.Strokes.ToDictionary(s => s.Id, _ => StrokeId.New());
        var snapshot = Snapshot(sample, ids);
        var result = app.Recognize(snapshot);
        string expected = Normalize(sample.Expected);
        string fromApp = Normalize(string.Join(" ", result.Expressions.OrderBy(e => e.InkBounds.Left).Select(e => MathText.Format(e.Root))));
        var ink = snapshot.Strokes.OrderBy(s => s.StartTimeMs).Select(s => (IReadOnlyList<InkPoint>)s.Points).ToArray();
        var raw = readers.Select(r => r.ReadCandidates(ink)).ToArray();
        var variants = raw.Select(r => r.Select(c => MGR.Recognition.SecondOpinion.LatexReading.TryParse(c.Latex)).ToArray()).ToArray();
        bool Correct(MathNode? node) => node is not null && Normalize(MathText.Format(node)) == expected;
        bool found = fromApp == expected || variants.Any(r => r.Any(Correct));
        local += fromApp == expected ? 1 : 0;
        top += fromApp == expected || variants.Any(r => r.Length > 0 && Correct(r[0])) ? 1 : 0;
        any += found ? 1 : 0;
        // Diagnóstico por amostra inteira. Não aplicar votos à primeira parte quando a região foi dividida.
        if (result.Expressions is [var single] && single.Symbols.Sum(s => s.Strokes.Length) == snapshot.Strokes.Length
            && snapshot.Strokes.Length <= 40 && single.Root is not SystemNode)
        {
            var picked = MGR.Recognition.SecondOpinion.SecondOpinionJudge.Combine(single, raw, personalized, app.Options) ?? single;
            joined++;
            lost += found && !Correct(picked.Root) ? 1 : 0;
        }

        if (MathTextParser.TryParse(sample.Expected, out MathNode? answer, out int _) && answer is not null)
        {
            string[] target = RecognitionEvaluator.Leaves(answer).Select(s => s.Value).ToArray();
            var sequences = variants.SelectMany(r => r).OfType<MathNode>().Concat(result.Expressions.Select(e => e.Root))
                .Select(n => RecognitionEvaluator.Leaves(n).Select(s => s.Value).ToArray()).Where(a => a.Length == target.Length).ToList();
            // Teto otimista: dá a estrutura e a posição de cada símbolo, sem provar que os traços se alinham.
            bool possible = target.Length > 0 && target.Select((s, i) => sequences.Any(a => a[i] == s)).All(ok => ok);
            parts += possible ? 1 : 0;
            novel += possible && !found ? 1 : 0;
        }

        if (!sample.Symbols.IsEmpty && sample.Symbols.SelectMany(s => s.StrokeIds).Order().SequenceEqual(ids.Keys.Order()))
        {
            annotated++;
            var fixedRead = app.Recognize(Snapshot(sample, ids, useGroups: true));
            grouped += Normalize(string.Join(" ", fixedRead.Expressions.OrderBy(e => e.InkBounds.Left)
                .Select(e => MathText.Format(e.Root)))) == expected ? 1 : 0;
        }
    }

    Console.WriteLine($"{samples.Count} amostras. App {local}, alguma primeira leitura {top}, qualquer hipótese {any}.");
    Console.WriteLine($"Corretas disponíveis e perdidas no Combinado original: {lost} em {joined} regiões únicas elegíveis.");
    Console.WriteLine($"Símbolos por posição com estrutura fornecida: {parts}, incluindo {novel} ausentes das respostas inteiras.");
    Console.WriteLine($"App com agrupamento fornecido: {grouped}/{annotated} com anotação completa.");
    return;
}

// --tokenizar entrada.txt saida.txt: cada linha de texto do app (MathText) vira a sequência de símbolos e estrutura
// que o contexto da expressão usa (FormulaContext.Tokens), para treinar o modelo de linguagem em Python.
int tokenizeAt = Array.IndexOf(args, "--tokenizar");
if (tokenizeAt >= 0)
{
    int bad = 0, good = 0;
    using var output = new StreamWriter(args[tokenizeAt + 2]);
    foreach (string line in File.ReadLines(args[tokenizeAt + 1]))
    {
        if (MathTextParser.TryParse(line.Trim(), out MathNode? node, out int _) && node is not null)
        {
            output.WriteLine(string.Join(" ", MGR.Recognition.Layout.FormulaContext.Tokens(node)
                .Select(t => t.Token + "\u001f" + MGR.Recognition.Layout.FormulaContext.ClassOf(t.Token))));
            good++;
        }
        else
        {
            bad++;
        }
    }

    Console.WriteLine($"{good} linhas; {bad} não entendidas");
    return;
}

// --calibrar: cada subpasta é uma pessoa, com "calibracao" (as fórmulas de Calibration, copiadas) e "uso" (outras). Mede
// as fórmulas novas sem perfil e com o perfil aprendido só das primeiras N cópias.
if (args.Contains("--calibrar"))
{
    static string? Entry(string label) => ShapeMeanings.ShapeOf(label) ?? label;
    static Stroke[] Ink(InkSample x) => [.. x.Strokes.Select(k => new Stroke(StrokeId.New(), k.Points, StrokeStyle.Default, StrokeKind.Formula))];
    var totals = new SortedDictionary<int, (int Right, int ConvertedRight, int ConvertedWrong, int All, int Worse)>();
    foreach (string person in Directory.GetDirectories(directory))
    {
        List<InkSample> copies = [.. InkSampleStore.LoadAll(Path.Combine(person, "calibracao"))], uses = [.. InkSampleStore.LoadAll(Path.Combine(person, "uso"))];
        HandwritingProfile learned = HandwritingProfile.Empty;
        int alone = 0;
        for (int n = 0; n <= copies.Count; n++)
        {
            if (n > 0 && Calibration.Learn(learned, MathTextParser.Parse(copies[n - 1].Expected), Ink(copies[n - 1]), neural, Entry) is { } step)
            {
                learned = step.Profile;
            }

            if (n is not (0 or 5 or 10) && n != copies.Count)
            {
                continue;
            }

            var recognizer = new ExpressionRecognizer(args.Contains("--sem-desenho") ? neural : neural.WithProfile(learned), options with
            {
                UppercaseThresholds = args.Contains("--sem-caixa") ? options.UppercaseThresholds : CaseSizes.Thresholds(learned.Cases),
                PersonalPairs = args.Contains("--sem-pares") ? [] : learned.Pairs,
            });
            (int right, int good, int wrong) = (0, 0, 0);
            foreach (InkSample use in uses)
            {
                RegionRecognition read = recognizer.Recognize(Snapshot(use));
                bool ok = Normalize(string.Join(" ", read.Expressions.OrderBy(e => e.InkBounds.Left).Select(e => MathText.Format(e.Root)))) == Normalize(use.Expected);
                bool converted = read.Expressions.Length > 0 && read.Expressions.All(e => e.Status == ExpressionStatus.Confident);
                if (details && !ok && n == copies.Count)
                {
                    Console.WriteLine($"  {Path.GetFileName(person)} {use.Expected} → {string.Join(" ", read.Expressions.Select(e => MathText.Format(e.Root)))}");
                }

                (right, good, wrong) = (right + (ok ? 1 : 0), good + (ok && converted ? 1 : 0), wrong + (!ok && converted ? 1 : 0));
            }

            alone = n == 0 ? right : alone;
            (int r, int g, int w, int a, int d) = totals.GetValueOrDefault(n);
            totals[n] = (r + right, g + good, w + wrong, a + uses.Count, d + (right < alone ? 1 : 0));
        }
    }

    foreach ((int n, (int r, int g, int w, int a, int d)) in totals)
    {
        Console.WriteLine($"{n,2} fórmulas copiadas: {r}/{a} certas; convertidas certas {g}, erradas {w}; pessoas que pioraram {d}");
    }

    return;
}

// --r3: quanto o ink2latex r3 acerta sozinho (busca simples e com 5 feixes) e quanto sobra dele como motor principal do app.
if (args.Contains("--r3"))
{
    using var r3 = MGR.Recognition.SecondOpinion.Ink2LatexReader.TryCreate(Path.Combine(root, "assets", "models", "second-opinion", "ink2latex-r3"))
        ?? throw new InvalidOperationException("r3 não encontrado");
    var asPrimary = new ExpressionRecognizer(personalized, personal,
        primary: MGR.Recognition.SecondOpinion.SecondOpinionReaders.Create(MGR.Recognition.SecondOpinion.RecognitionEngine.Ink2Latex, Path.Combine(root, "assets", "models", "second-opinion")));
    var appOnly = new ExpressionRecognizer(personalized, personal);
    int greedyOk = 0, beamOk = 0, primaryOk = 0, appOk = 0, anyBeam = 0;
    var reasons = new Dictionary<string, int>(StringComparer.Ordinal);
    foreach (InkSample sample in samples)
    {
        IReadOnlyList<InkPoint>[] ink = [.. sample.Strokes.OrderBy(x => x.Points[0].TimestampMs).Select(x => (IReadOnlyList<InkPoint>)x.Points)];
        string expected = Normalize(sample.Expected);
        string greedy = Normalize(MGR.Recognition.SecondOpinion.LatexReading.Canonical(r3.Read(ink, 1).Latex) ?? "");
        var beams = r3.ReadAll(ink, 5).Select(r => Normalize(MGR.Recognition.SecondOpinion.LatexReading.Canonical(r.Latex) ?? "")).ToArray();
        string beam = beams.FirstOrDefault() ?? "";
        anyBeam += beams.Contains(expected) ? 1 : 0;
        RegionRecognition primaryRead = asPrimary.Recognize(Snapshot(sample));
        string viaApp = Normalize(string.Join(" ", primaryRead.Expressions.OrderBy(e => e.InkBounds.Left).Select(e => MathText.Format(e.Root))));
        string app = Normalize(string.Join(" ", appOnly.Recognize(Snapshot(sample)).Expressions.OrderBy(e => e.InkBounds.Left).Select(e => MathText.Format(e.Root))));
        greedyOk += greedy == expected ? 1 : 0;
        beamOk += beam == expected ? 1 : 0;
        primaryOk += viaApp == expected ? 1 : 0;
        appOk += app == expected ? 1 : 0;
        if (greedy == expected && viaApp != expected)
        {
            // Por que o app descartou a leitura certa do r3.
            string reason;
            if (primaryRead.Expressions.Length != 1)
            {
                reason = $"app dividiu em {primaryRead.Expressions.Length} fórmulas";
            }
            else
            {
                RecognizedExpression e = primaryRead.Expressions[0];
                Stroke[] all = [.. e.Symbols.SelectMany(x => x.Strokes)];
                MathNode parsed = MGR.Recognition.SecondOpinion.LatexReading.TryParse(r3.Read(ink, 1).Latex)!;
                FormulaAlignmentResult? aligned = FormulaAlignment.Align(parsed, all, neural.WithProfile(profile));
                reason = aligned is null ? "não alinhou"
                    : aligned.Symbols.Sum(x => x.Strokes.Length) != all.Length ? "alinhou sem cobrir todos os traços"
                    : 2 * aligned.Symbols.Count(x => x.Confidence < MGR.Recognition.SecondOpinion.SecondOpinionJudge.MinAlignment) > aligned.Symbols.Length ? "alinhamento fraco"
                    : "o analisador montou outra árvore";
            }

            reasons[reason] = reasons.GetValueOrDefault(reason) + 1;
            Console.WriteLine($"  {sample.Expected}: r3 {greedy} | app com r3 {viaApp} ({reason})");
        }
    }

    Console.WriteLine($"{samples.Count} amostras: r3 sozinho {greedyOk} (5 feixes: {beamOk}); app com r3 principal {primaryOk}; app sozinho {appOk}");
    Console.WriteLine($"Resposta presente em qualquer um dos cinco feixes: {anyBeam}");
    foreach ((string reason, int n) in reasons.OrderByDescending(r => r.Value))
    {
        Console.WriteLine($"  descartes: {reason}: {n}");
    }

    return;
}

// --alinhar: alinhamento forçado da calibração (FormulaAlignment) com a anotação como gabarito, por faixa de confiança.
if (args.Contains("--alinhar"))
{
    int done = 0, perfect = 0, none = 0;
    var bins = new (int Right, int All)[10];
    var clockAlign = Stopwatch.StartNew();
    foreach (InkSample sample in samples.Where(x => x.Symbols.Length > 1 && !x.Expected.Contains("sqrt", StringComparison.Ordinal)))
    {
        var ink = sample.Strokes.ToDictionary(x => x.Id, x => new Stroke(StrokeId.New(), x.Points, StrokeStyle.Default, StrokeKind.Formula));
        done++;
        if (FormulaAlignment.Align(MathTextParser.Parse(sample.Expected), [.. ink.Values], neural) is not { } aligned)
        {
            none++;
            continue;
        }

        HashSet<string> truth = [.. sample.Symbols.Select(x => string.Join(',', x.StrokeIds.Select(id => ink[id].Id.Value).Order()) + x.Label)];
        bool all = true;
        foreach (AlignedFormulaSymbol symbol in aligned.Symbols)
        {
            bool right = truth.Contains(string.Join(',', symbol.Strokes.Select(x => x.Id.Value).Order()) + symbol.Expected.Value);
            int bin = Math.Clamp((int)(symbol.Confidence * 10), 0, 9);
            bins[bin] = (bins[bin].Right + (right ? 1 : 0), bins[bin].All + 1);
            all &= right;
        }

        perfect += all ? 1 : 0;
        if (details && !all)
        {
            Console.WriteLine($"  {sample.Expected}: confiança {aligned.Confidence:F2}");
        }
    }

    Console.WriteLine($"fórmulas {done}; alinhadas inteiras {perfect}; sem alinhamento {none}; símbolos certos {bins.Sum(b => b.Right)}/{bins.Sum(b => b.All)}; {clockAlign.Elapsed.TotalMilliseconds / done:F0} ms por fórmula");
    Console.WriteLine(string.Join("  ", bins.Select((b, i) => $"{i / 10.0:F1}: {b.Right}/{b.All}")));
    return;
}

// --rabiscos: o que o app faz com as amostras anotadas como rabisco (devem ficar manuscritas).
if (args.Contains("--rabiscos"))
{
    var recognizer = new ExpressionRecognizer(neural.WithProfile(profile), options);
    foreach (InkSample sample in InkSampleStore.LoadAll(directory).Where(s => s.Symbols.Any(x => x.IsScribble)))
    {
        RegionRecognition result = recognizer.Recognize(Snapshot(sample));
        foreach (RecognizedExpression e in result.Expressions)
        {
            string readings = string.Join(" ", e.Symbols.Select(x => $"{x.BestShape}:{(x.Candidates.IsEmpty ? 0 : x.Candidates[0].Probability):F2}"));
            Console.WriteLine($"{(e.Status == ExpressionStatus.Confident ? "CONVERTIDO" : "manuscrito")} {MathText.Format(e.Root)}  [{readings}]");
        }
    }

    return;
}

// --pares saida.csv: medidas de cada par de traços vizinhos e se são do mesmo símbolo (treino do agrupamento, R10).
int pairsAt = Array.IndexOf(args, "--pares");
if (pairsAt >= 0)
{
    var grouper = new MGR.Recognition.Layout.StrokeGrouper(neural, options);
    using var writer = new StreamWriter(args[pairsAt + 1]);
    writer.WriteLine(string.Join(",", ["amostra", "mesmo", .. MGR.Recognition.Layout.StrokePairs.FeatureNames]));
    int rows = 0;
    for (int i = 0; i < samples.Count; i++)
    {
        var strokes = samples[i].Strokes.ToDictionary(s => s.Id, s => new Stroke(StrokeId.New(), s.Points, StrokeStyle.Default, StrokeKind.Formula));
        var symbolOf = new Dictionary<StrokeId, int>();
        for (int k = 0; k < samples[i].Symbols.Length; k++)
        {
            foreach (string id in samples[i].Symbols[k].StrokeIds)
            {
                symbolOf[strokes[id].Id] = k;
            }
        }

        foreach ((Stroke a, Stroke b, double[] features) in grouper.NeighborPairs([.. strokes.Values]))
        {
            bool same = symbolOf.TryGetValue(a.Id, out int sa) && symbolOf.TryGetValue(b.Id, out int sb) && sa == sb;
            writer.WriteLine(string.Join(",", [i.ToString(System.Globalization.CultureInfo.InvariantCulture), same ? "1" : "0",
                .. features.Select(f => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture))]));
            rows++;
        }
    }

    Console.WriteLine($"{rows} pares em {args[pairsAt + 1]}");
    return;
}

if (args.Contains("--analise"))
{
    var config = args.Contains("--sem-perfil") ? ("neural", (ISymbolClassifier)neural, options) : configurations[^1];
    Analyze(samples, config.Item2, args.Contains("--grupos"), new ExpressionRecognizer(config.Item2, config.Item3, second, primary, jury));
    return;
}

var lines = samples.Select(s => new List<string> { s.Expected }).ToList();
var summary = new List<string>();
var baseline = new (bool Right, bool Converted)[samples.Count];
foreach ((string name, ISymbolClassifier classifier, RecognitionOptions mode) in configurations)
{
    var recognizer = new ExpressionRecognizer(classifier, mode, second, primary, jury);
    int gained = 0, lost = 0, newMistakes = 0, prevented = 0;
    int correct = 0, convertedRight = 0, convertedWrong = 0;
    var clock = Stopwatch.StartNew();
    for (int i = 0; i < samples.Count; i++)
    {
        RegionRecognition result = recognizer.Recognize(Snapshot(samples[i]));
        string text = string.Join(" ", result.Expressions.OrderBy(e => e.InkBounds.Left).Select(e => MathText.Format(e.Root)));
        bool converted = result.Expressions.Length > 0 && result.Expressions.All(e => e.Status == ExpressionStatus.Confident);
        bool right = Normalize(text) == Normalize(samples[i].Expected);
        if (name == "original")
        {
            baseline[i] = (right, converted);
        }
        else if (name == "experimental")
        {
            var before = baseline[i];
            gained += !before.Right && right ? 1 : 0;
            lost += before.Right && !right ? 1 : 0;
            bool mistake = !right && converted, wasMistake = !before.Right && before.Converted;
            newMistakes += mistake && !wasMistake ? 1 : 0;
            prevented += !mistake && wasMistake ? 1 : 0;
        }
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
    if (name == "experimental")
    {
        summary.Add($"Acertos ganhos {gained}, perdidos {lost}. Erros sem aviso novos {newMistakes}, evitados {prevented}.");
    }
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

// Traços do símbolo anotado: como cada par se toca e as leituras do grupo inteiro e de cada traço.
static IEnumerable<string> DescribeGroup(InkSample sample, SampleSymbol symbol, ISymbolClassifier classifier)
{
    var all = sample.Strokes.ToDictionary(s => s.Id, s => new Stroke(StrokeId.New(), s.Points, StrokeStyle.Default, StrokeKind.Formula));
    double[] sizes = [.. all.Values.Select(s => Math.Max(s.Bounds.Width, s.Bounds.Height)).Order()];
    double typical = sizes[sizes.Length / 2];
    Stroke[] members = [.. symbol.StrokeIds.Select(id => all[id])];
    IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings =
        [[.. members.Select(m => (IReadOnlyList<InkPoint>)m.Points)], .. members.Select(m => (IReadOnlyList<IReadOnlyList<InkPoint>>)[m.Points])];
    IReadOnlyList<System.Collections.Immutable.ImmutableArray<ShapeCandidate>> read = classifier.ClassifyBatch(drawings);
    static string Top(System.Collections.Immutable.ImmutableArray<ShapeCandidate> c) =>
        string.Join(", ", c.Take(3).Select(x => $"{(x.IsJunk ? "<lixo>" : x.ShapeClass)} {x.Probability:F2}"));
    yield return $"  inteiro: {Top(read[0])}";
    for (int i = 0; i < members.Length; i++)
    {
        Bounds b = members[i].Bounds;
        yield return $"  traço {i + 1} ({b.Width / typical:F2}×{b.Height / typical:F2}): {Top(read[i + 1])}";
    }

    for (int i = 0; i < members.Length; i++)
    {
        for (int j = i + 1; j < members.Length; j++)
        {
            double distance = MGR.Recognition.Layout.StrokeGrouper.PolylineDistance(members[i], members[j], 0) / typical;
            bool middle = MGR.Recognition.Layout.StrokeGrouper.CrossThroughMiddle(members[i], members[j]);
            yield return $"  par {i + 1}-{j + 1}: distância {distance:F3}, cruza {(MGR.Recognition.Layout.StrokeGrouper.Cross(members[i], members[j]) ? "sim" : "não")}, pelo meio {(middle ? "sim" : "não")}";
        }
    }
}

static RegionSnapshot Snapshot(InkSample sample, Dictionary<string, StrokeId>? ids = null, bool useGroups = false)
{
    var document = new BoardDocument();
    var history = new CommandHistory(document);
    foreach (SampleStroke stroke in sample.Strokes)
    {
        StrokeId id = ids is null ? StrokeId.New() : ids[stroke.Id];
        history.Execute(DocumentCommands.AddStroke(new Stroke(id, stroke.Points, StrokeStyle.Default, StrokeKind.Formula)));
    }

    if (useGroups && ids is not null)
    {
        history.Execute(DocumentCommands.Decide(document, [.. sample.Symbols.Select(s =>
            new SymbolDecision(s.StrokeIds.Select(id => ids[id]), s.IsScribble ? SymbolDecisionKind.KeepInk : SymbolDecisionKind.Group))],
            "Conferir o agrupamento anotado"));
    }

    return RegionSnapshot.Capture(document, new Bounds(-1e7, -1e7, 1e7, 1e7));
}

static void Analyze(IReadOnlyList<InkSample> samples, ISymbolClassifier classifier, bool groupDetails, ExpressionRecognizer recognizer)
{
    var groupLines = new List<string>();
    var reading = new Dictionary<string, int>(StringComparer.Ordinal);
    var letterCase = new Dictionary<string, int>(StringComparer.Ordinal);
    var grouping = new Dictionary<string, int>(StringComparer.Ordinal);
    var structure = new List<string>();
    var groupingWhere = new List<string>();
    int total = 0, grouped = 0, right = 0;
    foreach (InkSample sample in samples)
    {
        Dictionary<string, StrokeId> ids = sample.Strokes.ToDictionary(s => s.Id, _ => StrokeId.New());
        RegionRecognition result = recognizer.Recognize(Snapshot(sample, ids));
        var leaves = new List<(string Value, HashSet<StrokeId> Strokes)>();
        foreach (RecognizedExpression expression in result.Expressions)
        {
            leaves.AddRange(RecognitionEvaluator.Leaves(expression.Root).Select(l => (l.Value, new HashSet<StrokeId>(l.Strokes))));
        }

        bool symbolsRight = true;
        foreach (SampleSymbol symbol in sample.Symbols.Where(s => !s.IsScribble))
        {
            total++;
            string expected = Label(symbol.Label);
            HashSet<StrokeId> strokes = [.. symbol.StrokeIds.Select(id => ids[id])];
            (string Value, HashSet<StrokeId> Strokes) match = leaves.FirstOrDefault(l => l.Strokes.SetEquals(strokes));
            if (match.Value is null)
            {
                // Agrupamento: o símbolo virou pedaços (ou foi junto com traços de outro, marcado com *).
                string pieces = string.Join(" + ", leaves.Where(l => l.Strokes.Overlaps(strokes))
                    .Select(l => l.Strokes.IsSubsetOf(strokes) ? l.Value : l.Value + "*"));
                Count(grouping, $"{expected} → {(pieces.Length == 0 ? "(nada)" : pieces)}");
                groupingWhere.Add($"{sample.Expected}: {expected} → {(pieces.Length == 0 ? "(nada)" : pieces)}");
                if (groupDetails && symbol.StrokeIds.Length > 1)
                {
                    groupLines.Add($"[{expected}] em {sample.Expected}");
                    groupLines.AddRange(DescribeGroup(sample, symbol, classifier));
                }
                symbolsRight = false;
                continue;
            }

            grouped++;
            string got = Label(match.Value);
            if (got == expected)
            {
                right++;
                continue;
            }

            symbolsRight = false;
            Count(string.Equals(got, expected, StringComparison.OrdinalIgnoreCase) ? letterCase : reading, $"{expected} → {got}");
        }

        string text = string.Join(" ", result.Expressions.OrderBy(e => e.InkBounds.Left).Select(e => MathText.Format(e.Root)));
        if (symbolsRight && Normalize(text) != Normalize(sample.Expected))
        {
            structure.Add($"{sample.Expected}  →  {text}");
        }
    }

    Console.WriteLine($"símbolos anotados {total}; agrupados certo {grouped} ({100.0 * grouped / total:F1}%); lidos certo {right} ({100.0 * right / total:F1}%)");
    Print("LEITURA (agrupado certo, símbolo errado)", reading);
    Print("CAIXA (maiúscula/minúscula)", letterCase);
    Print("AGRUPAMENTO (traços do símbolo → o que o app formou)", grouping);
    Console.WriteLine("  onde:");
    groupingWhere.ForEach(line => Console.WriteLine("    " + line));
    Console.WriteLine($"ESTRUTURA (todos os símbolos certos, árvore errada): {structure.Count}");
    structure.ForEach(line => Console.WriteLine("  " + line));
    if (groupDetails)
    {
        Console.WriteLine("DETALHES DOS SÍMBOLOS PARTIDOS");
        groupLines.ForEach(line => Console.WriteLine("  " + line));
    }

    static void Count(Dictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;

    static void Print(string title, Dictionary<string, int> counts)
    {
        Console.WriteLine($"{title}: {counts.Values.Sum()}");
        foreach ((string key, int n) in counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal))
        {
            Console.WriteLine($"  {n,3}×  {key}");
        }
    }

    // Rótulos digitados na anotação: "-" é o menos; "×" é a multiplicação do app (ponto).
    static string Label(string label) => label switch { "-" => "−", "×" => "·", "—" => "−", _ => label };

}

// No texto esperado, "×" é a multiplicação, que no app é o ponto. O esperado passa pela forma canônica do app
// (as amostras sintéticas escrevem o texto como sai da gramática, sem chaves redundantes nem espaços).
static string Normalize(string text)
{
    string plain = text.Replace(" ", "", StringComparison.Ordinal).Replace("×", "·", StringComparison.Ordinal);
    return MathTextParser.TryParse(plain, out MathNode? node, out int _) && node is not null
        ? MathText.Format(node).Replace(" ", "", StringComparison.Ordinal)
        : plain;
}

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
