using System.Globalization;
using System.Text;

using Avalonia;
using Avalonia.Media.Imaging;

using MGR.Core.Items;
using MGR.Core.Persistence;

namespace MGR.App.Tests;

/// <summary>PDF ou imagem na lousa: como fundo travado ou como item comum, com escolha de páginas.</summary>
public sealed class InsertDocumentTests
{
    /// <summary>PDF mínimo gerado aqui (sem arquivo de terceiros): páginas de 200 × 300 pontos com um quadrado preto.</summary>
    private static byte[] MakePdf(int pages)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(" ", Enumerable.Range(0, pages).Select(i => $"{3 + (2 * i)} 0 R"))}] /Count {pages} >>",
        };
        for (int i = 0; i < pages; i++)
        {
            const string content = "0 0 0 rg 20 20 100 100 re f";
            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Contents {4 + (2 * i)} 0 R /Resources << >> >>");
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        }

        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        int xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets)
        {
            pdf.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }

    private static string Temp(string extension) => Path.Combine(Path.GetTempPath(), $"mgr-insert-{Guid.NewGuid():N}{extension}");

    [Fact]
    public Task PdfPagesBecomeALockedBackgroundThatSurvivesSaving() =>
        BoardDriver.RunAsync(board =>
        {
            MainWindow window = board.Window;
            string pdf = Temp(".pdf");
            string saved = Temp(".mgrwb");
            try
            {
                File.WriteAllBytes(pdf, MakePdf(3));
                InsertDocumentPanel panel = Assert.IsType<InsertDocumentPanel>(window.OpenInsertPanel(pdf));
                Assert.Same(panel, window.OverlayContent);
                Assert.Contains("3 página", panel.FileText.Text, StringComparison.Ordinal);
                Assert.True(panel.BackgroundOption.IsChecked);

                // Página que não existe: não dá para inserir.
                panel.PagesBox.Text = "1, 4";
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.False(panel.InsertButton.IsEnabled);
                panel.PagesBox.Text = "1, 3";
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Assert.True(panel.InsertButton.IsEnabled);
                panel.Confirm();
                Assert.False(window.IsOverlayOpen);

                List<ImageItem> pages = [.. window.History.Document.Items.OfType<ImageItem>()];
                Assert.Equal(2, pages.Count);
                Assert.All(pages, p => Assert.True(window.History.Document.IsLocked(p.Id)));

                // Tamanho real (200 pontos = 266,7 unidades), uma embaixo da outra.
                Assert.InRange(pages[0].Bounds.Width, 265, 268);
                Assert.True(pages[1].Bounds.Top > pages[0].Bounds.Bottom);

                // O fundo travado não entra na seleção; um passo de desfazer tira as duas páginas.
                window.Board.SelectAll();
                Assert.Empty(window.Board.SelectedItems);

                BoardFile.Save(window.History.Document, saved);
                Assert.Equal(2, BoardFile.Load(saved).Items.OfType<ImageItem>().Count());
                window.History.Undo();
                Assert.Empty(window.History.Document.Items);
            }
            finally
            {
                File.Delete(pdf);
                File.Delete(saved);
            }

            return Task.CompletedTask;
        });

    [Fact]
    public Task AnImageCanGoInAsAnOrdinaryItem() =>
        BoardDriver.RunAsync(board =>
        {
            MainWindow window = board.Window;
            string png = Temp(".png");
            try
            {
                using (var bitmap = new WriteableBitmap(new PixelSize(40, 30), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul))
                {
                    bitmap.Save(png, PngBitmapEncoderOptions.Default);
                }

                InsertDocumentPanel panel = Assert.IsType<InsertDocumentPanel>(window.OpenInsertPanel(png));
                Assert.False(panel.PagesRow.IsVisible);
                panel.ItemOption.IsChecked = true;
                panel.Confirm();

                ImageItem image = Assert.Single(window.History.Document.Items.OfType<ImageItem>());
                Assert.False(window.History.Document.IsLocked(image.Id));
                window.Board.SelectAll();
                Assert.Contains(image.Id, window.Board.SelectedItems);

                // Um arquivo que não é PDF nem imagem não abre a escolha.
                Assert.Null(window.OpenInsertPanel(Temp(".txt")));
            }
            finally
            {
                File.Delete(png);
            }

            return Task.CompletedTask;
        });
}
