namespace MGR.Core.Ink;

/// <summary>Ferramenta que criou o traço. Só traços de fórmula passam pelo reconhecimento.</summary>
public enum StrokeKind
{
    /// <summary>Caneta livre: o traço nunca é convertido.</summary>
    Free,

    /// <summary>Caneta de fórmula: o traço pode virar parte de uma expressão.</summary>
    Formula,
}
