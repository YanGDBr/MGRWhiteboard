using System.Globalization;

using Avalonia.Controls;
using Avalonia.Input;

using MGR.Core.Documents;

namespace MGR.App;

/// <summary>
/// Escolha de como trazer um PDF ou uma imagem para a lousa (U14): como fundo travado (o padrão, para resolver por
/// cima de uma lista de exercícios) ou como item comum; num PDF, também quais páginas. Mais de 20 páginas ganham
/// um aviso de que a lousa vai ficar maior.
/// </summary>
public partial class InsertDocumentPanel : UserControl
{
    /// <summary>A partir de quantas páginas avisar do tamanho.</summary>
    public const int ManyPages = 20;

    private readonly int _pageCount;

    // Necessário para o designer visual do Avalonia.
    public InsertDocumentPanel()
        : this("exemplo.pdf", 3)
    {
    }

    /// <param name="fileName">Nome do arquivo escolhido.</param>
    /// <param name="pageCount">Páginas do PDF; nulo para uma imagem.</param>
    public InsertDocumentPanel(string fileName, int? pageCount)
    {
        InitializeComponent();
        _pageCount = pageCount ?? 1;
        FileText.Text = pageCount is { } count ? Format("Insert.PdfInfo", fileName, count) : Format("Insert.ImageInfo", fileName);
        PagesRow.IsVisible = pageCount is not null;
        PagesBox.TextChanged += (_, _) => CheckPages();
        InsertButton.Click += (_, _) => Confirm();
        CancelButton.Click += (_, _) => Close();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Confirm();
                e.Handled = true;
            }
        };
        CheckPages();
    }

    /// <summary>A pessoa confirmou: as páginas escolhidas (índices) e se vão como fundo.</summary>
    public event EventHandler<(IReadOnlyList<int> Pages, bool Background)>? Confirmed;

    public event EventHandler? Closed;

    public void Close() => Closed?.Invoke(this, EventArgs.Empty);

    /// <summary>Páginas escolhidas agora (nulo se o texto não vale).</summary>
    internal IReadOnlyList<int>? ChosenPages => PageRange.Parse(PagesBox.Text, _pageCount);

    internal void Confirm()
    {
        if (ChosenPages is not { } pages)
        {
            CheckPages();
            return;
        }

        Confirmed?.Invoke(this, (pages, BackgroundOption.IsChecked == true));
    }

    private void CheckPages()
    {
        IReadOnlyList<int>? pages = ChosenPages;
        InsertButton.IsEnabled = pages is not null;
        PagesWarning.Text = pages is null ? Format("Insert.PagesInvalid", _pageCount)
            : pages.Count > ManyPages ? Format("Insert.ManyPages", pages.Count)
            : string.Empty;
    }

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Avalonia.Application.Current?.FindResource(key) as string ?? key, args);
}
