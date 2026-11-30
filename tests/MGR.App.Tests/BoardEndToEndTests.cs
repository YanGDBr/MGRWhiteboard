using Avalonia.Input;

using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>
/// Escreve com o mouse simulado na janela real, pede a conversão e confere o resultado e a imagem.
/// As imagens ficam em <c>bin/.../artifacts</c> para inspeção visual.
/// </summary>
public sealed class BoardEndToEndTests
{
    private readonly ITestOutputHelper _output;

    public BoardEndToEndTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public Task WritingAlgebraWithTheMouseConvertsIt() =>
        BoardDriver.RunAsync(async board =>
        {
            board.Write(ShapeClasses.X, 0, 20, 24);
            board.Write(ShapeClasses.Digit(2), 28, 4, 16);
            board.Write(ShapeClasses.Plus, 46, 22, 20);
            board.Write(ShapeClasses.Digit(2), 74, 12, 32);
            board.Write(ShapeClasses.X, 98, 22, 22);
            board.Write(ShapeClasses.EqualsSign, 128, 22, 24);
            board.Write(ShapeClasses.Digit(3), 160, 12, 32);
            _output.WriteLine(board.Snapshot("board-before.png"));

            board.Key(Key.Enter);
            await board.SettleAsync();

            _output.WriteLine(board.Snapshot("board-after.png"));
            Assert.Equal(["x^{2}+2x=3"], board.Expressions());
            Assert.StartsWith("Convertido", board.Window.StatusText.Text, StringComparison.Ordinal);
        });
}
