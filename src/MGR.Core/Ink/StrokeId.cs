namespace MGR.Core.Ink;

/// <summary>Identificador estável de um traço, preservado ao salvar e reabrir a lousa.</summary>
public readonly record struct StrokeId(Guid Value)
{
    public static StrokeId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("N")[..8];
}
