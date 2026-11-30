using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;

using static MGR.Core.Tests.TestInk;

namespace MGR.Core.Tests;

/// <summary>
/// Cenários de "resultado atrasado": a análise em segundo plano só pode ser
/// aplicada se a região não mudou desde que foi fotografada.
/// </summary>
public sealed class RegionSnapshotTests
{
    private static readonly Bounds Region = new(-5, -5, 40, 20);

    private readonly BoardDocument _document = new();
    private readonly CommandHistory _history;
    private readonly Stroke _firstDash = Line(0, 0, 20, 0);

    public RegionSnapshotTests()
    {
        _history = new CommandHistory(_document);
        _history.Execute(DocumentCommands.AddStroke(_firstDash));
    }

    [Fact]
    public void UnchangedRegionIsCurrent()
    {
        var snapshot = RegionSnapshot.Capture(_document, Region);

        Assert.True(snapshot.IsCurrent(_document));
        Assert.Same(_firstDash, Assert.Single(snapshot.Strokes));
    }

    [Fact]
    public void StrokeAddedToTheRegionDuringAnalysisInvalidatesIt()
    {
        // A pessoa desenha o segundo risco do "=" enquanto o primeiro ainda é analisado como "−".
        var snapshot = RegionSnapshot.Capture(_document, Region);

        _history.Execute(DocumentCommands.AddStroke(Line(0, 8, 20, 8)));

        Assert.False(snapshot.IsCurrent(_document));
    }

    [Fact]
    public void StrokeErasedDuringAnalysisInvalidatesIt()
    {
        var snapshot = RegionSnapshot.Capture(_document, Region);

        _history.Execute(DocumentCommands.EraseStrokes(_document, [_firstDash.Id]));

        Assert.False(snapshot.IsCurrent(_document));
    }

    [Fact]
    public void UndoingAConversionDuringAnalysisInvalidatesIt()
    {
        _history.Execute(DocumentCommands.ApplyRecognition(_document, [Expression("−", _firstDash)]));
        var snapshot = RegionSnapshot.Capture(_document, Region);

        _history.Undo();

        Assert.False(snapshot.IsCurrent(_document));
    }

    [Fact]
    public void GroupingCorrectionAndItsUndoBothInvalidateIt()
    {
        Stroke secondDash = Line(0, 8, 20, 8);
        _history.Execute(DocumentCommands.AddStroke(secondDash));
        var beforeCorrection = RegionSnapshot.Capture(_document, Region);

        _history.Execute(DocumentCommands.MergeStrokes(_document, [_firstDash.Id, secondDash.Id]));
        Assert.False(beforeCorrection.IsCurrent(_document));

        var afterCorrection = RegionSnapshot.Capture(_document, Region);
        _history.Undo();
        Assert.False(afterCorrection.IsCurrent(_document));
    }

    [Fact]
    public void ChangeUndoneBeforeTheResultArrivesStillInvalidates()
    {
        // Mesmo voltando ao estado original, a região passou por uma mudança durante a análise.
        Stroke secondDash = Line(0, 8, 20, 8);
        _history.Execute(DocumentCommands.AddStroke(secondDash));
        var snapshot = RegionSnapshot.Capture(_document, Region);

        _history.Execute(DocumentCommands.MergeStrokes(_document, [_firstDash.Id, secondDash.Id]));
        _history.Undo();

        Assert.False(snapshot.IsCurrent(_document));
    }

    [Fact]
    public void StrokeAddedAndUndoneStillInvalidates()
    {
        var snapshot = RegionSnapshot.Capture(_document, Region);

        _history.Execute(DocumentCommands.AddStroke(Line(0, 8, 20, 8)));
        _history.Undo();

        Assert.False(snapshot.IsCurrent(_document));
    }

    [Fact]
    public void ChangesOutsideTheRegionKeepItCurrent()
    {
        var snapshot = RegionSnapshot.Capture(_document, Region);

        _history.Execute(DocumentCommands.AddStroke(Line(500, 500, 520, 500)));

        Assert.True(snapshot.IsCurrent(_document));
    }

    [Fact]
    public void FreeInkIsNotPartOfTheRegion()
    {
        _history.Execute(DocumentCommands.AddStroke(Line(0, 4, 20, 4, StrokeKind.Free)));

        var snapshot = RegionSnapshot.Capture(_document, Region);

        Assert.Same(_firstDash, Assert.Single(snapshot.Strokes));
    }
}
