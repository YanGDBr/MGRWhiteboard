using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using MGR.Core.Search;

namespace MGR.App;

/// <summary>
/// Busca na lousa (U15): Ctrl+F abre a barra no topo; os resultados ficam realçados e Enter / Shift+Enter (ou as
/// setas) passam de um para outro, levando a vista até ele. Esc fecha e tira o realce.
/// </summary>
public partial class MainWindow
{
    private IReadOnlyList<SearchHit> _searchResults = [];
    private int _searchIndex = -1;

    /// <summary>Resultados da busca atual (para os testes).</summary>
    internal IReadOnlyList<SearchHit> SearchResults => _searchResults;

    internal int SearchIndex => _searchIndex;

    private void SetUpSearch()
    {
        SearchBox.TextChanged += (_, _) => RunSearch(keepPosition: false);
        MatchCaseButton.IsCheckedChanged += (_, _) => RunSearch(keepPosition: false);
        SearchNextButton.Click += (_, _) => StepSearch(1);
        SearchPrevButton.Click += (_, _) => StepSearch(-1);
        SearchCloseButton.Click += (_, _) => CloseSearch();
        SearchBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter:
                    StepSearch(e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -1 : 1);
                    e.Handled = true;
                    break;
                case Key.Escape:
                    CloseSearch();
                    e.Handled = true;
                    break;
            }
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>Abre a barra de busca (ou volta para ela) com o texto selecionado para digitar por cima.</summary>
    internal void OpenSearch()
    {
        SearchPanel.IsVisible = true;
        PalettePanel.IsVisible = false;
        SearchBox.Focus();
        SearchBox.SelectAll();
        RunSearch(keepPosition: true);
    }

    internal void CloseSearch()
    {
        SearchPanel.IsVisible = false;
        _searchResults = [];
        _searchIndex = -1;
        Board.ShowSearchHits([], -1, move: false);
        Board.Focus();
    }

    /// <summary>Procura de novo (texto ou lousa mudaram); o primeiro resultado vira o atual.</summary>
    internal void RunSearch(bool keepPosition)
    {
        if (!SearchPanel.IsVisible)
        {
            return;
        }

        _searchResults = BoardSearch.Find(_history.Document, SearchBox.Text ?? string.Empty, MatchCaseButton.IsChecked == true);
        _searchIndex = _searchResults.Count == 0 ? -1 : keepPosition ? Math.Clamp(_searchIndex, 0, _searchResults.Count - 1) : 0;

        // A lousa mudou com a busca aberta: o realce acompanha, sem mexer na vista enquanto a pessoa escreve.
        ShowSearchResults(move: !keepPosition);
    }

    /// <summary>Vai para o próximo (1) ou o anterior (-1), dando a volta no fim.</summary>
    internal void StepSearch(int step)
    {
        if (_searchResults.Count == 0)
        {
            return;
        }

        _searchIndex = ((_searchIndex + step) % _searchResults.Count + _searchResults.Count) % _searchResults.Count;
        ShowSearchResults(move: true);
    }

    private void ShowSearchResults(bool move)
    {
        bool typed = BoardSearch.Normalize(SearchBox.Text ?? string.Empty).Length > 0;
        SearchCount.Text = !typed ? string.Empty
            : _searchResults.Count == 0 ? Text("Search.None")
            : Format("Search.Count", _searchIndex + 1, _searchResults.Count);
        Board.ShowSearchHits([.. _searchResults.Select(r => r.Area)], _searchIndex, move);
    }
}
