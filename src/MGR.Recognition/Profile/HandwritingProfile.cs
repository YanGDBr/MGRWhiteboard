using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Profile;

/// <summary>De onde veio um exemplo pessoal.</summary>
public enum SampleSource
{
    /// <summary>Desenhado em "Minha caligrafia" (ou por "Ensinar este símbolo").</summary>
    Taught,

    /// <summary>Guardado quando a pessoa corrigiu a leitura de um símbolo na lousa.</summary>
    Correction,
}

/// <summary>Um exemplo de como a pessoa desenha uma forma.</summary>
public sealed record PersonalSample(
    Guid Id,
    string ShapeClass,
    ImmutableArray<ImmutableArray<InkPoint>> Strokes,
    DateTimeOffset CreatedAt,
    SampleSource Source = SampleSource.Taught)
{
    public static PersonalSample Create(
        string shapeClass, IEnumerable<IEnumerable<InkPoint>> strokes, SampleSource source = SampleSource.Taught) =>
        new(Guid.NewGuid(), shapeClass, [.. strokes.Select(s => s.ToImmutableArray())], DateTimeOffset.Now, source);

    public ShapeTemplate ToTemplate() =>
        new(ShapeClass, [.. Strokes.Select(s => (IReadOnlyList<InkPoint>)s)], TemplateSource.Personal);
}

/// <summary>Par de traços que a pessoa juntou ou separou na lousa, pelas medidas de <see cref="Layout.StrokePairs"/>.</summary>
public sealed record PairExample(ImmutableArray<double> Features, bool Same);

/// <summary>
/// Perfil de caligrafia: os exemplos pessoais da pessoa. Fica no computador, separado das lousas.
/// É imutável; cada alteração devolve um novo perfil.
/// </summary>
public sealed record HandwritingProfile(ImmutableArray<PersonalSample> Samples)
{
    public static HandwritingProfile Empty { get; } = new([]);

    /// <summary>Tamanhos aprendidos das correções entre maiúscula e minúscula de mesmo desenho.</summary>
    public ImmutableArray<CaseExample> Cases { get; init; } = [];

    /// <summary>Correções de agrupamento feitas na lousa.</summary>
    public ImmutableArray<PairExample> Pairs { get; init; } = [];

    /// <summary>Este perfil sem o que <paramref name="after"/> tem a mais que <paramref name="before"/> (a correção foi desfeita).</summary>
    public HandwritingProfile Without(HandwritingProfile before, HandwritingProfile after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        HashSet<object> added = new(ReferenceEqualityComparer.Instance);
        added.UnionWith(after.Samples.Except(before.Samples));
        added.UnionWith(after.Cases.Where(c => !before.Cases.Any(o => ReferenceEquals(o, c))));
        added.UnionWith(after.Pairs.Where(p => !before.Pairs.Any(o => ReferenceEquals(o, p))));
        return new HandwritingProfile([.. Samples.Where(s => !added.Contains(s))])
        {
            Cases = [.. Cases.Where(c => !added.Contains(c))],
            Pairs = [.. Pairs.Where(p => !added.Contains(p))],
        };
    }

    /// <summary>Quantas correções de agrupamento ficam guardadas (as mais antigas saem).</summary>
    public const int MaxPairs = 100;

    public HandwritingProfile AddPair(double[] features, bool same) =>
        this with { Pairs = [.. Pairs.TakeLast(MaxPairs - 1), new PairExample([.. features], same)] };

    /// <summary>Quantos tamanhos de cada letra e caixa ficam guardados (os mais antigos saem).</summary>
    public const int MaxCasesPerLetter = 10;

    /// <summary>Guarda a altura de uma letra cuja caixa a pessoa corrigiu.</summary>
    public HandwritingProfile AddCase(char letter, bool upper, double ratio)
    {
        char lower = char.ToLowerInvariant(letter);
        bool Same(CaseExample e) => e.Letter == lower && e.Upper == upper;
        return this with
        {
            Cases = [.. Cases.Where(e => !Same(e)), .. Cases.Where(Same).OrderBy(e => e.CreatedAt).TakeLast(MaxCasesPerLetter - 1),
                new CaseExample(lower, upper, ratio, DateTimeOffset.Now)],
        };
    }

    public int CountFor(string shapeClass) => Samples.Count(s => s.ShapeClass == shapeClass);

    public IEnumerable<PersonalSample> SamplesFor(string shapeClass) => Samples.Where(s => s.ShapeClass == shapeClass);

    public HandwritingProfile Add(PersonalSample sample) => this with { Samples = Samples.Add(sample) };

    public HandwritingProfile Remove(Guid sampleId) => this with { Samples = [.. Samples.Where(s => s.Id != sampleId)] };

    /// <summary>Quantos exemplos de correção cada símbolo guarda (os mais antigos saem).</summary>
    public const int MaxCorrectionsPerShape = 20;

    /// <summary>
    /// Guarda o desenho de uma correção feita na lousa ("Ler como 4") como exemplo do símbolo escolhido.
    /// Cada símbolo mantém só as <see cref="MaxCorrectionsPerShape"/> correções mais recentes; os
    /// exemplos ensinados de propósito nunca saem por causa disso.
    /// </summary>
    public HandwritingProfile AddCorrection(string shapeClass, IEnumerable<IEnumerable<InkPoint>> strokes)
    {
        ArgumentNullException.ThrowIfNull(shapeClass);
        ArgumentNullException.ThrowIfNull(strokes);
        PersonalSample sample = PersonalSample.Create(shapeClass, strokes, SampleSource.Correction);
        HashSet<Guid> dropped =
        [
            .. Samples.Where(s => s.ShapeClass == shapeClass && s.Source == SampleSource.Correction)
                .OrderByDescending(s => s.CreatedAt)
                .Skip(MaxCorrectionsPerShape - 1)
                .Select(s => s.Id),
        ];
        return this with { Samples = [.. Samples.Where(s => !dropped.Contains(s.Id)), sample] };
    }

    /// <summary>Reconhecedor com os exemplos padrão mais os pessoais (que têm preferência).</summary>
    public ShapeRecognizer CreateRecognizer(IEnumerable<ShapeTemplate> defaults) =>
        new([.. defaults, .. Samples.Select(s => s.ToTemplate())]);
}
