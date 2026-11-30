using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Ink;

namespace MGR.Core.Commands;

/// <summary>
/// Fábrica dos comandos do documento. Cada método lê o estado atual e monta a lista
/// de operações necessária; o comando deve ser executado logo em seguida.
/// </summary>
public static class DocumentCommands
{
    public static DocumentCommand AddStroke(Stroke stroke)
    {
        ArgumentNullException.ThrowIfNull(stroke);
        return new("Desenhar", [new AddStrokeOperation(stroke)]);
    }

    /// <summary>
    /// Apaga traços. Expressões que usavam algum deles são desfeitas (os outros traços voltam
    /// a ser manuscrito) e decisões manuais sobre eles são removidas.
    /// </summary>
    public static DocumentCommand EraseStrokes(BoardDocument document, IEnumerable<StrokeId> strokeIds)
    {
        ArgumentNullException.ThrowIfNull(document);
        var ids = strokeIds.Where(id => document.FindStroke(id) is not null).ToHashSet();
        var operations = new List<DocumentOperation>();
        operations.AddRange(RemoveExpressionsTouching(document, ids));
        operations.AddRange(RemoveDecisionsTouching(document, ids));
        operations.AddRange(ids.Select(id => new RemoveStrokeOperation(id)));
        return new("Apagar", operations);
    }

    /// <summary>
    /// Move traços. Uma expressão convertida movida por inteiro continua convertida, no novo lugar;
    /// uma expressão movida só em parte é desfeita (os traços voltam a ser manuscrito, para nova análise).
    /// </summary>
    public static DocumentCommand TranslateStrokes(BoardDocument document, IEnumerable<StrokeId> strokeIds, double dx, double dy)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(strokeIds);
        var ids = strokeIds.Where(id => document.FindStroke(id) is not null).ToHashSet();
        if (ids.Count == 0 || (dx == 0 && dy == 0))
        {
            return new("Mover", []);
        }

        var operations = new List<DocumentOperation>();
        var expressions = ids.Select(document.ExpressionFor).OfType<ConvertedExpression>().DistinctBy(e => e.Id).ToList();
        operations.AddRange(expressions.Select(e => new RemoveExpressionOperation(e)));
        foreach (StrokeId id in ids)
        {
            Stroke before = document.RequireStroke(id);
            operations.Add(new ReplaceStrokeOperation(before, before.Translate(dx, dy)));
        }

        foreach (ConvertedExpression expression in expressions.Where(e => e.Strokes.IsSubsetOf(ids)))
        {
            operations.Add(new AddExpressionOperation(new ConvertedExpression(expression.Root, expression.InkBounds.Translate(dx, dy))));
        }

        return new("Mover", operations);
    }

    /// <summary>
    /// Aplica o resultado do reconhecimento: adiciona as expressões e substitui as que
    /// usavam algum dos mesmos traços (por exemplo, quando um expoente é acrescentado depois).
    /// </summary>
    public static DocumentCommand ApplyRecognition(BoardDocument document, IEnumerable<ConvertedExpression> expressions) =>
        ApplyRecognition(document, expressions, []);

    /// <summary>
    /// Aplica o resultado do reconhecimento e, além disso, desfaz as conversões que usavam
    /// <paramref name="releasedStrokes"/>: traços cuja nova leitura ficou em dúvida voltam a aparecer
    /// como manuscrito, para a dúvida ficar visível.
    /// </summary>
    public static DocumentCommand ApplyRecognition(
        BoardDocument document,
        IEnumerable<ConvertedExpression> expressions,
        IEnumerable<StrokeId> releasedStrokes)
    {
        ArgumentNullException.ThrowIfNull(releasedStrokes);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(expressions);
        var added = expressions.ToList();
        var touched = new HashSet<StrokeId>();
        foreach (StrokeId id in added.SelectMany(e => e.Strokes))
        {
            document.RequireStroke(id);
            if (!touched.Add(id))
            {
                throw new ArgumentException($"O traço {id} aparece em mais de uma expressão.", nameof(expressions));
            }
        }

        var operations = new List<DocumentOperation>();
        operations.AddRange(RemoveExpressionsTouching(document, touched.Concat(releasedStrokes)));
        operations.AddRange(added.Select(e => new AddExpressionOperation(e)));
        return new("Converter", operations);
    }

    /// <summary>Desfaz uma conversão e marca os traços para continuarem manuscritos.</summary>
    public static DocumentCommand RestoreInk(BoardDocument document, Guid expressionId)
    {
        ArgumentNullException.ThrowIfNull(document);
        ConvertedExpression expression = document.FindExpression(expressionId)
            ?? throw new InvalidOperationException($"A expressão {expressionId} não está no documento.");
        return Decide(
            document,
            [new SymbolDecision(expression.Strokes, SymbolDecisionKind.KeepInk)],
            "Restaurar manuscrito");
    }

    /// <summary>Une os traços em um único símbolo, com leitura automática.</summary>
    public static DocumentCommand MergeStrokes(BoardDocument document, IEnumerable<StrokeId> strokeIds) =>
        Decide(document, [new SymbolDecision(strokeIds, SymbolDecisionKind.Group)], "Unir traços");

    /// <summary>
    /// Redistribui traços entre símbolos: separar um símbolo em dois ou reatribuir um traço
    /// ao vizinho. Cada grupo vira um símbolo com leitura automática.
    /// </summary>
    public static DocumentCommand Regroup(BoardDocument document, IEnumerable<IEnumerable<StrokeId>> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return Decide(
            document,
            [.. groups.Select(g => new SymbolDecision(g, SymbolDecisionKind.Group))],
            "Corrigir agrupamento");
    }

    /// <summary>Fixa a leitura escolhida pela pessoa para os traços de um símbolo.</summary>
    public static DocumentCommand ChooseReading(BoardDocument document, IEnumerable<StrokeId> strokeIds, string label) =>
        Decide(document, [new SymbolDecision(strokeIds, SymbolDecisionKind.Label, label)], "Escolher leitura");

    /// <summary>
    /// Registra decisões manuais. Decisões antigas que envolvem os mesmos traços são substituídas
    /// e expressões que os usam são desfeitas, para que a região seja analisada de novo
    /// respeitando a correção.
    /// </summary>
    public static DocumentCommand Decide(BoardDocument document, IReadOnlyList<SymbolDecision> decisions, string description)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(decisions);
        var touched = new HashSet<StrokeId>();
        foreach (SymbolDecision decision in decisions)
        {
            foreach (StrokeId id in decision.StrokeIds)
            {
                document.RequireStroke(id);
                if (!touched.Add(id))
                {
                    throw new ArgumentException($"O traço {id} aparece em mais de uma decisão.", nameof(decisions));
                }
            }
        }

        var operations = new List<DocumentOperation>();
        operations.AddRange(RemoveExpressionsTouching(document, touched));
        operations.AddRange(RemoveDecisionsTouching(document, touched));
        operations.AddRange(decisions.Select(d => new AddDecisionOperation(d)));
        return new(description, operations);
    }

    private static IEnumerable<DocumentOperation> RemoveExpressionsTouching(BoardDocument document, IEnumerable<StrokeId> ids) =>
        ids.Select(document.ExpressionFor)
            .OfType<ConvertedExpression>()
            .DistinctBy(e => e.Id)
            .Select(e => new RemoveExpressionOperation(e));

    private static IEnumerable<DocumentOperation> RemoveDecisionsTouching(BoardDocument document, IEnumerable<StrokeId> ids) =>
        ids.Select(document.DecisionFor)
            .OfType<SymbolDecision>()
            .DistinctBy(d => d.Id)
            .Select(d => new RemoveDecisionOperation(d));
}
