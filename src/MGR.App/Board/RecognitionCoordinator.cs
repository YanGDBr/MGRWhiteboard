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
/// escrever longe da região pendente, depois de um tempo ocioso, ou em "Converter agora" — nunca
/// durante pausas curtas dentro de um símbolo. A análise roda em segundo plano; o resultado só é
/// aplicado se a região não mudou desde a fotografia (senão a região é analisada de novo).
/// </summary>
public sealed class RecognitionCoordinator
{
    private readonly CommandHistory _history;
    private readonly DispatcherTimer _idleTimer;
    private ExpressionRecognizer _recognizer;
    private Bounds _pending = Bounds.Empty;
    private int _running;

    public RecognitionCoordinator(CommandHistory history, ExpressionRecognizer recognizer)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
        _idleTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _idleTimer.Tick += (_, _) => ConvertNow();
    }

    /// <summary>Leituras em dúvida, mantidas como manuscrito, para a lousa mostrar a sugestão.</summary>
    public IReadOnlyList<RecognizedExpression> Suggestions { get; private set; } = [];

    /// <summary>Avisos para a barra de status (ex.: "Convertido: x²+2x=3").</summary>
    public event EventHandler<string>? StatusChanged;

    public event EventHandler? SuggestionsChanged;

    /// <summary>Análise mais recente em andamento (usada pelos testes para esperar o resultado).</summary>
    internal Task LastRecognition { get; private set; } = Task.CompletedTask;

    public TimeSpan IdleDelay
    {
        get => _idleTimer.Interval;
        set => _idleTimer.Interval = value;
    }

    private BoardDocument Document => _history.Document;

    /// <summary>Troca o reconhecedor (por exemplo, depois de cadastrar exemplos pessoais).</summary>
    public void UseRecognizer(ExpressionRecognizer recognizer) =>
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));

    /// <summary>Chamado quando a pessoa encosta a caneta: escrever longe da região pendente a converte.</summary>
    public void OnStrokeStarting(double x, double y, StrokeKind kind)
    {
        if (_pending.IsEmpty)
        {
            return;
        }

        double reach = Math.Max(40, 1.2 * Math.Min(_pending.Height, 120));
        if (kind == StrokeKind.Free || !_pending.Inflate(reach).Contains(x, y))
        {
            ConvertNow();
        }
        else
        {
            _idleTimer.Stop();
        }
    }

    public void OnFormulaStrokeAdded(Stroke stroke)
    {
        ArgumentNullException.ThrowIfNull(stroke);
        MarkPending(stroke.Bounds);
    }

    /// <summary>Uma área mudou por fora da escrita (borracha, desfazer): analisa de novo depois.</summary>
    public void MarkPending(Bounds area)
    {
        if (area.IsEmpty)
        {
            return;
        }

        _pending = _pending.Union(area);
        _idleTimer.Stop();
        _idleTimer.Start();
    }

    public void ConvertNow()
    {
        _idleTimer.Stop();
        if (_pending.IsEmpty)
        {
            return;
        }

        Bounds area = ExpandToExpressions(_pending.Inflate(Math.Max(12, 0.3 * _pending.Height)));
        _pending = Bounds.Empty;
        var snapshot = RegionSnapshot.Capture(Document, area);
        if (snapshot.Strokes.IsEmpty)
        {
            RemoveSuggestionsIn(area);
            return;
        }

        ExpressionRecognizer recognizer = _recognizer;
        Interlocked.Increment(ref _running);
        LastRecognition = Task.Run(() => recognizer.Recognize(snapshot))
            .ContinueWith(
                task => Dispatcher.UIThread.Post(() => Apply(snapshot, task)),
                TaskScheduler.Default);
    }

    private void Apply(RegionSnapshot snapshot, Task<RegionRecognition> task)
    {
        Interlocked.Decrement(ref _running);
        if (task.IsFaulted)
        {
            StatusChanged?.Invoke(this, $"Falha no reconhecimento: {task.Exception?.GetBaseException().Message}");
            return;
        }

        if (!snapshot.IsCurrent(Document))
        {
            // A região mudou durante a análise: o resultado é descartado e a região volta a ficar pendente.
            MarkPending(snapshot.Area);
            return;
        }

        RegionRecognition result = task.Result;
        List<ConvertedExpression> changed = [.. result.ConfidentExpressions().Where(e => !AlreadyShown(e))];
        if (changed.Count > 0)
        {
            _history.Execute(DocumentCommands.ApplyRecognition(Document, changed));
            StatusChanged?.Invoke(this, "Convertido: " + string.Join("   ", changed.Select(e => MathText.Format(e.Root))));
        }

        RemoveSuggestionsIn(snapshot.Area);
        List<RecognizedExpression> uncertain = [.. result.Expressions.Where(e => e.Status == ExpressionStatus.Uncertain)];
        if (uncertain.Count > 0)
        {
            Suggestions = [.. Suggestions, .. uncertain];
            StatusChanged?.Invoke(this, "Em dúvida, mantido como manuscrito: " + string.Join("   ", uncertain.Select(e => MathText.Format(e.Root))));
        }

        SuggestionsChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Evita criar um passo de desfazer quando a leitura é igual à que já está na lousa.</summary>
    private bool AlreadyShown(ConvertedExpression candidate)
    {
        ConvertedExpression? current = candidate.Strokes.Select(Document.ExpressionFor).FirstOrDefault();
        return current is not null
            && current.Strokes.SetEquals(candidate.Strokes)
            && MathText.Format(current.Root) == MathText.Format(candidate.Root);
    }

    /// <summary>Inclui expressões já convertidas que tocam a área, para que um expoente novo se junte a elas.</summary>
    private Bounds ExpandToExpressions(Bounds area)
    {
        foreach (ConvertedExpression expression in Document.Expressions)
        {
            if (expression.InkBounds.Intersects(area))
            {
                area = area.Union(expression.InkBounds);
            }
        }

        return area;
    }

    private void RemoveSuggestionsIn(Bounds area)
    {
        Suggestions = [.. Suggestions.Where(s => !s.InkBounds.Intersects(area))];
        SuggestionsChanged?.Invoke(this, EventArgs.Empty);
    }
}
