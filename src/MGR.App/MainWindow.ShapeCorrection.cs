using Avalonia.Controls;

using MGR.Core.Commands;
using MGR.Core.Items;

namespace MGR.App;

public partial class MainWindow
{
    private List<MenuItem> SelectedShapeMenu() =>
        Board.Selection.Count == 0 && Board.SelectedItems.Count == 1
        && _history.Document.FindItem(Board.SelectedItems.First()) is ShapeItem { OriginalInk.IsEmpty: false } shape
            ? ShapeMenu(shape) : [];

    private List<MenuItem> ShapeMenu(ShapeItem shape)
    {
        void Correct(ShapePreset preset)
        {
            if (ReferenceEquals(_history.Document.FindItem(shape.Id), shape) && !_history.Document.IsLocked(shape.Id))
            {
                Board.ClearSelection();
                _history.Execute(DocumentCommands.CorrectShape(_history.Document, shape.Id, preset));
            }
        }

        ShapePreset[] options = [ShapePreset.Line, ShapePreset.Arrow, ShapePreset.Rectangle, ShapePreset.Square,
            ShapePreset.Ellipse, ShapePreset.Circle, ShapePreset.Triangle, ShapePreset.RightTriangle,
            ShapePreset.Rhombus, ShapePreset.Trapezoid, ShapePreset.Pentagon, ShapePreset.Hexagon];
        return
        [
            new MenuItem
            {
                Header = Text("Shape.Change"),
                ItemsSource = options.Select(p => Item(Text($"ShapePreset.{p}"), () => Correct(p))).ToList(),
            },
            Item(Text("Shape.Restore"), () => Correct(ShapePreset.Freehand)),
        ];
    }
}
