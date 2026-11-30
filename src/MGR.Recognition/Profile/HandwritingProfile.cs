using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Profile;

/// <summary>Um exemplo de como a pessoa desenha uma forma.</summary>
public sealed record PersonalSample(
    Guid Id,
    string ShapeClass,
    ImmutableArray<ImmutableArray<InkPoint>> Strokes,
    DateTimeOffset CreatedAt)
{
    public static PersonalSample Create(string shapeClass, IEnumerable<IEnumerable<InkPoint>> strokes) =>
        new(Guid.NewGuid(), shapeClass, [.. strokes.Select(s => s.ToImmutableArray())], DateTimeOffset.Now);

    public ShapeTemplate ToTemplate() =>
        new(ShapeClass, [.. Strokes.Select(s => (IReadOnlyList<InkPoint>)s)], TemplateSource.Personal);
}

/// <summary>
/// Perfil de caligrafia: os exemplos pessoais da pessoa. Fica no computador, separado das lousas.
/// É imutável; cada alteração devolve um novo perfil.
/// </summary>
public sealed record HandwritingProfile(ImmutableArray<PersonalSample> Samples)
{
    public static HandwritingProfile Empty { get; } = new([]);

    public int CountFor(string shapeClass) => Samples.Count(s => s.ShapeClass == shapeClass);

    public IEnumerable<PersonalSample> SamplesFor(string shapeClass) => Samples.Where(s => s.ShapeClass == shapeClass);

    public HandwritingProfile Add(PersonalSample sample) => this with { Samples = Samples.Add(sample) };

    public HandwritingProfile Remove(Guid sampleId) => this with { Samples = [.. Samples.Where(s => s.Id != sampleId)] };

    /// <summary>Reconhecedor com os exemplos padrão mais os pessoais (que têm preferência).</summary>
    public ShapeRecognizer CreateRecognizer(IEnumerable<ShapeTemplate> defaults) =>
        new([.. defaults, .. Samples.Select(s => s.ToTemplate())]);
}
