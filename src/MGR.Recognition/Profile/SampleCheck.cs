using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Profile;

/// <summary>Resultado da conferência de um exemplo novo antes de salvá-lo.</summary>
/// <param name="RecognizedAs">
/// Como o reconhecedor atual leria o desenho: classe de forma no $Q ("plus"), significado no modelo neural ("+").
/// </param>
/// <param name="ConflictsWith">Outra forma parecida demais com o desenho (ou null se não há conflito).</param>
/// <param name="Candidates">Leituras do reconhecedor atual, para mostrar na prévia.</param>
public sealed record SampleCheckResult(string? RecognizedAs, string? ConflictsWith, ImmutableArray<ShapeCandidate> Candidates);

/// <summary>
/// Detector de conflitos de "Minha caligrafia": avisa quando o desenho que a pessoa quer ensinar
/// como uma forma fica parecido demais com outra (o "x" dela lembrando o "+" dela, por exemplo).
/// </summary>
public static class SampleCheck
{
    public static SampleCheckResult Check(
        ISymbolClassifier recognizer,
        string intendedShape,
        IReadOnlyList<IReadOnlyList<InkPoint>> strokes,
        RecognitionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(recognizer);
        options ??= RecognitionOptions.Default;
        ImmutableArray<ShapeCandidate> candidates = recognizer.ClassifyBatch([strokes])[0];
        ShapeCandidate[] readings = [.. candidates.Where(c => !c.IsJunk)];
        if (readings.Length == 0 || candidates[0].IsJunk)
        {
            // Rabisco (lixo em primeiro lugar): nada seria reconhecido; as leituras ficam em Candidates.
            return new SampleCheckResult(null, null, candidates);
        }

        if (readings[0].HasProbability)
        {
            // Modelo neural: conflito quando outro símbolo fica a menos da folga exigida para converter.
            string label = NeuralShapeClassifier.LabelOf(intendedShape);
            double probability = readings.FirstOrDefault(c => c.ShapeClass == label).Probability;
            // A mesma letra em outra caixa ("V" ensinado, "v" do modelo) não é conflito: a caixa vem do tamanho.
            string? conflict = readings
                .Where(c => !string.Equals(c.ShapeClass, label, StringComparison.OrdinalIgnoreCase)
                    && c.Probability >= probability - options.ProfileConflictMargin)
                .Select(c => c.ShapeClass)
                .FirstOrDefault();
            return new SampleCheckResult(readings[0].ShapeClass, conflict, candidates);
        }

        double intended = candidates.FirstOrDefault(c => c.ShapeClass == intendedShape).Distance;
        bool intendedFound = candidates.Any(c => c.ShapeClass == intendedShape);

        // Conflito: uma forma diferente está tão perto quanto (ou mais que) a pretendida,
        // dentro da margem que o reconhecimento exige para converter sem perguntar.
        ShapeCandidate? rival = candidates
            .Where(c => c.ShapeClass != intendedShape)
            .Cast<ShapeCandidate?>()
            .FirstOrDefault(c => !intendedFound || c!.Value.Distance * options.MinMargin <= intended);

        return new SampleCheckResult(candidates[0].ShapeClass, rival?.ShapeClass, candidates);
    }
}
