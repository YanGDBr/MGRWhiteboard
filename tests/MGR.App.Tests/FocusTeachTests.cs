using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

using MGR.Core.Geometry;
using MGR.Recognition.Profile;

namespace MGR.App.Tests;

/// <summary>Modo foco de "Minha caligrafia": um símbolo por vez, salvo sozinho, continuando de onde parou.</summary>
public sealed class FocusTeachTests
{
    [Fact]
    public void EveryEssentialSymbolCanBeTaught()
    {
        Assert.InRange(EssentialSymbols.All.Count, 30, 40);
        Assert.Equal(EssentialSymbols.All.Count, EssentialSymbols.All.Distinct().Count());
        Assert.All(EssentialSymbols.All, symbol => Assert.Equal(symbol, HandwritingPanel.RepertoireEntryFor(symbol)));
    }

    [Fact]
    public Task FullGridOffersBothAlphabetsAndKeepsLettersSeparateFromDigits() =>
        BoardDriver.RunAsync(board =>
        {
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var panel = board.Window.OpenHandwritingProfile();
            Click(panel.ShowAllButton);
            Assert.True(panel.SymbolGroups.IsVisible);
            var letters = panel.SymbolGroups.GetLogicalDescendants().OfType<Button>()
                .Where(button => button.Classes.Contains("symbolTile"))
                .Select(button => (Button: button, Glyph: button.GetLogicalDescendants().OfType<TextBlock>().First().Text))
                .Where(tile => tile.Glyph is [var c] && char.IsAsciiLetter(c))
                .ToArray();
            Assert.Equal("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ", string.Concat(letters.Select(t => t.Glyph)));
            foreach (var (button, glyph) in letters)
            {
                Click(button);
                Assert.Equal(glyph, panel.SelectedGlyph.Text);
                Assert.Equal(glyph, HandwritingPanel.RepertoireEntryFor(glyph!));
                if (glyph is "l" or "I" or "o" or "O")
                {
                    panel.TeachPad.SetStrokes([glyph is "o" or "O" ? Circle(60, 60, 30) :
                        new InkPoint[] { new(30, 15, 0), new(30, 55, 10), new(30, 95, 20) }]);
                    Click(panel.SaveButton);
                }
            }

            foreach (char symbol in "lIoO")
            {
                Assert.Equal(1, board.Window.Profile.CountFor(symbol.ToString()));
            }

            Assert.Equal(0, board.Window.Profile.CountFor("0"));
            Assert.Equal(0, board.Window.Profile.CountFor("1"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task ThreeExamplesThenTheNextSymbolAndRedoTakesTheLastOneBack() =>
        BoardDriver.RunAsync(board =>
        {
            HandwritingPanel handwriting = board.Window.OpenHandwritingProfile();
            FocusTeachPanel focus = handwriting.OpenFocus();
            Assert.True(handwriting.FocusHost.IsVisible);
            Assert.Equal(0, focus.CurrentStep);

            for (int i = 0; i < EssentialSymbols.ExamplesEach; i++)
            {
                focus.Pad.SetStrokes([Circle(60, 60, 30)]);
                focus.CommitNow();
                Assert.True(focus.Pad.IsEmpty);
            }

            // O "0" tem os três exemplos, gravados no perfil da lousa; o próximo símbolo aparece sozinho.
            Assert.Equal(EssentialSymbols.ExamplesEach, board.Window.Profile.CountFor("0"));
            Assert.Equal(1, focus.CurrentStep);

            // Refazer sem desenho apaga o último exemplo e volta a pedi-lo; Ctrl+Z faz o mesmo.
            focus.Redo();
            Assert.Equal(EssentialSymbols.ExamplesEach - 1, board.Window.Profile.CountFor("0"));
            Assert.Equal(0, focus.CurrentStep);

            // Pular deixa o símbolo para depois.
            focus.Skip();
            Assert.Equal(1, focus.CurrentStep);

            // A Esc fecha só o modo foco (o que foi feito continua salvo); a segunda fecha o painel.
            board.Key(Key.Escape);
            Assert.False(handwriting.FocusHost.IsVisible);
            Assert.True(board.Window.IsOverlayOpen);
            board.Key(Key.Escape);
            Assert.False(board.Window.IsOverlayOpen);
            Assert.Equal(EssentialSymbols.ExamplesEach - 1, board.Window.Profile.CountFor("0"));
            return Task.CompletedTask;
        });

    [Fact]
    public Task ItContinuesWhereItStoppedAndEndsWithASummary() =>
        BoardDriver.RunAsync(board =>
        {
            // Todos os passos já ensinados, menos o último: o modo foco começa nele.
            HandwritingProfile profile = HandwritingProfile.Empty;
            foreach (string symbol in EssentialSymbols.All.SkipLast(1))
            {
                for (int i = 0; i < EssentialSymbols.ExamplesEach; i++)
                {
                    profile = profile.Add(PersonalSample.Create(symbol, [Circle(60, 60, 30)]));
                }
            }

            HandwritingPanel handwriting = board.Window.OpenHandwritingProfile();
            handwriting.UseProfile(profile);
            FocusTeachPanel focus = handwriting.OpenFocus();
            Assert.Equal(EssentialSymbols.Steps.Count - 1, focus.CurrentStep);

            for (int i = 0; i < EssentialSymbols.ExamplesEach; i++)
            {
                focus.Pad.SetStrokes([Circle(60, 60, 30)]);
                focus.CommitNow();
            }

            Assert.Equal(-1, focus.CurrentStep);
            Assert.True(focus.FinishedView.IsVisible);

            // "Mais símbolos" volta ao painel com a grade completa.
            focus.MoreButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Assert.False(handwriting.FocusHost.IsVisible);
            Assert.True(handwriting.SymbolGroups.IsVisible);
            return Task.CompletedTask;
        });

    [Fact]
    public void APairSplitsIntoLowercaseOnTheLeftAndUppercaseOnTheRight()
    {
        IReadOnlyList<InkPoint>[] strokes = [Vee(150, 40, 60), Vee(20, 60, 30)];
        var pair = FocusTeachPanel.SplitPair(strokes);
        Assert.NotNull(pair);
        Assert.True(pair.Value.Lower.Height < pair.Value.Upper.Height);
        Assert.Equal(20, pair.Value.Lower.Left, 3);

        // Os dois encostados (ou um só) não formam um par.
        Assert.Null(FocusTeachPanel.SplitPair([Vee(20, 60, 30)]));
        Assert.Null(FocusTeachPanel.SplitPair([Vee(20, 60, 30), Vee(40, 60, 30)]));
    }

    private static IReadOnlyList<InkPoint> Circle(double cx, double cy, double r) =>
        [.. Enumerable.Range(0, 40).Select(i => new InkPoint(cx + (r * Math.Cos(i * Math.Tau / 40)), cy + (r * Math.Sin(i * Math.Tau / 40)), i * 10))];

    private static IReadOnlyList<InkPoint> Vee(double left, double top, double size) =>
        [new InkPoint(left, top, 0), new InkPoint(left + (size / 2), top + size, 10), new InkPoint(left + size, top, 20)];
}
