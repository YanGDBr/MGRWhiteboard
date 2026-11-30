using System.Collections.Immutable;

using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.Core.Expressions;

/// <summary>
/// Uma expressão convertida na lousa. Os traços de origem continuam no documento:
/// a lousa os esconde e desenha a notação no lugar, e restaurar o manuscrito é só remover a expressão.
/// </summary>
public sealed class ConvertedExpression
{
    public ConvertedExpression(MathNode root, Bounds inkBounds)
        : this(Guid.NewGuid(), root, inkBounds)
    {
    }

    /// <summary>Recria uma expressão salva, com o identificador original.</summary>
    internal ConvertedExpression(Guid id, MathNode root, Bounds inkBounds)
    {
        ArgumentNullException.ThrowIfNull(root);
        Id = id;
        Root = root;
        InkBounds = inkBounds;
        Strokes = [.. root.SourceStrokes()];
        if (Strokes.IsEmpty)
        {
            throw new ArgumentException("A expressão precisa vir de pelo menos um traço.", nameof(root));
        }
    }

    public Guid Id { get; }

    public MathNode Root { get; }

    /// <summary>Área ocupada pelos traços de origem.</summary>
    public Bounds InkBounds { get; }

    public ImmutableHashSet<StrokeId> Strokes { get; }

    public override string ToString() => MathText.Format(Root);
}
