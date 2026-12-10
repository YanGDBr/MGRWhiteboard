using System.Collections.Immutable;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Layout;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.Recognition.Tests;

/// <summary>
/// Símbolo ensinado em Minha caligrafia com partes soltas (o π com as pernas sem encostar na barra):
/// reconhecido na lousa como na área de teste, sem juntar coisas que só se parecem com ele.
/// </summary>
public sealed class PersonalGroupingTests
{
    private static readonly Bounds Everything = new(-10_000, -10_000, 10_000, 10_000);

    [Fact]
    public void TaughtPiWithLooseLegsIsReadOnTheBoard()
    {
        HandwritingProfile profile = ProfileWithPi();
        ExpressionRecognizer withProfile = Recognizer(profile);
        ExpressionRecognizer withoutProfile = Recognizer(HandwritingProfile.Empty);

        // O mesmo π, um pouco diferente e em outro lugar, escrito na lousa.
        List<Stroke> board = Pi(x: 300, y: 200, wobble: 1.5);

        RecognizedExpression read = Assert.Single(withProfile.Recognize(Snapshot(board)).Expressions);
        Assert.Equal("π", MathText.Format(read.Root));

        // Sem o exemplo pessoal, as partes soltas continuam separadas (nada muda para quem não ensinou).
        Assert.NotEqual("π", string.Concat(withoutProfile.Recognize(Snapshot(board)).Expressions.Select(e => MathText.Format(e.Root))));
    }

    [Fact]
    public void AWideBarWithStrokesBelowIsNotTakenForTheTaughtPi()
    {
        // Uma barra de fração larga com dois traços embaixo (sem encostar) lembra um π, mas tem o tamanho de
        // várias letras: o limite de tamanho não deixa o grupo se formar só pelo exemplo pessoal.
        List<Stroke> fraction =
        [
            Line(0, 0, 150, 0, 0),
            Line(64, 24, 63, 60, 200),
            Line(80, 24, 82, 60, 400),
        ];

        Assert.DoesNotContain(
            Recognizer(ProfileWithPi()).Recognize(Snapshot(fraction)).Expressions.SelectMany(e => e.Symbols),
            s => s.Strokes.Length == 3);
        Assert.Contains(
            Recognizer(ProfileWithPi(), RecognitionOptions.Default with { PersonalGroupMaxSize = 100 }).Recognize(Snapshot(fraction)).Expressions.SelectMany(e => e.Symbols),
            s => s.Strokes.Length == 3);
    }

    // O mesmo classificador do app: o modelo neural com os exemplos de Minha caligrafia.
    [Fact]
    public void AFractionBarWithAStrokeAboveIsNotTakenForTheTaughtPi()
    {
        // "3/4" pequeno: barra do tamanho de uma letra, o 3 em cima e o 4 (dois traços) embaixo, que lembra
        // o π com as pernas soltas. O traço do outro lado da barra mostra que ela é de uma fração.
        List<Stroke> fraction =
        [
            Line(8, -40, 32, -10, 0),
            .. Pi(0, 0, 1).Select((s, i) => Line(s.Points[0].X, s.Points[0].Y, s.Points[^1].X, s.Points[^1].Y, 400 + (i * 300))),
        ];

        Assert.DoesNotContain(
            Recognizer(ProfileWithPi()).Recognize(Snapshot(fraction)).Expressions.SelectMany(e => e.Symbols),
            s => s.Strokes.Length == 3);
    }

    [Fact]
    public void PiAndDeltaWithLoosePartsAreReadWithoutBeingTaught()
    {
        // Sem exemplo pessoal: o modelo lê o π de três traços (barra um pouco ondulada, perna direita curva,
        // como na escrita à mão) e o Δ de dois com bastante certeza.
        ExpressionRecognizer recognizer = Recognizer(HandwritingProfile.Empty);
        List<Stroke> pi =
        [
            Curve(t => (t * 42, 2 - (4 * Math.Sin(t * Math.PI))), 0),
            Curve(t => (12 - (2 * t), 9 + (31 * t)), 300),
            Curve(t => (27 + (2 * t) + (6 * t * t), 9 + (29 * t) - (4 * t * t * t)), 600),
        ];
        Assert.Equal("π", string.Concat(recognizer.Recognize(Snapshot(pi)).Expressions.Select(e => MathText.Format(e.Root))));

        List<Stroke> delta =
        [
            Polyline([(0, 40), (20, 0), (40, 40)], 0),
            Line(-1, 46, 42, 47, 300),
        ];
        Assert.Equal("Δ", string.Concat(recognizer.Recognize(Snapshot(delta)).Expressions.Select(e => MathText.Format(e.Root))));

        // Desligado (sem a lista de símbolos de partes soltas), as partes continuam separadas.
        var off = Recognizer(HandwritingProfile.Empty, RecognitionOptions.Default with { MultiPartSymbols = [] });
        Assert.NotEqual("π", string.Concat(off.Recognize(Snapshot(pi)).Expressions.Select(e => MathText.Format(e.Root))));
    }

    private static Stroke Curve(Func<double, (double X, double Y)> at, long start) =>
        Stroke.Create([.. Enumerable.Range(0, 24).Select(i =>
        {
            (double x, double y) = at(i / 23.0);
            return new InkPoint(x, y, start + (i * 10));
        })], StrokeKind.Formula);

    private static Stroke Polyline(IReadOnlyList<(double X, double Y)> corners, long start)
    {
        var points = new List<InkPoint>();
        long time = start;
        for (int c = 1; c < corners.Count; c++)
        {
            for (int i = 0; i < 15; i++)
            {
                double t = i / 15.0;
                points.Add(new InkPoint(corners[c - 1].X + ((corners[c].X - corners[c - 1].X) * t), corners[c - 1].Y + ((corners[c].Y - corners[c - 1].Y) * t), time += 10));
            }
        }

        points.Add(new InkPoint(corners[^1].X, corners[^1].Y, time + 10));
        return Stroke.Create(points, StrokeKind.Formula);
    }

    private static ExpressionRecognizer Recognizer(HandwritingProfile profile, RecognitionOptions? options = null) =>
        new(NeuralShapeClassifier.CreateDefault()!.WithProfile(profile), options ?? RecognitionOptions.Default);

    private static HandwritingProfile ProfileWithPi()
    {
        HandwritingProfile profile = HandwritingProfile.Empty;
        foreach ((double wobble, int n) in new[] { (0.0, 0), (1.0, 1), (2.0, 2) })
        {
            ImmutableArray<ImmutableArray<InkPoint>> strokes = [.. Pi(0, 0, wobble + n).Select(s => s.Points)];
            profile = profile.Add(new PersonalSample(Guid.NewGuid(), "π", strokes, DateTimeOffset.Now));
        }

        return profile;
    }

    /// <summary>π de três traços: a barra e duas pernas que começam um pouco abaixo dela (sem encostar).</summary>
    private static List<Stroke> Pi(double x, double y, double wobble) =>
    [
        Line(x, y, x + 40, y - wobble, 0),
        Line(x + 12, y + 9, x + 11 - wobble, y + 40, 300),
        Line(x + 26, y + 9, x + 29 + wobble, y + 40, 600),
    ];

    private static Stroke Line(double x1, double y1, double x2, double y2, long start) =>
        Stroke.Create([.. Enumerable.Range(0, 16).Select(i => new InkPoint(x1 + ((x2 - x1) * i / 15), y1 + ((y2 - y1) * i / 15), start + (i * 10)))], StrokeKind.Formula);

    private static RegionSnapshot Snapshot(IEnumerable<Stroke> strokes)
    {
        var document = new BoardDocument();
        var history = new CommandHistory(document);
        foreach (Stroke stroke in strokes)
        {
            history.Execute(DocumentCommands.AddStroke(stroke));
        }

        return RegionSnapshot.Capture(document, Everything);
    }
}
