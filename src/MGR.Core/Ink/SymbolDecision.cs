using System.Collections.Immutable;

namespace MGR.Core.Ink;

/// <summary>O que a pessoa decidiu manualmente sobre um conjunto de traços.</summary>
public enum SymbolDecisionKind
{
    /// <summary>Estes traços formam um único símbolo; a leitura continua automática.</summary>
    Group,

    /// <summary>Estes traços formam um único símbolo com a leitura escolhida pela pessoa.</summary>
    Label,

    /// <summary>Estes traços devem permanecer como manuscrito.</summary>
    KeepInk,
}

/// <summary>
/// Correção manual de agrupamento ou de leitura. Prevalece sobre o reconhecimento automático
/// quando a região é analisada de novo. É imutável: corrigir de novo gera outra decisão.
/// </summary>
public sealed class SymbolDecision
{
    public SymbolDecision(IEnumerable<StrokeId> strokeIds, SymbolDecisionKind kind, string? label = null)
        : this(Guid.NewGuid(), strokeIds, kind, label)
    {
    }

    /// <summary>Recria uma decisão salva, com o identificador original.</summary>
    internal SymbolDecision(Guid id, IEnumerable<StrokeId> strokeIds, SymbolDecisionKind kind, string? label)
    {
        ArgumentNullException.ThrowIfNull(strokeIds);
        StrokeIds = [.. strokeIds];
        if (StrokeIds.IsEmpty)
        {
            throw new ArgumentException("Uma decisão precisa de pelo menos um traço.", nameof(strokeIds));
        }

        if (kind == SymbolDecisionKind.Label && string.IsNullOrEmpty(label))
        {
            throw new ArgumentException("Uma decisão de leitura precisa do símbolo escolhido.", nameof(label));
        }

        Id = id;
        Kind = kind;
        Label = kind == SymbolDecisionKind.Label ? label : null;
    }

    public Guid Id { get; }

    public ImmutableHashSet<StrokeId> StrokeIds { get; }

    public SymbolDecisionKind Kind { get; }

    /// <summary>Significado escolhido (ex.: "x", "×"); só em <see cref="SymbolDecisionKind.Label"/>.</summary>
    public string? Label { get; }
}
