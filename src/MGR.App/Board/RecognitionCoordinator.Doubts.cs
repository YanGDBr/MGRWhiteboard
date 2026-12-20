using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition;
using MGR.Recognition.Layout;

namespace MGR.App.Board;

public sealed partial class RecognitionCoordinator
{
    private const double DoubtProbability = 0.2;

    internal sealed record ExpressionDoubts(
        ConvertedExpression Expression,
        IReadOnlyList<SymbolHypothesis> Symbols,
        IReadOnlyList<SymbolHypothesis> Pending,
        IReadOnlyList<SymbolHypothesis> Confirmed);

    private readonly Dictionary<Guid, ExpressionDoubts> _doubts = [];
    private bool _convertWithDoubt;

    internal bool ConvertWithDoubt
    {
        get => _convertWithDoubt;
        set
        {
            _convertWithDoubt = value;
            if (!value && _doubts.Count > 0)
            {
                _doubts.Clear();
                SuggestionsChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private bool CanConvertWithDoubt(RecognizedExpression reading) =>
        ConvertWithDoubt
        && reading.Symbols.All(HasPlausibleReading)
        && reading.UncertainSymbols(_recognizer.Options).Count() <= (reading.Symbols.Length + 2) / 3;

    // Um rabisco em primeiro lugar veta a conversão. Uma correção manual já tem leitura confirmada.
    private static bool HasPlausibleReading(SymbolHypothesis symbol) =>
        symbol.ForcedLabel is not null
        || (symbol.Candidates is [{ IsJunk: false }, ..]
            && symbol.Candidates.Any(c => !c.IsJunk && c.Probability >= DoubtProbability));

    internal ExpressionDoubts? DoubtsFor(ConvertedExpression expression) => _doubts.GetValueOrDefault(expression.Id);

    internal void ConfirmDoubt(ConvertedExpression expression, SymbolHypothesis symbol)
    {
        if (DoubtsFor(expression) is { } doubts && doubts.Pending.Contains(symbol))
        {
            _doubts[expression.Id] = doubts with
            {
                Pending = [.. doubts.Pending.Where(s => s != symbol)],
                Confirmed = [.. doubts.Confirmed, symbol],
            };
            SuggestionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Confirma de uma vez todas as dúvidas da expressão ("está tudo certo nesta fórmula").</summary>
    internal void ConfirmAllDoubts(ConvertedExpression expression)
    {
        if (DoubtsFor(expression) is { Pending.Count: > 0 } doubts)
        {
            _doubts[expression.Id] = doubts with { Pending = [], Confirmed = [.. doubts.Confirmed, .. doubts.Pending] };
            SuggestionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A dúvida pendente que contém os traços do símbolo, se houver.</summary>
    internal SymbolHypothesis? PendingDoubtOf(ConvertedExpression expression, IReadOnlyCollection<StrokeId> strokes) =>
        DoubtsFor(expression)?.Pending.FirstOrDefault(s => s.StrokeIds.Any(strokes.Contains));

    /// <summary>Quantas dúvidas pendentes há na lousa toda.</summary>
    internal int PendingDoubtCount => _doubts.Values.Sum(d => d.Pending.Count);

    private void SetDoubts(ConvertedExpression expression, RecognizedExpression reading)
    {
        if (!ReferenceEquals(Document.FindExpression(expression.Id), expression))
        {
            return;
        }

        IReadOnlyList<SymbolHypothesis> confirmed = DoubtsFor(expression)?.Confirmed ?? [];
        SymbolHypothesis[] pending = [.. reading.UncertainSymbols(_recognizer.Options)
            .Where(s => !confirmed.Any(c => c.Strokes.SequenceEqual(s.Strokes)))];
        _doubts[expression.Id] = new(expression, reading.Symbols, pending, confirmed);
    }

    private void ForgetDoubtsNear(Bounds ink)
    {
        if (_doubts.Count == 0)
        {
            return;
        }

        Bounds area = RegionExpansion.Expand(Document, ink, _recognizer.Options.ExpressionGap);
        RemoveDoubtsWhere(d => d.Expression.InkBounds.Intersects(area));
    }

    private void OnDoubtHistoryChanged(object? sender, EventArgs e)
    {
        if (_doubts.Count > 0)
        {
            RemoveDoubtsWhere(d => !ReferenceEquals(Document.FindExpression(d.Expression.Id), d.Expression)
                || d.Symbols.SelectMany(s => s.Strokes).Any(s => !ReferenceEquals(Document.FindStroke(s.Id), s)));
        }
    }

    private void RemoveDoubtsWhere(Func<ExpressionDoubts, bool> predicate)
    {
        Guid[] expired = [.. _doubts.Values.Where(predicate).Select(d => d.Expression.Id)];
        foreach (Guid id in expired)
        {
            _doubts.Remove(id);
        }

        if (expired.Length > 0)
        {
            SuggestionsChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
