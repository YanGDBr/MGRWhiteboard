using System.Globalization;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

using MGR.Core.Geometry;

using SymbolBounds = MGR.Core.Geometry.Bounds;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.App;

/// <summary>
/// Modo foco de "Minha caligrafia" (U6): pede os símbolos essenciais um por vez, três exemplos de cada, e salva
/// cada exemplo sozinho quando a pessoa para de desenhar. Continua de onde parou: o primeiro passo mostrado é o
/// primeiro que ainda não tem os exemplos. Cada exemplo é gravado na hora pelo painel que abriu o modo foco.
/// </summary>
public partial class FocusTeachPanel : UserControl
{
    private readonly Action<HandwritingProfile> _save;
    private readonly Func<ISymbolClassifier> _recognizer;
    private readonly HashSet<int> _skipped = [];
    private readonly Stack<(int Step, HandwritingProfile Before, HandwritingProfile After)> _saved = new();
    private readonly DispatcherTimer _timer;
    private HandwritingProfile _profile;
    private int _step;

    // Necessário para o designer visual do Avalonia.
    public FocusTeachPanel()
        : this(HandwritingProfile.Empty, _ => { }, () => HandwritingProfile.Empty.CreateRecognizer([]))
    {
    }

    public FocusTeachPanel(HandwritingProfile profile, Action<HandwritingProfile> save, Func<ISymbolClassifier> recognizer)
    {
        InitializeComponent();
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _save = save ?? throw new ArgumentNullException(nameof(save));
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.9) };
        _timer.Tick += (_, _) => CommitNow();

        StepBar.Maximum = EssentialSymbols.All.Count;
        Pad.StrokesChanged += (_, _) =>
        {
            // Cada traço terminado reinicia a espera; o exemplo é salvo quando a pessoa para de desenhar.
            _timer.Stop();
            if (!Pad.IsEmpty)
            {
                _timer.Start();
            }
        };
        RedoButton.Click += (_, _) => Redo();
        SkipButton.Click += (_, _) => Skip();
        PauseButton.Click += (_, _) => Close();
        BackButton.Click += (_, _) => BackToBoardRequested?.Invoke(this, EventArgs.Empty);
        MoreButton.Click += (_, _) => MoreSymbolsRequested?.Invoke(this, EventArgs.Empty);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                Redo();
                e.Handled = true;
            }
        };

        _step = NextStep(0);
        Show();
    }

    /// <summary>Fechou (Pausar ou Esc): o que já foi feito está salvo.</summary>
    public event EventHandler? Closed;

    /// <summary>A pessoa terminou e quer ensinar outros símbolos no painel.</summary>
    public event EventHandler? MoreSymbolsRequested;

    /// <summary>A pessoa terminou e quer voltar à lousa.</summary>
    public event EventHandler? BackToBoardRequested;

    /// <summary>Passo mostrado (índice em <see cref="EssentialSymbols.Steps"/>), ou -1 no resumo final.</summary>
    internal int CurrentStep => _step;

    /// <summary>Tempo parado depois do último traço até salvar o exemplo.</summary>
    internal TimeSpan PauseBeforeSaving
    {
        get => _timer.Interval;
        set => _timer.Interval = value;
    }

    public void Close()
    {
        _timer.Stop();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Salva o desenho da área como exemplo do passo atual (o que o relógio faz quando a pessoa para).</summary>
    internal void CommitNow()
    {
        _timer.Stop();
        if (Pad.IsEmpty || _step < 0)
        {
            return;
        }

        string[] symbols = EssentialSymbols.Steps[_step];
        HandwritingProfile before = _profile;
        HandwritingProfile after;
        string? warning = null;
        if (symbols.Length == 2)
        {
            if (SplitPair(Pad.Strokes) is not { } pair)
            {
                StatusText.Text = Text("Focus.PairApart");
                return;
            }

            // A minúscula medida pela maiúscula ao lado: ensina a régua de tamanho da pessoa (R18 e R19).
            double ratio = Math.Clamp(pair.Lower.Height / Math.Max(pair.Upper.Height, 1e-9), 0.1, 2);
            after = before.Add(PersonalSample.Create(symbols[0], pair.LowerStrokes))
                .Add(PersonalSample.Create(symbols[1], pair.UpperStrokes))
                .AddCase(symbols[0][0], upper: false, ratio)
                .AddCase(symbols[1][0], upper: true, 1);
        }
        else
        {
            string? read = SampleCheck.Check(_recognizer(), symbols[0], Pad.Strokes).RecognizedAs;
            if (read is not null && read != symbols[0] && !CaseSizes.IsCaseOnly(symbols[0], read))
            {
                warning = Format("Focus.LooksLike", Short(read));
            }

            after = before.Add(PersonalSample.Create(symbols[0], Pad.Strokes));
        }

        _saved.Push((_step, before, after));
        Apply(after);
        Pad.Clear();
        if (symbols.All(IsTaught))
        {
            _step = NextStep(_step + 1);
        }

        Show();
        StatusText.Text = warning ?? Text("Focus.Saved");
    }

    /// <summary>Limpa o desenho em andamento; sem desenho, apaga o último exemplo salvo e volta a pedi-lo.</summary>
    internal void Redo()
    {
        _timer.Stop();
        if (!Pad.IsEmpty)
        {
            Pad.Clear();
            StatusText.Text = string.Empty;
            return;
        }

        if (_saved.Count == 0)
        {
            return;
        }

        (int step, HandwritingProfile before, HandwritingProfile after) = _saved.Pop();
        Apply(_profile.Without(before, after));
        _skipped.Remove(step);
        _step = step;
        Show();
        StatusText.Text = string.Empty;
    }

    /// <summary>Deixa o símbolo para depois (volta a ser pedido na próxima vez).</summary>
    internal void Skip()
    {
        if (_step < 0)
        {
            return;
        }

        _timer.Stop();
        _skipped.Add(_step);
        Pad.Clear();
        _step = NextStep(_step + 1);
        Show();
        StatusText.Text = string.Empty;
    }

    private void Apply(HandwritingProfile profile)
    {
        _profile = profile;
        _save(profile);
    }

    private bool IsTaught(string symbol) => EssentialSymbols.IsTaught(_profile.CountFor, symbol);

    /// <summary>Primeiro passo a partir de <paramref name="from"/> ainda sem os exemplos e não pulado; -1 se acabou.</summary>
    private int NextStep(int from)
    {
        for (int i = from; i < EssentialSymbols.Steps.Count; i++)
        {
            if (!_skipped.Contains(i) && !EssentialSymbols.Steps[i].All(IsTaught))
            {
                return i;
            }
        }

        // Volta ao começo para os que ficaram para trás (menos os pulados nesta vez).
        for (int i = 0; i < Math.Min(from, EssentialSymbols.Steps.Count); i++)
        {
            if (!_skipped.Contains(i) && !EssentialSymbols.Steps[i].All(IsTaught))
            {
                return i;
            }
        }

        return -1;
    }

    private void Show()
    {
        StepBar.Value = EssentialSymbols.All.Count(IsTaught);
        bool finished = _step < 0;
        TeachView.IsVisible = !finished;
        FinishedView.IsVisible = finished;
        if (finished)
        {
            int symbols = EssentialSymbols.All.Count(IsTaught);
            int examples = EssentialSymbols.All.Sum(_profile.CountFor);
            SummaryText.Text = Format("Focus.Finished", symbols, examples);
            return;
        }

        string[] step = EssentialSymbols.Steps[_step];
        // Contado por símbolo, como no painel (o par minúscula/maiúscula conta como dois).
        int position = EssentialSymbols.Steps.Take(_step).Sum(s => s.Length) + 1;
        StepText.Text = Format("Focus.StepProgress", position, EssentialSymbols.All.Count);
        Glyph.Text = string.Join("   ", step.Select(Short));
        NameText.Text = step.Length == 2 ? Format("Focus.Pair", step[0], step[1]) : SymbolName(step[0]);
        int done = step.Min(_profile.CountFor);
        ExampleText.Text = Format("Focus.Example", Math.Min(done + 1, EssentialSymbols.ExamplesEach), EssentialSymbols.ExamplesEach);
        HintText.Text = step.Length == 2 ? Format("Focus.PairHint", step[0], step[1]) : Text("Focus.Hint");
        Pad.Focus();
    }

    /// <summary>
    /// Separa o desenho do par em dois grupos lado a lado (pelas faixas horizontais dos traços): a minúscula à
    /// esquerda e a maiúscula à direita. Nulo se não há exatamente dois grupos.
    /// </summary>
    internal static (SymbolBounds Lower, SymbolBounds Upper, IReadOnlyList<IReadOnlyList<InkPoint>> LowerStrokes, IReadOnlyList<IReadOnlyList<InkPoint>> UpperStrokes)? SplitPair(
        IReadOnlyList<IReadOnlyList<InkPoint>> strokes)
    {
        var groups = new List<(SymbolBounds Box, List<IReadOnlyList<InkPoint>> Strokes)>();
        foreach (IReadOnlyList<InkPoint> stroke in strokes.OrderBy(s => SymbolBounds.FromPoints(s).Left))
        {
            SymbolBounds box = SymbolBounds.FromPoints(stroke);
            if (groups.Count > 0 && box.Left <= groups[^1].Box.Right + 4)
            {
                groups[^1] = (groups[^1].Box.Union(box), [.. groups[^1].Strokes, stroke]);
            }
            else
            {
                groups.Add((box, [stroke]));
            }
        }

        return groups.Count == 2 ? (groups[0].Box, groups[1].Box, groups[0].Strokes, groups[1].Strokes) : null;
    }

    private static string Text(string key) =>
        Avalonia.Application.Current?.FindResource(key) as string ?? key;

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Text(key), args);

    private static string Short(string symbol) =>
        (Avalonia.Application.Current?.FindResource($"Shape.{symbol}") as string ?? symbol).Split(' ')[0];

    /// <summary>Nome por extenso: os recursos do modo foco, ou algarismo / letra minúscula / maiúscula.</summary>
    private static string SymbolName(string symbol) =>
        Avalonia.Application.Current?.FindResource($"Focus.Name.{symbol}") as string ?? symbol switch
        {
            [>= '0' and <= '9'] => Format("Focus.Digit", symbol),
            [>= 'a' and <= 'z'] => Format("Focus.Lowercase", symbol),
            [>= 'A' and <= 'Z'] => Format("Focus.Uppercase", symbol),
            _ => Short(symbol),
        };
}
