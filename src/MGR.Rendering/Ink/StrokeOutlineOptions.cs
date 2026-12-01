namespace MGR.Rendering.Ink;

/// <summary>Parâmetros de geração do contorno nas coordenadas da lousa.</summary>
public sealed record StrokeOutlineOptions
{
    /// <summary>Diâmetro base do traço.</summary>
    public double Size { get; init; } = 2.5;

    /// <summary>Influência da pressão no diâmetro. Zero mantém a largura constante.</summary>
    public double Thinning { get; init; } = 0.15;

    /// <summary>Controla a distância mínima entre pontos consecutivos de cada lado do contorno.</summary>
    public double Smoothing { get; init; } = 0.5;

    /// <summary>Intensidade da suavização da trajetória, de zero a um.</summary>
    public double Streamline { get; init; } = 0.5;

    /// <summary>Simula a pressão a partir da distância entre amostras da trajetória.</summary>
    public bool SimulatePressure { get; init; } = true;

    /// <summary>Comprimento do afinamento no início do traço. Zero desativa o afinamento.</summary>
    public double TaperStart { get; init; }

    /// <summary>Comprimento do afinamento no fim do traço. Zero desativa o afinamento.</summary>
    public double TaperEnd { get; init; }

    /// <summary>Arredonda a ponta inicial quando ela não é afinada.</summary>
    public bool CapStart { get; init; } = true;

    /// <summary>Arredonda a ponta final quando ela não é afinada.</summary>
    public bool CapEnd { get; init; } = true;

    /// <summary>Indica que o traço terminou e deve alcançar o último ponto capturado.</summary>
    public bool Last { get; init; } = true;
}