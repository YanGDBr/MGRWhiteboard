using Avalonia.Controls;
using Avalonia.Threading;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition;

namespace MGR.App.Board;

/// <summary>
/// Decide quando reconhecer e aplica os resultados. A conversão acontece quando a pessoa começa a
/// escrever longe da região pendente, depois de um tempo ocioso sem traço em andamento, ou em
/// "Converter agora" — nunca durante pausas curtas dentro de um símbolo nem no meio de um traço.
/// </summary>
/// <remarks>
/// A análise roda em segundo plano. O resultado só é aplicado se a região não mudou desde a
/// fotografia e se o reconhecedor não foi trocado nesse meio-tempo. Resultados vencidos por
/// edição voltam para a fila; resultados vencidos por desfazer/refazer são descartados, para
/// que Ctrl+Z não seja anulado por uma reconversão automática.
/// </remarks>
public sealed partial class RecognitionCoordinator
{
    internal event EventHandler<ConvertedExpression>? Converted;

    private readonly CommandHistory _history;
    private readonly DispatcherTimer _idleTimer;
    private ExpressionRecognizer _recognizer;
    private Bounds _pending = Bounds.Empty;
    private bool _gestureActive;
    private int _recognizerGeneration;
    private long _lastNavigationRevision = -1;
    private int _pendingApplications;

    public RecognitionCoordinator(CommandHistory history, ExpressionRecognizer recognizer)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _history.Changed += OnDoubtHistoryChanged;
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
        _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _idleTimer.Tick += (_, _) => OnIdle();
    }

    /// <summary>Leituras em dúvida, mantidas como manuscrito, para a lousa mostrar a sugestão.</summary>
    public IReadOnlyList<RecognizedExpression> Suggestions { get; private set; } = [];

    /// <summary>Avisos para a barra de status (ex.: "Convertido: x²+2x=3").</summary>
    public event EventHandler<string>? StatusChanged;

    public event EventHandler? SuggestionsChanged;

    /// <summary>Análise mais recente em andamento (usada pelos testes para esperar o resultado).</summary>
    internal Task LastRecognition { get; private set; } = Task.CompletedTask;

    /// <summary>Resultados já calculados que ainda não foram aplicados na thread da interface.</summary>
    internal int PendingApplications => Volatile.Read(ref _pendingApplications);

    /// <summary>Desfecho da última análise aplicada ou descartada (para testes e diagnóstico).</summary>
    internal string LastOutcome { get; private set; } = "nenhuma";

    public TimeSpan IdleDelay
    {
        get => _idleTimer.Interval;
        set => _idleTimer.Interval = value;
    }

    private BoardDocument Document => _history.Document;

    /// <summary>Para de agendar conversões (o documento foi fechado). Resultados em andamento são ignorados.</summary>
    public void Stop()
    {
        _idleTimer.Stop();
        _pending = Bounds.Empty;
        _recognizerGeneration++;
        _history.Changed -= OnDoubtHistoryChanged;
        _doubts.Clear();
    }

    /// <summary>Troca o reconhecedor (por exemplo, depois de cadastrar exemplos pessoais).</summary>
    /// <summary>Reconhecedor em uso (exposto para os testes de interface).</summary>
    internal ExpressionRecognizer Recognizer => _recognizer;

    public void UseRecognizer(ExpressionRecognizer recognizer)
    {
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
        _recognizerGeneration++;

        // As sugestões na tela foram lidas pelo reconhecedor antigo (antes do exemplo novo): lê de novo.
        // A região pendente da escrita em andamento é preservada.
        Bounds pending = _pending;
        foreach (RecognizedExpression suggestion in Suggestions.ToList())
        {
            Start(suggestion.InkBounds);
        }

        _pending = pending;
        if (!_pending.IsEmpty && !_gestureActive)
        {
            _idleTimer.Start();
        }
    }

    /// <summary>A pessoa encostou a caneta: escrever longe da região pendente a converte.</summary>
    public void OnStrokeStarting(double x, double y, StrokeKind kind)
    {
        _gestureActive = true;
        _idleTimer.Stop();
        if (_pending.IsEmpty)
        {
            return;
        }

        double reach = Math.Max(40, 1.2 * Math.Min(_pending.Height, 120));
        if (kind == StrokeKind.Free || !_pending.Inflate(reach).Contains(x, y))
        {
            Start(_pending);
        }
    }

    /// <summary>O traço terminou (salvo ou cancelado).</summary>
    public void OnStrokeEnded()
    {
        _gestureActive = false;
        RestartIdle();
    }

    public void OnFormulaStrokeAdded(Stroke stroke)
    {
        ArgumentNullException.ThrowIfNull(stroke);
        _gestureActive = false;
        ForgetDoubtsNear(stroke.Bounds);
        MarkPending(stroke.Bounds);
    }

    /// <summary>Uma área mudou por uma edição (borracha, correção): analisa de novo depois.</summary>
    public void MarkPending(Bounds area)
    {
        if (area.IsEmpty)
        {
            return;
        }

        _pending = _pending.Union(area);
        RestartIdle();
    }

    /// <summary>
    /// Chamado depois de desfazer ou refazer: descarta o trabalho automático pendente. Os traços
    /// restaurados só são reconvertidos se a pessoa voltar a editar perto deles ou pedir "Converter agora".
    /// </summary>
    public void OnHistoryNavigated()
    {
        _pending = Bounds.Empty;
        _idleTimer.Stop();
        _lastNavigationRevision = Document.Revision;
        RemoveStaleSuggestions();
    }

    /// <summary>
    /// "Converter agora": analisa o que está pendente; sem nada pendente, analisa todo o manuscrito
    /// de fórmula ainda não convertido (inclusive o restaurado por desfazer/refazer).
    /// </summary>
    public void ConvertNow()
    {
        _idleTimer.Stop();
        if (!_pending.IsEmpty)
        {
            Start(_pending);
            return;
        }

        Bounds unconverted = Bounds.Empty;
        foreach (Stroke stroke in Document.Strokes)
        {
            if (stroke.Kind == StrokeKind.Formula
                && Document.ExpressionFor(stroke.Id) is null
                && Document.DecisionFor(stroke.Id)?.Kind != SymbolDecisionKind.KeepInk)
            {
                unconverted = unconverted.Union(stroke.Bounds);
            }
        }

        if (!unconverted.IsEmpty)
        {
            Start(unconverted);
        }
    }

    /// <summary>A pessoa aceitou a leitura sugerida: converte mesmo sem a confiança automática.</summary>
    public void AcceptSuggestion(RecognizedExpression suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);
        // Um traço da sugestão foi apagado ou mudou depois que ela apareceu: ela não vale mais.
        if (!BoardCanvas.IsLive(suggestion, Document))
        {
            Suggestions = [.. Suggestions.Where(s => s != suggestion)];
            SuggestionsChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        ConvertedExpression accepted = suggestion.ToConverted();
        _history.Execute(DocumentCommands.ApplyRecognition(Document, [accepted]));
        Converted?.Invoke(this, accepted);
        Suggestions = [.. Suggestions.Where(s => s != suggestion)];
        SuggestionsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A pessoa prefere o manuscrito: os traços da sugestão ficam como estão.</summary>
    public void KeepSuggestionAsInk(RecognizedExpression suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);
        StrokeId[] strokes = [.. suggestion.Symbols.SelectMany(s => s.StrokeIds)];
        _history.Execute(DocumentCommands.Decide(
            Document, [new SymbolDecision(strokes, SymbolDecisionKind.KeepInk)], "Manter manuscrito"));
        Suggestions = [.. Suggestions.Where(s => s != suggestion)];
        SuggestionsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Depois de uma correção manual, reanalisa a área imediatamente.</summary>
    public void Reanalyze(Bounds area)
    {
        _pending = _pending.Union(area);
        Start(_pending);
    }

    private void RestartIdle()
    {
        _idleTimer.Stop();
        if (!_pending.IsEmpty)
        {
            _idleTimer.Start();
        }
    }

    /// <summary>Converter sozinho depois do tempo parado; desligado, só com <see cref="ConvertNow"/> (Enter).</summary>
    public bool AutoConvert { get; set; } = true;

    private void OnIdle()
    {
        _idleTimer.Stop();
        if (AutoConvert && !_gestureActive && !_pending.IsEmpty)
        {
            Start(_pending);
        }
    }

    private void Start(Bounds seed)
    {
        _idleTimer.Stop();
        _pending = Bounds.Empty;
        Bounds area = RegionExpansion.Expand(Document, seed, _recognizer.Options.ExpressionGap);
        var snapshot = RegionSnapshot.Capture(Document, area);
        if (snapshot.Strokes.IsEmpty)
        {
            RemoveSuggestionsIn(area);
            return;
        }

        ExpressionRecognizer recognizer = _recognizer;
        RegionSnapshot? nearby = recognizer.Options.Experimental && recognizer.Options.UseNearbyCorrections
            && Document.Decisions.Any(d => d.Kind == SymbolDecisionKind.Label)
            ? RegionSnapshot.Capture(Document, area.Inflate(6 * snapshot.Strokes.Max(s => s.Bounds.Height)))
            : null;
        int generation = _recognizerGeneration;
        Interlocked.Increment(ref _pendingApplications);
        LastRecognition = Task.Run(() => recognizer.Recognize(snapshot, nearby))
            .ContinueWith(
                task => Dispatcher.UIThread.Post(() =>
                {
                    try
                    {
                        Apply(snapshot, nearby, generation, task);
                    }
                    finally
                    {
                        Interlocked.Decrement(ref _pendingApplications);
                    }
                }),
                TaskScheduler.Default);
    }

    private void Apply(RegionSnapshot snapshot, RegionSnapshot? nearby, int generation, Task<RegionRecognition> task)
    {
        LastOutcome = "recebida";
        if (task.IsFaulted)
        {
            LastOutcome = "falha: " + task.Exception?.GetBaseException();
            StatusChanged?.Invoke(this, Format("Recognition.Failed", task.Exception?.GetBaseException().Message ?? string.Empty));
            return;
        }

        bool staleByEdit = !snapshot.IsCurrent(Document) || nearby?.IsCurrent(Document) == false || generation != _recognizerGeneration;
        if (staleByEdit)
        {
            LastOutcome = "vencida";
            // Desfazer/refazer depois da fotografia: não reagenda (Ctrl+Z não pode ser anulado).
            if (_lastNavigationRevision < snapshot.Revision)
            {
                MarkPending(snapshot.Area);
            }

            return;
        }

        RegionRecognition result = task.Result;
        List<ConvertedExpression> converted = [];
        List<(ConvertedExpression Expression, RecognizedExpression Reading)> marked = [];
        List<RecognizedExpression> uncertain = [];
        foreach (RecognizedExpression reading in result.Expressions)
        {
            bool withDoubt = reading.Status == ExpressionStatus.Uncertain && CanConvertWithDoubt(reading);
            if (reading.Status == ExpressionStatus.Uncertain && !withDoubt)
            {
                uncertain.Add(reading);
                continue;
            }

            ConvertedExpression candidate = reading.ToConverted();
            ConvertedExpression? current = FindShown(candidate);
            if (current is null)
            {
                converted.Add(candidate);
            }

            if (withDoubt)
            {
                marked.Add((current ?? candidate, reading));
            }
            else if (current is not null)
            {
                _doubts.Remove(current.Id);
            }
        }

        // Traços com leitura em dúvida voltam a aparecer como manuscrito, mesmo que antes estivessem convertidos.
        StrokeId[] released = [.. uncertain.SelectMany(e => e.Symbols).SelectMany(s => s.StrokeIds)];
        bool releasesSomething = released.Any(id => Document.ExpressionFor(id) is not null);
        if (converted.Count > 0 || releasesSomething)
        {
            _history.Execute(DocumentCommands.ApplyRecognition(Document, converted, released));
            if (converted.Count == 1)
            {
                Converted?.Invoke(this, converted[0]);
            }
        }

        foreach ((ConvertedExpression expression, RecognizedExpression reading) in marked)
        {
            SetDoubts(expression, reading);
        }

        if (converted.Count > 0)
        {
            StatusChanged?.Invoke(this, Format("Recognition.Converted", string.Join("   ", converted.Select(e => MGR.Rendering.ReadableText.Format(e.Root)))));
        }

        RemoveSuggestionsIn(snapshot.Area);
        if (uncertain.Count > 0)
        {
            Suggestions = [.. Suggestions, .. uncertain];
            StatusChanged?.Invoke(this, Format("Recognition.Uncertain", string.Join("   ", uncertain.Select(e => MGR.Rendering.ReadableText.Format(e.Root)))));
        }

        LastOutcome = $"aplicada: {converted.Count} convertidas, {uncertain.Count} em dúvida";
        SuggestionsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Evita criar um passo de desfazer quando a leitura é igual à que já está na lousa.</summary>
    private ConvertedExpression? FindShown(ConvertedExpression candidate)
    {
        ConvertedExpression? current = candidate.Strokes.Select(Document.ExpressionFor).FirstOrDefault();
        return current is not null
            && current.Strokes.SetEquals(candidate.Strokes)
            && MathText.Format(current.Root) == MathText.Format(candidate.Root)
            ? current
            : null;
    }

    private void RemoveSuggestionsIn(Bounds area)
    {
        Suggestions = [.. Suggestions.Where(s => !s.InkBounds.Intersects(area))];
        SuggestionsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Remove sugestões cujos traços mudaram (apagados ou convertidos por outro caminho).</summary>
    private void RemoveStaleSuggestions()
    {
        Suggestions = [.. Suggestions.Where(s => s.Symbols.SelectMany(x => x.Strokes)
            .All(stroke => Document.FindStroke(stroke.Id) == stroke && Document.ExpressionFor(stroke.Id) is null))];
        SuggestionsChanged?.Invoke(this, EventArgs.Empty);
    }

    private static string Format(string key, string value) =>
        string.Format(System.Globalization.CultureInfo.CurrentCulture,
            Avalonia.Application.Current?.FindResource(key) as string ?? key + " {0}", value);
}
