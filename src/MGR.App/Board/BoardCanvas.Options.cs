using Avalonia.Media;

using MGR.Core.Items;
using MGR.Rendering.Ink;

namespace MGR.App.Board;

/// <summary>Cor do papel da lousa.</summary>
public enum PaperColor
{
    /// <summary>A do tema (quase branco no claro, quase preto no escuro).</summary>
    Theme,

    /// <summary>Creme, como papel de caderno (no tema escuro, um marrom bem escuro).</summary>
    Cream,
}

/// <summary>Tamanho dos pontos, quadrados e linhas do fundo (e do passo da grade no encaixe).</summary>
public enum PatternSize
{
    Small,
    Medium,
    Large,
}

/// <summary>Quanto a roda do mouse anda (ou dá zoom) a cada dente.</summary>
public enum WheelSpeed
{
    Slow,
    Normal,
    Fast,
}

/// <summary>Tamanho dos desenhos de física, química e circuitos.</summary>
public enum DiagramSize
{
    Small,
    Medium,
    Large,
    ExtraLarge,
}

/// <summary>O que a ferramenta Física desenha.</summary>
public enum PhysicsChoice
{
    Vector,
    Angle,
    InclinedPlane,
}

/// <summary>Preferências de desenho e de navegação da lousa (traço, papel, fundo, roda e encaixe).</summary>
public sealed partial class BoardCanvas
{
    private InkLook _inkLook = InkLook.Smooth;
    private double _stabilizer = 0.5;
    private InkCurve _inkCurve = InkCurve.Automatic;
    private PaperColor _paper = PaperColor.Theme;
    private PatternSize _patternSize = PatternSize.Medium;

    /// <summary>Estilo de desenho dos traços à mão (só a aparência; os pontos guardados não mudam).</summary>
    public InkLook InkLook
    {
        get => _inkLook;
        set
        {
            if (_inkLook != value)
            {
                _inkLook = value;
                _geometryCache.Clear();
                InvalidateVisual();
            }
        }
    }

    /// <summary>Técnica da curva que liga os pontos do traço (só a aparência).</summary>
    public InkCurve InkCurve
    {
        get => _inkCurve;
        set
        {
            if (_inkCurve != value)
            {
                _inkCurve = value;
                _geometryCache.Clear();
                InvalidateVisual();
            }
        }
    }

    /// <summary>Estabilizador do traço, de 0 (nenhum) a 0,95.</summary>
    public double Stabilizer
    {
        get => _stabilizer;
        set
        {
            double clamped = Math.Clamp(value, 0, 0.95);
            if (Math.Abs(_stabilizer - clamped) > 1e-9)
            {
                _stabilizer = clamped;
                _geometryCache.Clear();
                InvalidateVisual();
            }
        }
    }

    public PaperColor Paper
    {
        get => _paper;
        set
        {
            _paper = value;
            InvalidateVisual();
        }
    }

    public PatternSize PatternSize
    {
        get => _patternSize;
        set
        {
            _patternSize = value;
            _pattern = null;
            InvalidateVisual();
        }
    }

    /// <summary>Multiplica o espaçamento do fundo: pequeno, médio ou grande.</summary>
    internal double PatternScale => _patternSize switch
    {
        PatternSize.Small => 0.75,
        PatternSize.Large => 1.5,
        _ => 1,
    };

    public WheelSpeed WheelSpeed { get; set; } = WheelSpeed.Normal;

    private double WheelFactor => WheelSpeed switch
    {
        WheelSpeed.Slow => 0.5,
        WheelSpeed.Fast => 2,
        _ => 1,
    };

    /// <summary>Tamanho dos vetores, ângulos, moléculas e circuitos novos.</summary>
    public DiagramSize DiagramSize { get; set; } = DiagramSize.Medium;

    /// <summary>Fator do tamanho: P 0,7; M 1; G 1,4; GG 1,9.</summary>
    internal static double FactorOf(DiagramSize size) => size switch
    {
        DiagramSize.Small => 0.7,
        DiagramSize.Large => 1.4,
        DiagramSize.ExtraLarge => 1.9,
        _ => 1,
    };

    internal double DiagramFactor => FactorOf(DiagramSize);

    /// <summary>O que a ferramenta Física desenha.</summary>
    public PhysicsChoice PhysicsChoice { get; set; } = PhysicsChoice.Vector;

    /// <summary>A forma que a colocação usa agora: a escolhida em Formas ou a de Física.</summary>
    internal ShapePreset ActivePreset => Tool != BoardTool.Physics ? ShapePreset : PhysicsChoice switch
    {
        PhysicsChoice.Angle => ShapePreset.Angle,
        PhysicsChoice.InclinedPlane => ShapePreset.InclinedPlane,
        _ => ShapePreset.Vector,
    };

    /// <summary>Encaixar nas guias e na grade ao mover e ao desenhar formas.</summary>
    public bool SnapToGuides { get; set; } = true;

    /// <summary>Cor do papel creme, nos dois temas.</summary>
    private Color? PaperOverride => _paper == PaperColor.Cream
        ? (IsDark ? Color.FromRgb(0x20, 0x1D, 0x18) : Color.FromRgb(0xFB, 0xF6, 0xE8))
        : null;
}
