using Avalonia;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

using MGR.Core.Commands;
using MGR.Core.Geometry;
using MGR.Core.Items;

namespace MGR.App;

/// <summary>
/// PDF ou imagem de exercícios na lousa (U14): pelo menu ☰, pela paleta ou arrastando o arquivo para a lousa. A
/// pessoa escolhe entre fundo travado (para resolver por cima) e item comum, e as páginas do PDF. As páginas ficam
/// guardadas dentro da lousa, então mover o PDF original não quebra nada.
/// </summary>
public partial class MainWindow
{
    private static readonly string[] DocumentExtensions = [".pdf", ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp"];

    /// <summary>Espaço entre as páginas de um PDF, em unidades da lousa.</summary>
    private const double PageGap = 32;

    private void SetUpImport()
    {
        InsertDocumentMenuItem.Click += (_, _) => _ = InsertDocumentAsync();
        DragDrop.SetAllowDrop(Board, true);
        Board.AddHandler(DragDrop.DragOverEvent, (_, e) =>
            e.DragEffects = DroppedDocument(e) is not null ? DragDropEffects.Copy : DragDropEffects.None);
        Board.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (DroppedDocument(e) is { } path)
            {
                OpenInsertPanel(path);
                e.Handled = true;
            }
        });
    }

    private static string? DroppedDocument(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath())
            .FirstOrDefault(p => p is not null && DocumentExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase));

    internal async Task InsertDocumentAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Text("Insert.Title"),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Text("Insert.FileType")) { Patterns = [.. DocumentExtensions.Select(e => "*" + e)] }],
        });
        if (files.Count == 1 && files[0].TryGetLocalPath() is { } path)
        {
            OpenInsertPanel(path);
        }
    }

    /// <summary>Lê o arquivo e mostra a escolha (fundo ou item, páginas). Nulo se o arquivo não abriu.</summary>
    internal InsertDocumentPanel? OpenInsertPanel(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (!DocumentExtensions.Contains(extension))
        {
            StatusText.Text = Text("Insert.Unsupported");
            return null;
        }

        byte[] content;
        int? pageCount = null;
        try
        {
            content = File.ReadAllBytes(path);
            if (extension == ".pdf")
            {
                pageCount = PdfPages.Count(content);
            }
            else
            {
                using var stream = new MemoryStream(content);
                using var bitmap = new Bitmap(stream);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or NotSupportedException or PDFtoImage.Exceptions.PdfException)
        {
            StatusText.Text = Format("Insert.Failed", Path.GetFileName(path), ex.Message);
            return null;
        }

        var panel = new InsertDocumentPanel(Path.GetFileName(path), pageCount);
        panel.Closed += (_, _) => CloseOverlay();
        panel.Confirmed += (_, choice) =>
        {
            CloseOverlay();
            InsertPages(content, extension, choice.Pages, choice.Background);
        };
        ShowOverlay(panel, panel.Close);
        return panel;
    }

    /// <summary>
    /// Põe as páginas na lousa, uma embaixo da outra, a partir do topo da área visível, num passo só de desfazer.
    /// As páginas do PDF ficam no tamanho real (150 dpi viram 96 pontos por polegada); uma imagem ocupa no máximo
    /// 60% da tela, como ao colar.
    /// </summary>
    internal void InsertPages(byte[] content, string extension, IReadOnlyList<int> pages, bool background)
    {
        var rendered = new List<(byte[] Bytes, string Extension, PixelSize Size, double Unit)>();
        Bounds visible = Board.VisibleArea;
        try
        {
            if (extension == ".pdf")
            {
                foreach (int page in pages)
                {
                    byte[] png = PdfPages.RenderPng(content, page);
                    rendered.Add((png, ".png", SizeOf(png), 96.0 / PdfPages.Dpi));
                }
            }
            else
            {
                PixelSize size = SizeOf(content);
                double unit = Math.Min(1 / Board.ViewScale, Math.Min(0.6 * visible.Width / size.Width, 0.6 * visible.Height / size.Height));
                rendered.Add((content, extension, size, unit));
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or PDFtoImage.Exceptions.PdfException)
        {
            StatusText.Text = Format("Insert.Failed", extension, ex.Message);
            return;
        }

        var items = new List<(ImageItem Page, byte[] Content)>();
        double top = visible.Top + (40 / Board.ViewScale);
        foreach ((byte[] bytes, string ext, PixelSize size, double unit) in rendered)
        {
            double width = size.Width * unit, height = size.Height * unit;
            var placement = new Bounds(visible.CenterX - (width / 2), top, visible.CenterX + (width / 2), top + height);
            items.Add((new ImageItem(ItemId.New(), ImageItem.KeyFor(bytes, ext), placement), bytes));
            top += height + PageGap;
        }

        _history.Execute(DocumentCommands.AddPages(items, background));
        Board.EnsureVisible(items[0].Page.Bounds);
        StatusText.Text = Format(background ? "Insert.DoneBackground" : "Insert.Done", items.Count);
        ShowToast();
    }

    private static PixelSize SizeOf(byte[] image)
    {
        using var stream = new MemoryStream(image);
        using var bitmap = new Bitmap(stream);
        return bitmap.PixelSize;
    }
}
