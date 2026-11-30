using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Layout;

/// <summary>Um grupo de traços tratado como um símbolo, com as leituras possíveis da forma.</summary>
public sealed class SymbolHypothesis
{
    public SymbolHypothesis(ImmutableArray<Stroke> strokes, ImmutableArray<ShapeCandidate> candidates, string? forcedLabel = null)
    {
        if (strokes.IsDefaultOrEmpty)
        {
            throw new ArgumentException("Um símbolo precisa de pelo menos um traço.", nameof(strokes));
        }

        Strokes = strokes;
        Candidates = candidates.IsDefault ? [] : candidates;
        ForcedLabel = forcedLabel;
        Bounds = strokes.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
    }

    public ImmutableArray<Stroke> Strokes { get; }

    public ImmutableArray<ShapeCandidate> Candidates { get; }

    /// <summary>Leitura escolhida manualmente pela pessoa, que prevalece sobre os candidatos.</summary>
    public string? ForcedLabel { get; }

    public Bounds Bounds { get; }

    public string? BestShape => Candidates.IsEmpty ? null : Candidates[0].ShapeClass;

    public double BestDistance => Candidates.IsEmpty ? double.PositiveInfinity : Candidates[0].Distance;

    /// <summary>Distância do segundo candidato dividida pela do primeiro; infinita se só há um.</summary>
    /// <remarks>Empate perfeito (duas classes com distância zero) vale 1: é ambíguo, não confiável.</remarks>
    public double Margin =>
        Candidates.Length < 2 ? double.PositiveInfinity
        : Candidates[0].Distance <= 0 ? (Candidates[1].Distance <= 0 ? 1 : double.PositiveInfinity)
        : Candidates[1].Distance / Candidates[0].Distance;

    public ImmutableArray<StrokeId> StrokeIds => [.. Strokes.Select(s => s.Id)];

    /// <summary>Se a leitura pode ser convertida sem perguntar à pessoa.</summary>
    public bool IsConfident(RecognitionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ForcedLabel is not null
            || (BestDistance <= options.AcceptDistance && Margin >= options.MinMargin);
    }

    public override string ToString() => $"{ForcedLabel ?? BestShape ?? "?"} ({Strokes.Length} traços, d={BestDistance:F4})";
}
