using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>Itens da lousa na interface: colar imagens e digitar textos.</summary>
public partial class MainWindow
{
    private const double DefaultTextSize = 20;
    private const double DefaultFormulaSize = 28;
    private bool _editingFormula;
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"];

    private TextBox? _textEditor;
    private Point _textOrigin;
    private TextItem? _editingText;

    private void SetUpItems()
    {
        TextButton.Click += (_, _) => SelectTool(BoardTool.Text);
        TypedFormulaButton.Click += (_, _) => SelectTool(BoardTool.TypedFormula);
        PasteImageButton.Click += (_, _) => _ = PasteAsync();
        Board.TextRequested += (_, e) => BeginTextEditing(e.BoardPoint, e.Existing, e.Formula);
    }

    /// <summary>Atalhos de itens; devolve verdadeiro se tratou a tecla.</summary>
    private bool HandleItemShortcut(KeyEventArgs e)
    {
        if (_textEditor is not null)
        {
            return false;
        }

        bool ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        switch (e.Key)
        {
            case Key.V when ctrl:
                _ = PasteAnythingAsync();
                return true;
            case Key.C when ctrl:
                _ = CopyAsync();
                return true;
            case Key.X when ctrl:
                _ = CopyAsync(cut: true);
                return true;
            case Key.D when ctrl:
                Duplicate();
                return true;
            case Key.A when ctrl:
                SelectAllOnBoard();
                return true;
            case Key.B when ctrl && e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                FrameSelection(MGR.Rendering.Handwriting.FrameKind.BraceLeft);
                return true;
            case Key.B when ctrl:
                FrameSelection(MGR.Rendering.Handwriting.FrameKind.Box);
                return true;
            case Key.R when ctrl && e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                Board.RotateSelection(-90);
                return true;
            case Key.R when ctrl:
                Board.RotateSelection(90);
                return true;
            case Key.G when ctrl && e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                UngroupSelection();
                return true;
            case Key.G when ctrl:
                GroupSelection();
                return true;
            case Key.L when ctrl && e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                LockSelection();
                return true;
            case Key.M when ctrl:
                MarkPlace();
                return true;
            case Key.H when ctrl:
                CoverSelection();
                return true;
            case Key.OemCloseBrackets when ctrl:
                ReorderSelection(toFront: true);
                return true;
            case Key.OemOpenBrackets when ctrl:
                ReorderSelection(toFront: false);
                return true;
        }

        return false;
    }

    /// <summary>Cola uma imagem (ou um arquivo de imagem copiado no Explorer) no centro da área visível.</summary>
    internal async Task<bool> PasteAsync()
    {
        IClipboard? clipboard = Clipboard;
        if (clipboard is null)
        {
            return false;
        }

        byte[]? content = null;
        string extension = ".png";
        using (Bitmap? bitmap = await clipboard.TryGetBitmapAsync())
        {
            if (bitmap is not null)
            {
                using var stream = new MemoryStream();
                bitmap.Save(stream, PngBitmapEncoderOptions.Default);
                content = stream.ToArray();
            }
        }

        if (content is null)
        {
            IStorageItem[]? files = await clipboard.TryGetFilesAsync();
            string? path = files?.Select(f => f.TryGetLocalPath())
                .FirstOrDefault(p => p is not null && ImageExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase));
            if (path is not null)
            {
                content = await File.ReadAllBytesAsync(path);
                extension = Path.GetExtension(path);
            }
        }

        if (content is null)
        {
            StatusText.Text = LassoMessage("Paste.Nothing");
            return false;
        }

        return AddImage(content, extension);
    }

    /// <summary>Coloca uma imagem no centro da área visível, ocupando no máximo 60% dela.</summary>
    internal bool AddImage(byte[] content, string extension)
    {
        PixelSize size;
        try
        {
            using var stream = new MemoryStream(content);
            using var bitmap = new Bitmap(stream);
            size = bitmap.PixelSize;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            StatusText.Text = Text("Paste.Invalid");
            return false;
        }

        Bounds visible = Board.VisibleArea;
        double scale = Math.Min(1 / Board.ViewScale, Math.Min(0.6 * visible.Width / size.Width, 0.6 * visible.Height / size.Height));
        double width = size.Width * scale;
        double height = size.Height * scale;
        var placement = new Bounds(visible.CenterX - (width / 2), visible.CenterY - (height / 2), visible.CenterX + (width / 2), visible.CenterY + (height / 2));
        var image = new ImageItem(ItemId.New(), ImageItem.KeyFor(content, extension), placement);
        _history.Execute(DocumentCommands.AddItem(image, content));
        return true;
    }

    private void BeginTextEditing(Point boardPoint, TextItem? existing, bool formula = false)
    {
        // Uma fórmula inválida continua em edição: não abre outra caixa por cima dela.
        if (!CommitTextEditing())
        {
            _textEditor?.Focus();
            return;
        }

        _editingText = existing;
        _editingFormula = existing?.IsFormula ?? formula;
        _textOrigin = existing is null ? boardPoint : new Point(existing.Placement.Left, existing.Placement.Top);
        double fontSize = (existing?.FontSize ?? (_editingFormula ? DefaultFormulaSize : DefaultTextSize)) * Board.ViewScale;
        Point screen = Board.BoardToScreen(_textOrigin);

        _textEditor = new TextBox
        {
            Text = existing?.Text ?? string.Empty,
            FontSize = fontSize,
            AcceptsReturn = !_editingFormula,
            PlaceholderText = _editingFormula ? Text("Formula.Watermark") : null,
            MinWidth = 120,
            Padding = new Thickness(2),
            Background = Avalonia.Media.Brushes.Transparent,
        };
        Canvas.SetLeft(_textEditor, screen.X - 3);
        Canvas.SetTop(_textEditor, screen.Y - 3);
        _textEditor.KeyDown += OnTextEditorKey;
        _textEditor.LostFocus += (_, _) => CommitTextEditing();
        Overlay.Children.Add(_textEditor);
        _textEditor.Focus();
    }

    private void OnTextEditorKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CancelTextEditing();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            CommitTextEditing();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Confirma o texto em edição: cria, altera ou (se ficou vazio) apaga o item. Falso se a fórmula
    /// digitada é inválida: a caixa continua aberta e o aviso diz onde está o erro.
    /// </summary>
    internal bool CommitTextEditing()
    {
        if (_textEditor is null)
        {
            return true;
        }

        string text = (_textEditor.Text ?? string.Empty).TrimEnd();
        TextItem? existing = _editingText;
        bool formula = _editingFormula;
        double fontSize = existing?.FontSize ?? (formula ? DefaultFormulaSize : DefaultTextSize);
        Bounds placement;
        if (formula && text.Length > 0)
        {
            // O texto guardado é o que a pessoa edita: letras de alfabetos matemáticos coladas viram simples.
            text = MathTextParser.NormalizeSource(text);
            if (!MathTextParser.TryParse(text, out MathNode? node, out int errorPosition) || node is null)
            {
                StatusText.Text = text.Length > MathTextParser.MaxLength
                    ? Format("Formula.TooLong", MathTextParser.MaxLength)
                    : Format("Formula.Error", errorPosition);
                return false;
            }

            placement = Board.MeasureFormula(node, fontSize, _textOrigin);
            StatusText.Text = Text("Status.Ready");
        }
        else
        {
            placement = TextLayout.Measure(text, fontSize, _textOrigin.X, _textOrigin.Y);
        }

        CloseTextEditor();
        if (existing is null && text.Length > 0)
        {
            _history.Execute(DocumentCommands.AddItem(new TextItem(ItemId.New(), text, placement, fontSize, StrokeStyle.Default.ColorArgb, isFormula: formula)));
        }
        else if (existing is not null && text.Length == 0)
        {
            _history.Execute(DocumentCommands.EraseSelection(_history.Document, [], [existing.Id]));
        }
        else if (existing is not null)
        {
            _history.Execute(DocumentCommands.EditText(_history.Document, existing.Id, text, placement));
        }

        Board.Focus();
        return true;
    }

    private void CancelTextEditing()
    {
        CloseTextEditor();
        Board.Focus();
    }

    private void CloseTextEditor()
    {
        if (_textEditor is null)
        {
            return;
        }

        TextBox editor = _textEditor;
        _textEditor = null;
        _editingText = null;
        Overlay.Children.Remove(editor);
    }

    /// <summary>Para testes: digita no editor de texto aberto.</summary>
    internal TextBox? TextEditor => _textEditor;
}
