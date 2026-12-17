using System.Collections.Immutable;

using MGR.Core.Geometry;

namespace MGR.Recognition.Shapes;

/// <summary>Uma leitura possível de um desenho, com a distância ao exemplo mais parecido daquela classe.</summary>
/// <param name="ShapeClass">Classe de forma (ex.: "x", "2", "hline").</param>
/// <param name="Distance">Distância normalizada do $Q; menor é mais parecido.</param>
/// <param name="FromPersonalTemplate">Se o melhor exemplo da classe veio do perfil pessoal.</param>
/// <param name="Probability">
/// Probabilidade calibrada, quando o classificador é o modelo neural (NaN para o $Q, que só dá distância).
/// Com o modelo neural, <paramref name="ShapeClass"/> é o significado (ex.: "x", "−", "·").
/// </param>
public readonly record struct ShapeCandidate(string ShapeClass, double Distance, bool FromPersonalTemplate, double Probability = double.NaN)
{
    /// <summary>Rótulo da classe de lixo do modelo neural (rabisco ou grupo de traços errado).</summary>
    public const string Junk = "<junk>";

    /// <summary>
    /// Letras que o app junta a este símbolo (l e I no "1", O no "0") e a parte da probabilidade que veio de cada uma: o
    /// contexto da expressão pode preferir a letra. Nulo quando não há.
    /// </summary>
    public IReadOnlyList<(string Label, double Share)>? Variants { get; init; }

    public bool HasProbability => !double.IsNaN(Probability);

    public bool IsJunk => ShapeClass == Junk;
}

/// <summary>
/// Classificador de formas baseado no $Q, com lista de candidatos por classe distinta.
/// O $Q publicado devolve só o exemplo mais próximo; aqui cada classe recebe a menor
/// distância entre os seus exemplos, e as classes são ordenadas por essa distância.
/// </summary>
/// <remarks>
/// Exemplos pessoais somam aos padrão e têm a distância multiplicada por
/// <see cref="PersonalWeight"/> (menor que 1), o que lhes dá preferência sem eliminar os padrão.
/// Thread-safe para leitura; alterações de exemplos devem gerar um novo reconhecedor.
/// </remarks>
public sealed class ShapeRecognizer : ISymbolClassifier
{
    private readonly ImmutableArray<ShapeTemplate> _templates;

    public ShapeRecognizer(IEnumerable<ShapeTemplate> templates, double personalWeight = 0.85)
    {
        ArgumentNullException.ThrowIfNull(templates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(personalWeight);
        _templates = [.. templates];
        PersonalWeight = personalWeight;
    }

    public double PersonalWeight { get; }

    public ImmutableArray<ShapeTemplate> Templates => _templates;

    public IEnumerable<string> ShapeClasses => _templates.Select(t => t.ShapeClass).Distinct();

    public IReadOnlyList<ImmutableArray<ShapeCandidate>> ClassifyBatch(IReadOnlyList<IReadOnlyList<IReadOnlyList<InkPoint>>> drawings)
    {
        ArgumentNullException.ThrowIfNull(drawings);
        return [.. drawings.Select(d => Classify(PointCloud.FromStrokes(d)))];
    }

    public ShapeRecognizer WithTemplates(IEnumerable<ShapeTemplate> templates) => new(templates, PersonalWeight);

    public ImmutableArray<ShapeCandidate> Classify(IReadOnlyList<IReadOnlyList<InkPoint>> strokes) =>
        Classify(PointCloud.FromStrokes(strokes));

    /// <summary>
    /// Até <paramref name="maxCandidates"/> candidatos, do mais para o menos parecido, um por classe.
    /// Classes que já não podem entrar na lista são abandonadas cedo, o que acelera bastante a busca.
    /// </summary>
    public ImmutableArray<ShapeCandidate> Classify(PointCloud cloud, int maxCandidates = 5)
    {
        ArgumentNullException.ThrowIfNull(cloud);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCandidates, 1);
        var best = new Dictionary<string, ShapeCandidate>();
        foreach (ShapeTemplate template in _templates)
        {
            double weight = template.Source == TemplateSource.Personal ? PersonalWeight : 1.0;
            double classBest = best.TryGetValue(template.ShapeClass, out ShapeCandidate current)
                ? current.Distance
                : double.PositiveInfinity;

            // Só interessa se melhorar a própria classe e couber entre os N melhores.
            double limit = Math.Min(classBest, CutOff(best, template.ShapeClass, maxCandidates));
            double distance = CloudMatcher.Distance(cloud, template.Cloud, limit, weight);
            if (distance < limit)
            {
                best[template.ShapeClass] = new ShapeCandidate(
                    template.ShapeClass, distance, template.Source == TemplateSource.Personal);
            }
        }

        return [.. best.Values.OrderBy(c => c.Distance).Take(maxCandidates)];
    }

    /// <summary>Distância do N-ésimo melhor entre as outras classes; acima dela, a classe não entra na lista.</summary>
    private static double CutOff(Dictionary<string, ShapeCandidate> best, string shapeClass, int maxCandidates)
    {
        if (best.Count - (best.ContainsKey(shapeClass) ? 1 : 0) < maxCandidates)
        {
            return double.PositiveInfinity;
        }

        return best.Values
            .Where(c => c.ShapeClass != shapeClass)
            .Select(c => c.Distance)
            .Order()
            .ElementAt(maxCandidates - 1);
    }
}
