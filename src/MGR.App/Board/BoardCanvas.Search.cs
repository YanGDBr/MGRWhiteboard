using Avalonia;
using Avalonia.Media;

namespace MGR.App.Board;

/// <summary>Realce dos resultados da busca (Ctrl+F): todos em tom claro, o atual com contorno forte.</summary>
public partial class BoardCanvas
{
    private IReadOnlyList<MGR.Core.Geometry.Bounds> _searchHits = [];
    private int _currentSearchHit = -1;

    /// <summary>Áreas realçadas pela busca (vazio tira o realce).</summary>
    internal IReadOnlyList<MGR.Core.Geometry.Bounds> SearchHits => _searchHits;

    internal int CurrentSearchHit => _currentSearchHit;

    /// <summary>Realça as áreas; com <paramref name="move"/>, leva a vista até a atual.</summary>
    internal void ShowSearchHits(IReadOnlyList<MGR.Core.Geometry.Bounds> hits, int current, bool move)
    {
        _searchHits = hits ?? [];
        _currentSearchHit = current;
        if (move && current >= 0 && current < _searchHits.Count)
        {
            CenterOn(_searchHits[current]);
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Leva a área para o meio da tela sem mudar o zoom; só afasta se ela não couber. Uma área já inteira na tela fica
    /// onde está.
    /// </summary>
    private void CenterOn(MGR.Core.Geometry.Bounds area)
    {
        MGR.Core.Geometry.Bounds visible = VisibleArea;
        if (visible.Contains(area.Left, area.Top) && visible.Contains(area.Right, area.Bottom))
        {
            return;
        }

        if (area.Width > visible.Width * 0.9 || area.Height > visible.Height * 0.9)
        {
            EnsureVisible(area);
            return;
        }

        Point center = _viewport.ToScreen(new Point(area.CenterX, area.CenterY));
        _viewport.PanByScreen(new Vector((Bounds.Width / 2) - center.X, (Bounds.Height / 2) - center.Y));
        AfterZoom();
    }

    private void DrawSearchHits(DrawingContext context)
    {
        if (_searchHits.Count == 0)
        {
            return;
        }

        Color accent = ThemeColor("Accent.Color", Color.FromRgb(0x1E, 0x88, 0xE5));
        var fill = new SolidColorBrush(accent, 0.16);
        var outline = new Pen(new SolidColorBrush(accent), 2 / _viewport.Scale);
        double pad = 6 / _viewport.Scale;
        for (int i = 0; i < _searchHits.Count; i++)
        {
            MGR.Core.Geometry.Bounds hit = _searchHits[i];
            var rect = new Rect(hit.Left - pad, hit.Top - pad, hit.Width + (2 * pad), hit.Height + (2 * pad));
            context.DrawRectangle(fill, i == _currentSearchHit ? outline : null, rect, 4 / _viewport.Scale, 4 / _viewport.Scale);
        }
    }
}
