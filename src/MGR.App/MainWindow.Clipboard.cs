using Avalonia;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

using MGR.App.Board;
using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Geometry;
using MGR.Core.Ink;

namespace MGR.App;

/// <summary>
/// Copiar, recortar, colar e duplicar dentro da lousa. A cópia fica guardada no app (com as expressões
/// convertidas e as imagens); a área de transferência do Windows é esvaziada ao copiar, para que o que
/// for copiado por último, aqui ou em outro programa, seja o que o Ctrl+V cola.
/// </summary>
public partial class MainWindow
{
    private BoardClip? _clip;

    /// <summary>Cópia guardada (exposta para os testes de interface).</summary>
    internal BoardClip? CopiedClip => _clip;

    /// <summary>Copia a seleção do laço; com <paramref name="cut"/>, também a apaga. Devolve se havia o que copiar.</summary>
    internal async Task<bool> CopyAsync(bool cut = false)
    {
        if (!Board.HasAnySelection)
        {
            StatusText.Text = LassoMessage("Copy.Nothing");
            return false;
        }

        _clip = BoardClip.Capture(_history.Document, Board.Selection, Board.SelectedItems);
        if (cut)
        {
            _history.Execute(DocumentCommands.EraseSelection(_history.Document, Board.Selection, Board.SelectedItems));
            Board.ClearSelection();
        }

        StatusText.Text = Text(cut ? "Copy.Cut" : "Copy.Done");
        if (Clipboard is { } clipboard)
        {
            try
            {
                await clipboard.ClearAsync();
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
            {
                // Sem acesso à área de transferência do Windows, a cópia interna continua valendo.
            }
        }

        return true;
    }

    /// <summary>
    /// Ctrl+V: uma imagem copiada em outro programa tem prioridade (foi copiada depois, já que copiar aqui
    /// esvazia a área de transferência); senão, cola a cópia da lousa onde está o mouse.
    /// </summary>
    internal async Task<bool> PasteAnythingAsync()
    {
        if (_clip is { IsEmpty: false } clip && !await ClipboardHasImageAsync())
        {
            Point target = Board.PasteTarget;
            PasteClip(clip, target.X - clip.Bounds.CenterX, target.Y - clip.Bounds.CenterY, "Colar");
            return true;
        }

        return await PasteAsync();
    }

    /// <summary>Duplica a seleção um pouco abaixo e à direita, e seleciona a cópia.</summary>
    internal bool Duplicate()
    {
        if (!Board.HasAnySelection)
        {
            StatusText.Text = LassoMessage("Copy.Nothing");
            return false;
        }

        BoardClip clip = BoardClip.Capture(_history.Document, Board.Selection, Board.SelectedItems);
        double offset = 24 / Board.ViewScale;
        PasteClip(clip, offset, offset, "Duplicar");
        return true;
    }

    /// <summary>A ferramenta de seleção a usar: a que já está ativa, ou Selecionar.</summary>
    private BoardTool SelectionTool => Board.Tool.IsSelecting() ? Board.Tool : BoardTool.Select;

    internal void SelectAllOnBoard()
    {
        SelectTool(SelectionTool);
        Board.SelectAll();
    }

    private void PasteClip(BoardClip clip, double dx, double dy, string description)
    {
        PastedClip pasted = DocumentCommands.Paste(clip, dx, dy, description);
        _history.Execute(pasted.Command);

        // Traços de fórmula soltos (não convertidos) são analisados no lugar novo.
        BoardDocument document = _history.Document;
        Bounds loose = document.BoundsOf(pasted.Strokes.Where(id =>
            document.FindStroke(id) is { Kind: StrokeKind.Formula } && document.ExpressionFor(id) is null));
        if (!loose.IsEmpty)
        {
            _recognition.MarkPending(loose);
        }

        SelectTool(SelectionTool);
        Board.Select(pasted.Strokes, pasted.Items);
    }

    private async Task<bool> ClipboardHasImageAsync()
    {
        if (Clipboard is not IClipboard clipboard)
        {
            return false;
        }

        using (Bitmap? bitmap = await clipboard.TryGetBitmapAsync())
        {
            if (bitmap is not null)
            {
                return true;
            }
        }

        IStorageItem[]? files = await clipboard.TryGetFilesAsync();
        return files?.Any(f => f.TryGetLocalPath() is { } path && ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)) == true;
    }
}
