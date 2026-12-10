using Avalonia.Controls;
using Avalonia.Controls.Primitives;

using MGR.Core.Commands;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Rendering.Handwriting;

namespace MGR.App;

/// <summary>
/// Moldura de destaque: um retângulo ou uma chave desenhados à mão em volta da seleção ou de uma expressão
/// convertida. A moldura é um traço livre comum, na cor e espessura da caneta: dá para mover, apagar e
/// desfazer como qualquer escrita. Também monta o menu do clique direito sobre a seleção.
/// </summary>
public partial class MainWindow
{
    private void SetUpFrames()
    {
        Board.SelectionContextRequested += (_, _) => ShowSelectionMenu();
        SetUpGroups();
    }

    /// <summary>Emoldura a seleção do laço; a moldura passa a fazer parte da seleção. Devolve se havia o que emoldurar.</summary>
    internal bool FrameSelection(FrameKind kind)
    {
        if (!Board.HasAnySelection)
        {
            StatusText.Text = LassoMessage("Frame.Nothing");
            return false;
        }

        List<StrokeId> strokes = [.. Board.Selection];
        List<MGR.Core.Items.ItemId> items = [.. Board.SelectedItems];
        Stroke frame = AddFrame(kind, Board.SelectionArea);
        Board.Select([.. strokes, frame.Id], items);
        return true;
    }

    /// <summary>Emoldura uma expressão convertida pela área da notação desenhada.</summary>
    internal Stroke FrameExpression(ConvertedExpression expression, FrameKind kind = FrameKind.Box) =>
        AddFrame(kind, Board.DrawnBounds(expression));

    private Stroke AddFrame(FrameKind kind, Bounds area)
    {
        var frame = new Stroke(StrokeId.New(), HandDrawnFrames.Draw(kind, area, Environment.TickCount), Board.PenStyle, StrokeKind.Free);
        _history.Execute(DocumentCommands.AddStroke(frame, "Emoldurar"));
        return frame;
    }

    /// <summary>Itens do clique direito sobre a seleção: emoldurar, chaves, copiar, recortar, duplicar e apagar.</summary>
    internal List<MenuItem> BuildSelectionMenu() =>
    [
        Item(Text("Menu.FrameBox"), () => FrameSelection(FrameKind.Box)),
        Item(Text("Menu.BraceLeft"), () => FrameSelection(FrameKind.BraceLeft)),
        Item(Text("Menu.BraceRight"), () => FrameSelection(FrameKind.BraceRight)),
        Item(Text("Command.Copy"), () => _ = CopyAsync()),
        Item(Text("Command.Cut"), () => _ = CopyAsync(cut: true)),
        Item(Text("Command.Duplicate"), () => Duplicate()),
        Item(Text("Command.Cover"), () => CoverSelection()),
        Item(Text("Command.Group"), () => GroupSelection()),
        Item(Text("Command.Ungroup"), UngroupSelection),
        Item(Text("Command.Lock"), () => LockSelection()),
        Item(Text("Command.RotateRight"), () => Board.RotateSelection(90)),
        Item(Text("Command.RotateLeft"), () => Board.RotateSelection(-90)),
        Item(Text("Command.BringToFront"), () => ReorderSelection(toFront: true)),
        Item(Text("Command.SendToBack"), () => ReorderSelection(toFront: false)),
        Item(Text("Command.DeleteSelection"), DeleteSelection),
    ];

    /// <summary>
    /// Esconde a seleção num cartão de resposta (um pouco maior que ela); o cartão começa fechado e a
    /// seleção é desfeita, para a resposta sumir na hora. Devolve o cartão criado.
    /// </summary>
    internal MGR.Core.Items.CoverItem? CoverSelection()
    {
        if (!Board.HasAnySelection)
        {
            StatusText.Text = LassoMessage("Cover.Nothing");
            return null;
        }

        double margin = 8 / Board.ViewScale;
        var cover = new MGR.Core.Items.CoverItem(MGR.Core.Items.ItemId.New(), Board.SelectionArea.Inflate(margin));
        _history.Execute(DocumentCommands.AddItem(cover));
        Board.ClearSelection();
        StatusText.Text = Text("Cover.Created");
        return cover;
    }

    /// <summary>Traz os itens selecionados para frente ou os envia para trás dos outros itens.</summary>
    internal void ReorderSelection(bool toFront)
    {
        if (Board.SelectedItems.Count == 0)
        {
            StatusText.Text = LassoMessage("Order.Nothing");
            return;
        }

        _history.Execute(DocumentCommands.Reorder(_history.Document, Board.SelectedItems, toFront));
    }

    private void ShowSelectionMenu()
    {
        var menu = new ContextMenu { ItemsSource = BuildSelectionMenu(), Placement = PlacementMode.Pointer };
        menu.Open(Board);
    }
}
