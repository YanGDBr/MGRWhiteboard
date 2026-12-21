using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

using Avalonia.Input;

using MGR.App.Board;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.SecondOpinion;
using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App.Settings;

/// <summary>Efeito visual após converter uma fórmula.</summary>
public enum ConversionAnimation { Writing, Fade, None }

public enum MathNotation { Automatic, Brazilian, International, DecimalComma }

/// <summary>Tema da interface.</summary>
public enum ThemeMode
{
    /// <summary>Segue o tema claro ou escuro do Windows.</summary>
    System,
    Light,
    Dark,
}

/// <summary>Quando a escrita é convertida.</summary>
public enum ConversionMode
{
    /// <summary>Converte na hora; só rabiscos e leituras muito duvidosas ficam manuscritos.</summary>
    Direct,

    /// <summary>Converte só quando o reconhecimento está seguro; o resto vira sugestão.</summary>
    AskWhenUnsure,
}

/// <summary>Tamanho dos painéis flutuantes (menu, barra de ferramentas, zoom, avisos).</summary>
public enum HudSize
{
    Small,
    Medium,
    Large,
    ExtraLarge,
}

/// <summary>Preferências da pessoa, guardadas no computador (separadas das lousas e do perfil de caligrafia).</summary>
public sealed record AppSettings
{
    public static AppSettings Default { get; } = new();

    public ConversionAnimation Animation { get; init; } = ConversionAnimation.Writing;

    public WheelSpeed AnimationSpeed { get; init; } = WheelSpeed.Normal;

    public string Language { get; init; } = "auto";

    public MathNotation Notation { get; init; }

    public int TutorialStep { get; init; }

    public bool SkipHandwritingReminder { get; init; }

    public ThemeMode Theme { get; init; } = ThemeMode.System;

    public ConversionMode Conversion { get; init; } = ConversionMode.Direct;

    public bool MarkDoubtfulSymbols { get; init; } = true;

    /// <summary>A explicação do sublinhado de dúvida já foi mostrada uma vez.</summary>
    public bool DoubtHintShown { get; init; }

    /// <summary>A biblioteca de lousas (barra lateral) está aberta.</summary>
    public bool LibraryOpen { get; init; } = true;

    /// <summary>
    /// Segunda opinião: dois modelos de outros autores leem cada fórmula também; quando concordam entre si e discordam do
    /// app, a leitura deles é usada (marcada como dúvida se o classificador discordar). Só vale se os modelos estiverem
    /// na pasta do app.
    /// </summary>
    public bool UseSecondOpinion { get; init; } = true;

    /// <summary>
    /// Motor principal do reconhecimento: o app ou um modelo externo que lê a fórmula inteira (a leitura dele vale quando
    /// o app consegue alinhá-la aos traços; senão fica a do app). Sem o modelo na pasta, vale o app.
    /// </summary>
    public RecognitionEngine Engine { get; init; } = RecognitionEngine.Combined;

    /// <summary>Revisão experimental das divergências (R40). Ligada por padrão desde 20/12/2026.</summary>
    public bool ExperimentalRecognition { get; init; } = true;

    /// <summary>
    /// Versão dos padrões com que o arquivo foi gravado. Quando os padrões mudam de propósito (o motor combinado em
    /// 20/12/2026), um arquivo mais antigo é atualizado uma vez; depois vale o que a pessoa escolher.
    /// </summary>
    public int DefaultsVersion { get; init; } = CurrentDefaults;

    /// <summary>Versão atual dos padrões (1: motor combinado e experimental; 2: V para Selecionar, Y para Física).</summary>
    public const int CurrentDefaults = 2;

    /// <summary>Tempo parado até converter a escrita, em segundos.</summary>
    public double ConvertAfterSeconds { get; init; } = 1.5;

    /// <summary>Como a notação convertida aparece: escrita à mão caprichada (padrão) ou tipográfica.</summary>
    public TranscriptionStyle Transcription { get; init; } = TranscriptionStyle.Handwriting;

    /// <summary>Caneta da escrita à mão: caprichada (padrão), fina, marcador ou corrida.</summary>
    public HandwritingPen HandwritingPen { get; init; } = HandwritingPen.Neat;

    /// <summary>Fonte manuscrita da escrita à mão (nenhuma: só os traçados do app).</summary>
    public HandwritingFont HandwritingFont { get; init; } = HandwritingFont.None;

    /// <summary>Fonte da notação tipográfica.</summary>
    public TypesetFont TypesetFont { get; init; } = TypesetFont.Stix;

    /// <summary>Aparência completa da transcrição, montada das preferências acima.</summary>
    [JsonIgnore]
    public TranscriptionLook Look => new(Transcription, HandwritingPen, TypesetFont, new LetterStyle(LetterStyle), HandwritingFont, InterfaceLanguage.NotationFor(this));

    /// <summary>Como as letras (variáveis) aparecem na notação tipográfica.</summary>
    public GlyphStyle LetterStyle { get; init; } = GlyphStyle.Italic;

    /// <summary>Desenho de fundo da lousa.</summary>
    public BoardBackground Background { get; init; } = BoardBackground.Dots;

    /// <summary>O que a roda do mouse faz: rolar a lousa (Ctrl + roda dá zoom) ou zoom.</summary>
    public WheelAction WheelAction { get; init; } = WheelAction.Scroll;

    /// <summary>Tecla de cada ferramenta (<see cref="Key.None"/>: sem atalho).</summary>
    public ImmutableDictionary<BoardTool, Key> ToolKeys { get; init; } = ToolShortcuts.Default;

    /// <summary>Estilo de desenho do traço à mão (só aparência).</summary>
    public MGR.Rendering.Ink.InkLook InkLook { get; init; } = MGR.Rendering.Ink.InkLook.Smooth;

    /// <summary>Estabilizador do traço, de 0 a 0,9.</summary>
    public double Stabilizer { get; init; } = 0.5;

    /// <summary>Registra a pressão real nos novos traços da caneta digital.</summary>
    public bool PenPressure { get; init; } = true;

    /// <summary>Ignora os dedos e a palma apenas nas áreas de escrita.</summary>
    public bool IgnoreTouch { get; init; }

    /// <summary>Técnica da curva que liga os pontos do traço (automática: a de cada tinta).</summary>
    public MGR.Rendering.Ink.InkCurve InkCurve { get; init; } = MGR.Rendering.Ink.InkCurve.Automatic;

    /// <summary>Converter sozinho depois do tempo parado (desligado: só com Enter ou o botão Converter).</summary>
    public bool AutoConvert { get; init; } = true;

    /// <summary>Encaixar nas guias e na grade ao mover e ao desenhar formas.</summary>
    public bool SnapToGuides { get; init; } = true;

    public PaperColor Paper { get; init; } = PaperColor.Theme;

    public PatternSize PatternSize { get; init; } = PatternSize.Medium;

    public WheelSpeed WheelSpeed { get; init; } = WheelSpeed.Normal;

    /// <summary>Tamanho dos vetores, moléculas e circuitos novos.</summary>
    public DiagramSize DiagramSize { get; init; } = DiagramSize.Medium;

    /// <summary>Tamanho dos painéis flutuantes.</summary>
    public HudSize HudSize { get; init; } = HudSize.Medium;

    /// <summary>Ao abrir o app, reabrir a última lousa usada.</summary>
    public bool ReopenLastBoard { get; init; } = true;

    /// <summary>Cor do marca-texto (com transparência).</summary>
    public uint HighlighterColor { get; init; } = HighlighterDefaults.Color;

    /// <summary>Espessura do marca-texto.</summary>
    public double HighlighterWidth { get; init; } = HighlighterDefaults.Width;

    /// <summary>O que a borracha apaga de um traço: o traço inteiro ou só o pedaço por onde passa.</summary>
    public EraserMode EraserMode { get; init; } = EraserMode.Stroke;

    /// <summary>Raio da borracha, em pixels da tela.</summary>
    public double EraserSize { get; init; } = EraserDefaults.Size;

    /// <summary>Sólido que a ferramenta Sólidos 3D desenha.</summary>
    public MGR.Core.Items.SolidKind SolidKind { get; init; } = MGR.Core.Items.SolidKind.Cube;

    /// <summary>Forma que a ferramenta Formas desenha (o desenho livre é reconhecido).</summary>
    public MGR.Core.Items.ShapePreset ShapePreset { get; init; } = MGR.Core.Items.ShapePreset.Freehand;

    /// <summary>Preenchimento das formas e sólidos novos.</summary>
    public MGR.Core.Items.FillStyle ShapeFill { get; init; } = MGR.Core.Items.FillStyle.None;

    /// <summary>
    /// Modo de contexto: a matéria para a qual a leitura da escrita pende, em qualquer lousa, até ser trocada.
    /// </summary>
    public MGR.Core.Expressions.Subject Subject { get; init; } = MGR.Core.Expressions.Subject.General;

    /// <summary>Usar os exemplos de "Minha caligrafia" no reconhecimento.</summary>
    public bool UsePersonalProfile { get; init; } = true;

    /// <summary>Guardar cada correção de leitura como exemplo pessoal.</summary>
    public bool LearnFromCorrections { get; init; } = true;

    public uint PenColor { get; init; } = StrokeStyle.Default.ColorArgb;

    /// <summary>Últimas cores personalizadas usadas, a mais recente primeiro.</summary>
    public ImmutableArray<uint> RecentColors { get; init; } = ImmutableArray<uint>.Empty;

    public double PenWidth { get; init; } = StrokeStyle.Default.Width;

    /// <summary>Limites do reconhecimento para o modo de conversão escolhido.</summary>
    [JsonIgnore]
    public RecognitionOptions RecognitionOptions => (Conversion == ConversionMode.Direct
        ? RecognitionOptions.Default
        : RecognitionOptions.Default with { MinProbability = 0.9, MinProbabilityMargin = 0.3 }) with
        { Subject = Subject, Experimental = ExperimentalRecognition, UseNearbyCorrections = UsePersonalProfile };

    /// <summary>Valores fora da faixa (arquivo editado à mão) voltam ao padrão.</summary>
    public AppSettings Sanitized() => this with
    {
        ConvertAfterSeconds = double.IsFinite(ConvertAfterSeconds) ? Math.Clamp(ConvertAfterSeconds, 0.3, 10) : Default.ConvertAfterSeconds,
        PenWidth = double.IsFinite(PenWidth) && PenWidth is > 0 and <= 20 ? PenWidth : Default.PenWidth,
        Animation = Enum.IsDefined(Animation) ? Animation : Default.Animation,
        AnimationSpeed = Enum.IsDefined(AnimationSpeed) ? AnimationSpeed : Default.AnimationSpeed,
        Language = InterfaceLanguage.Codes.Contains(Language) ? Language : "auto",
        Notation = Enum.IsDefined(Notation) ? Notation : Default.Notation,
        TutorialStep = Math.Clamp(TutorialStep, 0, 10),
        Theme = Enum.IsDefined(Theme) ? Theme : Default.Theme,
        Conversion = Enum.IsDefined(Conversion) ? Conversion : Default.Conversion,
        Subject = Enum.IsDefined(Subject) ? Subject : Default.Subject,
        Engine = Enum.IsDefined(Engine) ? Engine : Default.Engine,
        LetterStyle = Enum.IsDefined(LetterStyle) ? LetterStyle : Default.LetterStyle,
        Transcription = Enum.IsDefined(Transcription) ? Transcription : Default.Transcription,
        HandwritingPen = Enum.IsDefined(HandwritingPen) ? HandwritingPen : Default.HandwritingPen,
        HandwritingFont = Enum.IsDefined(HandwritingFont) ? HandwritingFont : Default.HandwritingFont,
        TypesetFont = Enum.IsDefined(TypesetFont) ? TypesetFont : Default.TypesetFont,
        Background = Enum.IsDefined(Background) ? Background : Default.Background,
        WheelAction = Enum.IsDefined(WheelAction) ? WheelAction : Default.WheelAction,
        InkLook = Enum.IsDefined(InkLook) ? InkLook : Default.InkLook,
        Stabilizer = double.IsFinite(Stabilizer) ? Math.Clamp(Stabilizer, 0, 0.9) : Default.Stabilizer,
        InkCurve = Enum.IsDefined(InkCurve) ? InkCurve : Default.InkCurve,
        Paper = Enum.IsDefined(Paper) ? Paper : Default.Paper,
        PatternSize = Enum.IsDefined(PatternSize) ? PatternSize : Default.PatternSize,
        WheelSpeed = Enum.IsDefined(WheelSpeed) ? WheelSpeed : Default.WheelSpeed,
        HudSize = Enum.IsDefined(HudSize) ? HudSize : Default.HudSize,
        EraserMode = Enum.IsDefined(EraserMode) ? EraserMode : Default.EraserMode,
        SolidKind = Enum.IsDefined(SolidKind) ? SolidKind : Default.SolidKind,
        // Vetor, ângulo e plano inclinado foram para a ferramenta Física.
        ShapePreset = Enum.IsDefined(ShapePreset) && !MainWindow.IsPhysicsPreset(ShapePreset) ? ShapePreset : Default.ShapePreset,
        DiagramSize = Enum.IsDefined(DiagramSize) ? DiagramSize : Default.DiagramSize,
        ShapeFill = Enum.IsDefined(ShapeFill) ? ShapeFill : Default.ShapeFill,
        EraserSize = double.IsFinite(EraserSize) && EraserSize is >= 2 and <= 60 ? EraserSize : Default.EraserSize,
        ToolKeys = ToolShortcuts.Sanitize(ToolKeys),

        // Vazio vira sempre a mesma instância, para duas preferências iguais serem iguais.
        RecentColors = RecentColors.IsDefaultOrEmpty ? ImmutableArray<uint>.Empty : [.. RecentColors.Take(8).Select(c => c | 0xFF000000)],
        HighlighterWidth = double.IsFinite(HighlighterWidth) && HighlighterWidth is >= 4 and <= 60 ? HighlighterWidth : Default.HighlighterWidth,
    };
}

/// <summary>Lê e grava as preferências em JSON, de forma atômica (temporário + substituição).</summary>
public static class AppSettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Local padrão: %AppData%\MGRWhiteboard\settings.json.</summary>
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MGRWhiteboard", "settings.json");

    /// <summary>Preferências salvas; o padrão se o arquivo não existe ou não pode ser lido.</summary>
    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return AppSettings.Default;
            }

            string json = File.ReadAllText(path);
            AppSettings settings = (JsonSerializer.Deserialize<AppSettings>(json, Options) ?? AppSettings.Default).Sanitized();
            return Migrated(settings, StoredDefaults(json));
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            // Preferências ilegíveis não podem impedir o uso da lousa.
            return AppSettings.Default;
        }
    }

    /// <summary>Versão dos padrões gravada no arquivo; 0 se o arquivo é de antes dela existir.</summary>
    private static int StoredDefaults(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("defaultsVersion", out JsonElement version) && version.TryGetInt32(out int value)
            ? value
            : 0;
    }

    /// <summary>Atualiza uma vez os padrões que mudaram desde a versão gravada.</summary>
    private static AppSettings Migrated(AppSettings settings, int stored)
    {
        if (stored < 1)
        {
            settings = settings with { Engine = RecognitionEngine.Combined, ExperimentalRecognition = true };
        }

        // A tecla V passou da Física para a ferramenta Selecionar, que é nova.
        if (stored < 2 && settings.ToolKeys.GetValueOrDefault(BoardTool.Physics) == Key.V
            && settings.ToolKeys.GetValueOrDefault(BoardTool.Select) == Key.None)
        {
            bool yFree = !settings.ToolKeys.ContainsValue(Key.Y);
            settings = settings with
            {
                ToolKeys = settings.ToolKeys.SetItem(BoardTool.Physics, yFree ? Key.Y : Key.None).SetItem(BoardTool.Select, Key.V),
            };
        }

        return settings with { DefaultsVersion = AppSettings.CurrentDefaults };
    }

    public static void Save(AppSettings settings, string path)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
