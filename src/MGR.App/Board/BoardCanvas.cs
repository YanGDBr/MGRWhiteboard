using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

using MGR.Core.Commands;
using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;
using MGR.Recognition;
using MGR.Recognition.Geometry;
using MGR.Rendering;
using MGR.Rendering.Handwriting;

namespace MGR.App.Board;

/// <summary>O que a roda do mouse faz na lousa.</summary>
public enum WheelAction
{
    /// <summary>Rola a lousa (Ctrl + roda dá zoom), como no AFFiNE.</summary>
    Scroll,

    /// <summary>Dá zoom no ponto do mouse.</summary>
    Zoom,
}

/// <summary>
/// Superfície da lousa infinita: desenha traços e expressões convertidas e trata caneta,
/// borracha, navegação (espaço + arrastar, botão do meio, roda do mouse) e atalhos.
/// </summary>
public sealed partial class BoardCanvas : Control
{
    private const double EraserRadius = 8;

    private readonly Viewport _viewport = new();
    private FormulaPainter _painter = new(TranscriptionLook.Default);
    private readonly Dictionary<ItemId, (TextItem Item, MathLayout? Layout)> _formulaCache = [];
    private readonly Dictionary<Guid, (MathLayout Layout, double FontSize)> _layoutCache = [];
    private readonly List<InkPoint> _currentPoints = [];
    private readonly HashSet<StrokeId> _erasing = [];
    private readonly HashSet<StrokeId> _selection = [];
    private readonly HashSet<ItemId> _selectedItems = [];
    // Caches pela instância: traços e itens são imutáveis, e desfazer + editar pode repetir a versão
    // com conteúdo diferente.
    private readonly Dictionary<StrokeId, (Stroke Stroke, StreamGeometry Geometry)> _geometryCache = [];
    private readonly HashSet<ItemId> _erasingItems = [];
    private readonly Dictionary<string, Avalonia.Media.Imaging.Bitmap> _bitmaps = new(StringComparer.Ordinal);
    private bool _resizing;
    private Point _resizeAnchor;
    private double _resizeScale = 1;
    private Point _lastPointerBoard;
    /// <summary>Pedaços desenhados há pouco com a ferramenta de formas (retas reconhecidas ou traços soltos).</summary>
    private readonly List<SketchPiece> _recentSketch = [];

    private sealed record SketchPiece(ItemId? Item, StrokeId? Stroke, List<InkPoint> Points, long EndTimeMs);
    private const long ShapeJoinMs = 3000;
    private const double MinShapeConfidence = 0.5;
    private readonly List<Point> _lasso = [];
    private bool _lassoing;
    private bool _dragging;
    private Point _dragStart;
    private Vector _dragOffset;

    private CommandHistory? _history;
    private RecognitionCoordinator? _recognition;
    private bool _drawing;
    private IPointer? _gesturePointer;
    private bool _erasingNow;
    private bool _panning;
    private bool _spaceHeld;
    private Point _lastPanPoint;

    public BoardCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public BoardTool Tool
    {
        get => _tool;
        set
        {
            if (_tool != value)
            {
                _recentSketch.Clear();
            }

            _tool = value;
            UpdateCursor();
        }
    }

    private BoardTool _tool = BoardTool.FormulaPen;

    /// <summary>Mão aberta com a ferramenta Mão ou com Espaço segurado; senão, a cruz de desenhar.</summary>
    private void UpdateCursor() =>
        Cursor = new Cursor(_tool == BoardTool.Hand || _spaceHeld ? StandardCursorType.Hand : StandardCursorType.Cross);

    /// <summary>Liga a lousa a um documento; ao trocar de documento, desliga-se do anterior.</summary>
    public void Attach(CommandHistory history, RecognitionCoordinator recognition)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(recognition);
        if (_history is not null)
        {
            _history.Document.Changed -= OnDocumentChanged;
        }

        if (_recognition is not null)
        {
            _recognition.SuggestionsChanged -= OnDocumentChanged;
            _recognition.Converted -= BeginConversion;
        }

        StopConversion();
        _recentSketch.Clear();
        _history = history;
        _recognition = recognition;
        _layoutCache.Clear();
        _erasing.Clear();
        _erasingItems.Clear();
        _selection.Clear();
        _selectedItems.Clear();
        _revealedCovers.Clear();
        _bitmaps.Clear();
        _geometryCache.Clear();
        _formulaCache.Clear();
        _currentPoints.Clear();
        _drawing = false;
        history.Document.Changed += OnDocumentChanged;
        recognition.SuggestionsChanged += OnDocumentChanged;
        recognition.Converted += BeginConversion;
        InvalidateVisual();
    }

    private void OnDocumentChanged(object? sender, EventArgs e) => InvalidateVisual();

    private BoardDocument? Document => _history?.Document;

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private IBrush Background => new SolidColorBrush(PaperOverride ?? ThemeColor("Board.BackgroundColor", IsDark ? Color.FromRgb(0x14, 0x14, 0x14) : Color.FromRgb(0xFA, 0xFA, 0xFA)));

    /// <summary>Cor do tema atual (Assets/Theme.axaml), ou a reserva se o recurso não existir.</summary>
    private Color ThemeColor(string key, Color fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out object? value) && value is Color color ? color : fallback;

    /// <summary>Escala da lousa mudou (zoom pela roda ou pelos botões).</summary>
    public event EventHandler? ScaleChanged;

    /// <summary>Zoom em torno do centro da área visível.</summary>
    public void ZoomBy(double factor)
    {
        _viewport.ZoomAt(new Point(Bounds.Width / 2, Bounds.Height / 2), factor);
        AfterZoom();
    }

    /// <summary>Volta a 100%, mantendo o centro da área visível.</summary>
    public void ResetZoom() => ZoomBy(1 / _viewport.Scale);

    /// <summary>Enquadra tudo o que há na lousa (sem passar de 100%); lousa vazia volta a 100%.</summary>
    public void FitToContent()
    {
        BoardDocument? document = Document;
        MGR.Core.Geometry.Bounds content = document is null ? MGR.Core.Geometry.Bounds.Empty : document.Strokes.Select(s => s.Bounds)
            .Concat(document.Expressions.Select(e => e.InkBounds))
            .Concat(document.Items.Select(i => i.Bounds))
            .Aggregate(MGR.Core.Geometry.Bounds.Empty, (all, b) => all.Union(b));
        if (content.IsEmpty)
        {
            ResetZoom();
            return;
        }

        _viewport.Fit(new Rect(content.Left, content.Top, Math.Max(1, content.Width), Math.Max(1, content.Height)), Bounds.Size, FitMargin);
        AfterZoom();
    }

    private const double FitMargin = 80;

    /// <summary>Afasta a vista só se a área não couber inteira na tela (sem mexer quando já está visível).</summary>
    internal void EnsureVisible(MGR.Core.Geometry.Bounds area)
    {
        MGR.Core.Geometry.Bounds visible = VisibleArea;
        if (area.IsEmpty || (visible.Contains(area.Left, area.Top) && visible.Contains(area.Right, area.Bottom)))
        {
            return;
        }

        _viewport.Fit(new Rect(area.Left, area.Top, Math.Max(1, area.Width), Math.Max(1, area.Height)), Bounds.Size, FitMargin);
        AfterZoom();
    }

    private void AfterZoom()
    {
        _pattern = null;
        ScaleChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>
    /// Como as expressões convertidas aparecem: escrita à mão (e a caneta) ou tipográfica (a fonte e o estilo
    /// das letras). Só a aparência muda; a árvore da expressão continua a mesma.
    /// </summary>
    public void UseTranscription(TranscriptionLook look)
    {
        if (_painter.Look == look)
        {
            return;
        }

        _painter = new FormulaPainter(look);
        _layoutCache.Clear();
        _formulaCache.Clear();
        InvalidateVisual();
    }

    /// <summary>
    /// Cor e espessura dos próximos traços e formas. A cor padrão é a "tinta", que acompanha o tema
    /// (escura no claro, clara no escuro); as outras cores são desenhadas como foram escolhidas.
    /// </summary>
    public StrokeStyle PenStyle { get; set; } = StrokeStyle.Default;

    /// <summary>Cor (translúcida) e espessura do marca-texto.</summary>
    public StrokeStyle HighlighterStyle { get; set; } = new(HighlighterDefaults.Color, HighlighterDefaults.Width);

    /// <summary>Estilo dos traços da ferramenta atual.</summary>
    private StrokeStyle ActiveStyle => Tool == BoardTool.Highlighter ? HighlighterStyle : PenStyle;

    private IBrush InkBrush => Brush(IsDark ? Color.FromRgb(0xE8, 0xEB, 0xF2) : Color.FromRgb(0x1F, 0x24, 0x30));

    private IBrush MutedBrush => Brush(IsDark ? Color.FromArgb(0x99, 0xE8, 0xEB, 0xF2) : Color.FromArgb(0x88, 0x1F, 0x24, 0x30));

    // Um pincel imutável por cor, reaproveitado entre quadros (antes, cada traço criava um pincel por quadro).
    private readonly Dictionary<Color, IImmutableBrush> _brushes = [];

    private IImmutableBrush Brush(Color color)
    {
        if (!_brushes.TryGetValue(color, out IImmutableBrush? brush))
        {
            brush = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(color);
            _brushes[color] = brush;
        }

        return brush;
    }

    /// <summary>Destaque de seleção e prévias: o azul do tema (Assets/Theme.axaml).</summary>
    private IBrush AccentBrush => Brush(ThemeColor("Accent.Color", IsDark ? Color.FromRgb(0x4A, 0xA8, 0xF0) : Color.FromRgb(0x1E, 0x88, 0xE5)));

    /// <summary>Destaque de seleção de um marca-texto: o azul do tema, translúcido como o marca-texto.</summary>
    private IBrush TranslucentAccentBrush => new SolidColorBrush(ThemeColor("Accent.Color", Color.FromRgb(0x1E, 0x88, 0xE5)), 0.45);

    /// <summary>Âmbar das sugestões em dúvida: diferente da seleção, para indicar que falta confirmar.</summary>
    private static readonly Color DoubtColor = Color.FromRgb(0xE8, 0xA3, 0x3D);

    /// <summary>A lousa e tudo o que está nela (o laser vem por cima, em Render).</summary>
    private void RenderBoard(DrawingContext context)
    {
        context.FillRectangle(Background, new Rect(Bounds.Size));
        DrawBackgroundPattern(context);
        BoardDocument? document = Document;
        if (document is null)
        {
            return;
        }

        using (context.PushTransform(_viewport.Transform))
        {
            // Só o que aparece na tela (com folga) é desenhado; o selecionado sempre, porque pode estar sendo arrastado.
            Bounds onScreen = VisibleArea.Inflate(64 / _viewport.Scale);
            foreach (BoardItem item in document.Items)
            {
                if (!_selectedItems.Contains(item.Id) && !item.Bounds.Intersects(onScreen))
                {
                    continue;
                }

                if (_selectedItems.Contains(item.Id))
                {
                    using (context.PushTransform(PreviewMatrix))
                    {
                        DrawItem(context, item, document, AccentBrush);
                    }
                }
                else
                {
                    DrawItem(context, item, document, _erasingItems.Contains(item.Id) ? MutedBrush : null);
                }
            }

            // O marca-texto fica por baixo da escrita: primeiro os traços dele, depois os outros.
            Bounds visible = VisibleArea.Inflate(32 / _viewport.Scale);
            List<Stroke> visibleStrokes = [.. document.StrokesIntersecting(visible).Where(s => document.ExpressionFor(s.Id) is null && !HiddenByReplay(s.Id))];
            foreach (Stroke stroke in visibleStrokes.Where(s => s.Kind == StrokeKind.Highlighter).Concat(visibleStrokes.Where(s => s.Kind != StrokeKind.Highlighter)))
            {
                if (_partialPieces.TryGetValue(stroke.Id, out List<System.Collections.Immutable.ImmutableArray<InkPoint>>? pieces))
                {
                    DrawPieces(context, stroke, pieces);
                }
                else if (_selection.Contains(stroke.Id))
                {
                    using (context.PushTransform(PreviewMatrix))
                    {
                        DrawCachedStroke(context, stroke, stroke.Kind == StrokeKind.Highlighter ? TranslucentAccentBrush : AccentBrush);
                    }
                }
                else
                {
                    DrawCachedStroke(context, stroke, _erasing.Contains(stroke.Id) ? MutedBrush : BrushFor(stroke.Style));
                }
            }

            foreach (ConvertedExpression expression in document.Expressions)
            {
                if (_replay is not null && expression.Strokes.Any(HiddenByReplay))
                {
                    continue;
                }

                bool selected = expression.Strokes.Overlaps(_selection);
                if (!selected && !DrawnBounds(expression).Intersects(onScreen))
                {
                    continue;
                }

                if (selected)
                {
                    using (context.PushTransform(PreviewMatrix))
                    {
                        DrawExpression(context, expression, AccentBrush);
                    }
                }
                else
                {
                    DrawExpression(context, expression);
                }
            }

            DrawReplay(context);
            DrawCircuitPreview(context, document);
            DrawChemistryPreview(context, document);
            DrawCovers(context, document);
            DrawLinkBadges(context, document);
            DrawLockBadges(context, document);
            DrawSearchHits(context);
            DrawSelectionChrome(context);
            DrawGuides(context);
            DrawEraserCursor(context);
            DrawSolidPreview(context);
            DrawShapePreview(context);

            if (_recognition is not null)
            {
                foreach (RecognizedExpression suggestion in _recognition.Suggestions)
                {
                    DrawSuggestion(context, suggestion, document);
                }
            }

            if (_drawing && _currentPoints.Count > 0)
            {
                // Traço em andamento: contorno liso ainda aberto no fim.
                StreamGeometry current = Tool == BoardTool.Highlighter
                    ? InkGeometry.Build(_currentPoints, InkGeometry.HighlighterOptions(HighlighterStyle.Width, finished: false))
                    : InkGeometry.Build(_currentPoints, PenStyle.Width, finished: false, InkLook, Stabilizer, InkCurve);
                context.DrawGeometry(BrushFor(ActiveStyle), null, current);
            }
        }
    }

    public override void Render(DrawingContext context)
    {
        RenderBoard(context);
        DrawLaser(context);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        TabletInput.PrioritizePen(_gesturePointer, e.Pointer);
        if (TabletInput.BlockTouch(this, e.Pointer) || _gesturePointer is not null)
        {
            e.Handled = true;
            return;
        }

        Focus();
        PointerPoint contact = e.GetCurrentPoint(this);
        PointerPointProperties properties = contact.Properties;
        Point screen = contact.Position;
        _doubtClick = null;

        // A borracha física vale só durante o contato, mesmo se outra ferramenta estiver selecionada.
        if (TabletInput.IsEraser(contact) && Document is not null)
        {
            _gesturePointer = e.Pointer;
            e.Pointer.Capture(this);
            BeginErasing(_viewport.ToBoard(screen));
            e.Handled = true;
            return;
        }

        if (properties.IsMiddleButtonPressed || ((_spaceHeld || Tool == BoardTool.Hand) && properties.IsLeftButtonPressed))
        {
            if (Tool == BoardTool.Hand && !_spaceHeld && !properties.IsMiddleButtonPressed)
            {
                BeginDoubtClick(e, screen);
            }

            _panning = true;
            _lastPanPoint = screen;
            _gesturePointer = e.Pointer;
            e.Pointer.Capture(this);
            return;
        }

        if ((properties.IsRightButtonPressed || properties.IsBarrelButtonPressed) && Document is not null)
        {
            RequestSymbolContext(_viewport.ToBoard(screen));
            e.Handled = true;
            return;
        }

        if ((!properties.IsLeftButtonPressed && e.Pointer.Type != PointerType.Pen) || Document is null)
        {
            return;
        }

        Point board = _viewport.ToBoard(screen);
        _gesturePointer = e.Pointer;
        e.Pointer.Capture(this);
        _lastPointerBoard = board;
        if (Tool == BoardTool.Laser)
        {
            BeginLaser(screen);
            return;
        }

        if (PressLink(Document, board) || PressCover(Document, board))
        {
            e.Handled = true;
            return;
        }

        if (Tool is BoardTool.Text or BoardTool.TypedFormula)
        {
            // Clicar num texto ou numa fórmula digitada edita o item, cada um no seu modo.
            TextItem? hit = Document?.Items.OfType<TextItem>().LastOrDefault(t => t.Placement.Inflate(4 / _viewport.Scale).Contains(board.X, board.Y));
            TextRequested?.Invoke(this, new TextRequestEventArgs(board, hit, hit?.IsFormula ?? Tool == BoardTool.TypedFormula));
            e.Handled = true;
            return;
        }

        if (Tool == BoardTool.Circuit)
        {
            PressCircuit(Document!, board);
            InvalidateVisual();
            return;
        }

        if (Tool == BoardTool.Chemistry)
        {
            PressChemistry(Document!, board);
            InvalidateVisual();
            return;
        }

        if (Tool == BoardTool.Solids)
        {
            BeginSolid(SnapToGrid(board, e.KeyModifiers.HasFlag(KeyModifiers.Alt)));
            return;
        }

        if ((Tool == BoardTool.Shapes && ShapePreset != ShapePreset.Freehand) || Tool == BoardTool.Physics)
        {
            BeginShape(SnapToGrid(board, e.KeyModifiers.HasFlag(KeyModifiers.Alt)));
            return;
        }

        if (Tool.IsSelecting())
        {
            Bounds selected = SelectionBounds();
            bool additive = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            if (HasSelection && RotateHandle(selected).Inflate(3 / _viewport.Scale).Contains(board.X, board.Y))
            {
                BeginRotation(selected, board);
            }
            else if (HasSelection && ResizeHandle(selected).Contains(board.X, board.Y))
            {
                _resizing = true;
                _resizeAnchor = new Point(selected.Left, selected.Top);
                _dragStart = board;
                _resizeScale = 1;
            }
            else if (!additive && HasSelection && selected.Inflate(6 / _viewport.Scale).Contains(board.X, board.Y) && !PicksOutsideSelection(board))
            {
                _dragging = true;
                _dragStart = board;
                _dragOffset = default;
            }
            else if (!additive && Document is { } pickDocument && SelectAt(pickDocument, board, additive: false))
            {
                // Clicou num objeto: ele fica selecionado e já pode ser arrastado no mesmo gesto.
                _dragging = true;
                _dragStart = board;
                _dragOffset = default;
            }
            else if (additive && Document is { } addDocument && SelectAt(addDocument, board, additive: true))
            {
                // Shift + clique põe ou tira o objeto da seleção.
            }
            else
            {
                // Laço (com Shift, soma ao que já estava selecionado).
                if (!additive)
                {
                    _selection.Clear();
                    _selectedItems.Clear();
                }

                _lasso.Clear();
                _lasso.Add(board);
                _lassoing = true;
            }

            if (!additive && (_dragging || _lassoing))
            {
                BeginDoubtClick(e, screen);
            }

            InvalidateVisual();
            return;
        }

        if (Tool == BoardTool.Eraser)
        {
            BeginErasing(board);
            return;
        }

        _recognition?.OnStrokeStarting(board.X, board.Y, CurrentKind);
        _drawing = true;
        _currentPoints.Clear();
        _currentPoints.Add(new InkPoint(board.X, board.Y, (long)e.Timestamp,
            TabletInput.Pressure(contact, TabletInput.UsePressure(this, e.Pointer))));
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (e.Pointer != _gesturePointer)
        {
            return;
        }

        // Uma troca de janela ou desconexão da mesa não pode deixar a ponta pressionada.
        _gesturePointer = null;
        _doubtClick = null;
        _panning = _dragging = _rotating = _resizing = _lassoing = _lasering = false;
        _placingShape = _placingSolid = _erasingNow = false;
        _dragOffset = default;
        _guides.Clear();
        _lasso.Clear();
        _erasing.Clear();
        _erasingItems.Clear();
        _partialPieces.Clear();
        if (_drawing)
        {
            _currentPoints.Clear();
            _drawing = false;
            _recognition?.OnStrokeEnded();
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Shift segurado enquanto desenha: o traço vira uma reta do ponto inicial até o mouse, presa a
    /// ângulos de 15° (horizontal, vertical, 45°...). Soltar o Shift continua à mão a partir do fim da reta.
    /// </summary>
    private void DrawStraight(Point to, long timestamp, float? pressure)
    {
        InkPoint start = _currentPoints[0];
        double dx = to.X - start.X, dy = to.Y - start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        double step = Math.PI / 12;
        double angle = Math.Round(Math.Atan2(dy, dx) / step) * step;
        double along = length * Math.Cos(Math.Atan2(dy, dx) - angle);
        int count = Math.Max(1, (int)Math.Ceiling(along / (2 / _viewport.Scale)));
        long time = Math.Max(start.TimestampMs + 1, timestamp);
        var end = new InkPoint(to.X, to.Y, time, pressure);
        _currentPoints.RemoveRange(1, _currentPoints.Count - 1);
        for (int i = 1; i <= count; i++)
        {
            double t = (double)i / count;
            _currentPoints.Add(new InkPoint(
                start.X + (along * t * Math.Cos(angle)),
                start.Y + (along * t * Math.Sin(angle)),
                start.TimestampMs + (long)((time - start.TimestampMs) * t), start.PressureTowards(end, t)));
        }

        InvalidateVisual();
    }

    /// <summary>
    /// Acrescenta ao traço os pontos intermediários que o sistema juntou neste evento: com o mouse
    /// rápido, um evento pode trazer vários pontos, e só o último deixaria o traço anguloso. Os
    /// horários são distribuídos entre o ponto anterior e o deste evento.
    /// </summary>
    private void AddDrawnPoints(PointerEventArgs e)
    {
        IReadOnlyList<PointerPoint> points = e.GetIntermediatePoints(this);
        double minStep = 0.75 / _viewport.Scale;
        long previousTime = _currentPoints[^1].TimestampMs;
        long time = Math.Max(previousTime, (long)e.Timestamp);
        bool added = false;
        for (int i = 0; i < points.Count; i++)
        {
            Point at = _viewport.ToBoard(points[i].Position);
            InkPoint last = _currentPoints[^1];
            if (Math.Abs(at.X - last.X) + Math.Abs(at.Y - last.Y) >= minStep)
            {
                long stamp = previousTime + ((time - previousTime) * (i + 1) / points.Count);
                _currentPoints.Add(new InkPoint(at.X, at.Y, stamp, TabletInput.Pressure(points[i], last.Pressure.HasValue)));
                added = true;
            }
        }

        if (added)
        {
            InvalidateVisual();
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if ((_gesturePointer is not null && e.Pointer != _gesturePointer)
            || (_gesturePointer is null && TabletInput.BlockTouch(this, e.Pointer)))
        {
            return;
        }

        Point screen = e.GetPosition(this);
        TrackDoubtClick(e, screen);
        if (_panning)
        {
            PanBy(screen - _lastPanPoint);
            _lastPanPoint = screen;
            return;
        }

        if (_lasering)
        {
            AddLaserPoint(screen);
            return;
        }

        Point board = _viewport.ToBoard(screen);
        if (_lassoing)
        {
            if (Tool == BoardTool.Select)
            {
                // Selecionar: o contorno é o retângulo entre o ponto inicial e o atual.
                Point start = _lasso[0];
                _lasso.Clear();
                _lasso.AddRange([start, new Point(board.X, start.Y), board, new Point(start.X, board.Y)]);
            }
            else
            {
                _lasso.Add(board);
            }

            InvalidateVisual();
            return;
        }

        _lastPointerBoard = board;
        if (_erasingNow)
        {
            EraseAt(_eraserLast, board);
            _eraserLast = board;
            return;
        }

        if (MoveCircuit(board) || MoveChemistry(board))
        {
            return;
        }

        bool noSnap = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (_placingSolid)
        {
            _solidEnd = SnapToGrid(board, noSnap);
            InvalidateVisual();
            return;
        }

        if (_placingShape)
        {
            _shapeEnd = SnapToGrid(board, noSnap);
            InvalidateVisual();
            return;
        }

        if (_rotating)
        {
            UpdateRotation(board, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            return;
        }

        if (_dragging)
        {
            _dragOffset = _history is { } dragHistory ? SnapDrag(dragHistory.Document, board - _dragStart, noSnap) : board - _dragStart;
            InvalidateVisual();
            return;
        }

        if (_resizing)
        {
            Vector start = _dragStart - _resizeAnchor;
            Vector now = board - _resizeAnchor;
            double lengthSquared = (start.X * start.X) + (start.Y * start.Y);
            _resizeScale = lengthSquared <= double.Epsilon ? 1 : Math.Clamp(((now.X * start.X) + (now.Y * start.Y)) / lengthSquared, 0.1, 10);
            InvalidateVisual();
            return;
        }

        if (_drawing)
        {
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                DrawStraight(board, (long)e.Timestamp, TabletInput.Pressure(e.GetCurrentPoint(this), _currentPoints[0].Pressure.HasValue));
            }
            else
            {
                AddDrawnPoints(e);
            }
        }
        else if (Tool == BoardTool.Eraser)
        {
            // O círculo da borracha acompanha o mouse.
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Pointer != _gesturePointer)
        {
            return;
        }

        _gesturePointer = null;
        DoubtTarget? doubt = FinishDoubtClick(e);
        // Um toque rápido da caneta pode trazer a última posição apenas ao levantar
        // a ponta, quando o sensor já informa pressão zero.
        if (e.Pointer.Type == PointerType.Pen)
        {
            Point end = _viewport.ToBoard(e.GetPosition(this));
            if (_drawing && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                InkPoint last = _currentPoints[^1];
                if (Math.Abs(end.X - last.X) + Math.Abs(end.Y - last.Y) >= 0.75 / _viewport.Scale)
                {
                    _currentPoints.Add(new InkPoint(end.X, end.Y, Math.Max(last.TimestampMs, (long)e.Timestamp), last.Pressure));
                }
            }
            else if (_erasingNow && end != _eraserLast)
            {
                EraseAt(_eraserLast, end);
            }
        }

        e.Pointer.Capture(null);
        if (_panning)
        {
            _panning = false;
            RequestDoubtPanel(doubt);
            return;
        }

        if (_lasering)
        {
            EndLaser();
            return;
        }

        if (_history is null)
        {
            return;
        }

        if (_erasingNow)
        {
            _erasingNow = false;
            FinishErasing(_history.Document);
            InvalidateVisual();
            return;
        }

        if (_placingSolid)
        {
            FinishSolid(_history);
            InvalidateVisual();
            return;
        }

        if (ReleaseCircuit(_history.Document) || ReleaseChemistry(_history.Document))
        {
            return;
        }

        if (_placingShape)
        {
            FinishShape(_history);
            InvalidateVisual();
            return;
        }

        if (_drawing)
        {
            _drawing = false;
            // A média de cinco eventos achatava os cantos em desenhos rápidos. O ajustador de
            // formas filtra por distância e precisa das pontas originais, mesmo em traços curtos.
            List<InkPoint> drawn = Tool is BoardTool.Shapes or BoardTool.ShapePen ? [.. _currentPoints] : Smooth(_currentPoints);
            _currentPoints.Clear();
            if (Tool is BoardTool.Shapes or BoardTool.ShapePen)
            {
                AddShapeOrInk(drawn);
                _recognition?.OnStrokeEnded();
                InvalidateVisual();
                return;
            }

            Stroke stroke = Stroke.Create(drawn, CurrentKind, ActiveStyle);
            _history.Execute(DocumentCommands.AddStroke(stroke));
            if (stroke.Kind == StrokeKind.Formula)
            {
                _recognition?.OnFormulaStrokeAdded(stroke);
            }
            else
            {
                _recognition?.OnStrokeEnded();
            }
        }
        else if (_lassoing)
        {
            _lassoing = false;
            SelectInsideLasso(_history.Document);
            _lasso.Clear();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
        else if (_rotating)
        {
            FinishRotation();
        }
        else if (_dragging)
        {
            _dragging = false;
            _guides.Clear();
            Vector offset = doubt is null ? _dragOffset : default;
            _dragOffset = default;
            _history.Execute(DocumentCommands.TransformSelection(
                _history.Document, _selection, _selectedItems, Transform2D.Translation(offset.X, offset.Y), "Mover"));
            if (offset.Length > 0)
            {
                SelectionMoved?.Invoke(this, EventArgs.Empty);
            }
        }
        else if (_resizing)
        {
            _resizing = false;
            double scale = _resizeScale;
            _resizeScale = 1;
            _history.Execute(DocumentCommands.TransformSelection(
                _history.Document, _selection, _selectedItems, Transform2D.ScaleAbout(_resizeAnchor.X, _resizeAnchor.Y, scale, scale), "Redimensionar"));
        }

        InvalidateVisual();
        RequestDoubtPanel(doubt);
    }

    /// <summary>Roda do mouse (e o touchpad): rola a lousa, ou dá zoom se a pessoa preferir.</summary>
    public WheelAction WheelAction { get; set; } = WheelAction.Scroll;

    /// <summary>Quanto a lousa anda, em pixels da tela, a cada dente da roda.</summary>
    private const double WheelStep = 60;

    /// <summary>
    /// Rolar: a roda move a lousa na vertical; com Shift, na horizontal; o touchpad, nas duas direções.
    /// Ctrl + roda (e a pinça do touchpad, que chega assim) dá zoom no ponto do mouse. Na opção Zoom, a
    /// roda sozinha dá zoom, como antes.
    /// </summary>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (WheelAction == WheelAction.Zoom || e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _viewport.ZoomAt(e.GetPosition(this), Math.Pow(1.12, e.Delta.Y * WheelFactor));
            AfterZoom();
        }
        else
        {
            Vector delta = e.KeyModifiers.HasFlag(KeyModifiers.Shift) && e.Delta.X == 0
                ? new Vector(e.Delta.Y, 0)
                : new Vector(e.Delta.X, e.Delta.Y);
            PanBy(delta * WheelStep * WheelFactor);
        }

        e.Handled = true;
    }

    /// <summary>Move a lousa pelo deslocamento dado em pixels da tela (positivo: o conteúdo vai para a direita e para baixo).</summary>
    internal event EventHandler? ViewPanned;

    public void PanBy(Vector screenDelta)
    {
        _viewport.PanByScreen(screenDelta);
        ViewPanned?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    /// <summary>Canto superior esquerdo da área visível, em coordenadas da lousa (para os testes).</summary>
    internal Point ViewOrigin => _viewport.Origin;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (HasSelection && _history is not null && e.Key is Key.Delete or Key.Back)
        {
            _history.Execute(DocumentCommands.EraseSelection(_history.Document, _selection, _selectedItems));
            _selection.Clear();
            _selectedItems.Clear();
            InvalidateVisual();
            SelectionChanged?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape && HasSelection)
        {
            ClearSelection();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Space)
        {
            _spaceHeld = true;
            UpdateCursor();
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _spaceHeld = false;
            UpdateCursor();
            e.Handled = true;
        }
    }

    private void RequestSymbolContext(Point board)
    {
        if (Document is { } linkDocument && LinkAt(linkDocument, board) is { } link)
        {
            LinkContextRequested?.Invoke(this, link);
            return;
        }

        if (Document is { } circuitDocument && !HasSelection && (RequestCircuitContext(circuitDocument, board) || RequestChemistryContext(circuitDocument, board)))
        {
            return;
        }

        // Dentro da seleção, o clique direito abre o menu da seleção (emoldurar, copiar, apagar...).
        if (HasSelection && SelectionBounds().Inflate(6 / _viewport.Scale).Contains(board.X, board.Y))
        {
            SelectionContextRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        double radius = EraserRadius / _viewport.Scale;
        SymbolTarget? target = SymbolTargets(board, radius).MinBy(t => t.Distance);
        if (target is not null)
        {
            SymbolContextRequested?.Invoke(this, new SymbolContextEventArgs(target, null));
            return;
        }

        RecognizedExpression? suggestion = _recognition?.Suggestions.FirstOrDefault(s =>
            s.InkBounds.Inflate(6).Contains(board.X, board.Y) && IsLive(s, Document));
        if (suggestion is not null)
        {
            SymbolContextRequested?.Invoke(this, new SymbolContextEventArgs(null, suggestion));
            return;
        }

        if (Document is { } current && PickAt(current, board)?.Item is { } id
            && current.FindItem(id) is ShapeItem { OriginalInk.IsEmpty: false } shape)
        {
            ShapeContextRequested?.Invoke(this, shape);
            return;
        }

        if (Document is { } document && LockedItemAt(document, board) is ItemId locked)
        {
            LockedItemContextRequested?.Invoke(this, locked);
        }
    }

    /// <summary>Traços selecionados pelo laço (expressões convertidas entram inteiras).</summary>
    internal IReadOnlyCollection<StrokeId> Selection => _selection;

    public void ClearSelection()
    {
        _selection.Clear();
        _selectedItems.Clear();
        _resizing = false;
        _resizeScale = 1;
        _lasso.Clear();
        _lassoing = false;
        _dragging = false;
        _dragOffset = default;
        InvalidateVisual();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private Bounds SelectionBounds()
    {
        BoardDocument? document = Document;
        if (document is null || !HasSelection)
        {
            return MGR.Core.Geometry.Bounds.Empty;
        }

        Bounds area = document.BoundsOf(_selection);
        foreach (ItemId id in _selectedItems)
        {
            if (document.FindItem(id) is { } item)
            {
                area = area.Union(item.Bounds);
            }
        }

        foreach (ConvertedExpression expression in document.Expressions.Where(x => x.Strokes.Overlaps(_selection)))
        {
            (MathLayout layout, _) = LayoutFor(expression);
            Point origin = LayoutOrigin(expression, layout);
            area = area.Union(new Bounds(origin.X, origin.Y - layout.Ascent, origin.X + layout.Width, origin.Y + layout.Descent));
        }

        return area;
    }

    /// <summary>
    /// Seleciona traços com a maior parte dos pontos dentro do laço; expressões entram inteiras. Soma ao
    /// que já estava selecionado (sem Shift, a seleção foi limpa ao começar o laço).
    /// </summary>
    private void SelectInsideLasso(BoardDocument document)
    {
        if (_lasso.Count < 3)
        {
            return;
        }

        foreach (Stroke stroke in document.Strokes)
        {
            int inside = stroke.Points.Count(p => IsInsidePolygon(_lasso, p.X, p.Y));
            if (inside >= Math.Max(1, 0.6 * stroke.Points.Length))
            {
                _selection.Add(stroke.Id);
            }
        }

        foreach (BoardItem item in document.Items)
        {
            if (!document.IsLocked(item.Id) && IsInsidePolygon(_lasso, item.Bounds.CenterX, item.Bounds.CenterY))
            {
                _selectedItems.Add(item.Id);
            }
        }

        foreach (ConvertedExpression expression in document.Expressions)
        {
            (MathLayout layout, _) = LayoutFor(expression);
            Point origin = LayoutOrigin(expression, layout);
            bool glyphInside = layout.Glyphs.Any(g =>
                IsInsidePolygon(_lasso, origin.X + g.X + (g.Metrics.Width / 2), origin.Y + ((g.Top + g.Bottom) / 2)));
            if (glyphInside || expression.Strokes.Overlaps(_selection))
            {
                _selection.UnionWith(expression.Strokes);
            }
        }

        ExpandGroups(document);
    }

    private static bool IsInsidePolygon(List<Point> polygon, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
        {
            Point a = polygon[i];
            Point b = polygon[j];
            if ((a.Y > y) != (b.Y > y) && x < ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)) + a.X)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private void DrawSelectionChrome(DrawingContext context)
    {
        var pen = new Pen(AccentBrush, 1.2 / _viewport.Scale, dashStyle: DashStyle.Dash);
        if (_lassoing && _lasso.Count > 1)
        {
            var geometry = new StreamGeometry();
            using (StreamGeometryContext g = geometry.Open())
            {
                g.BeginFigure(_lasso[0], false);
                foreach (Point p in _lasso.Skip(1))
                {
                    g.LineTo(p);
                }

                g.EndFigure(false);
            }

            context.DrawGeometry(null, pen, geometry);
        }

        Bounds selected = SelectionBounds();
        if (!selected.IsEmpty)
        {
            using (context.PushTransform(PreviewMatrix))
            {
                Bounds b = selected.Inflate(6 / _viewport.Scale);
                context.DrawRectangle(null, pen, new Rect(b.Left, b.Top, b.Width, b.Height), 4, 4);
                Bounds handle = ResizeHandle(selected);
                context.DrawRectangle(AccentBrush, null, new Rect(handle.Left, handle.Top, handle.Width, handle.Height), 2, 2);
                DrawRotateHandle(context, selected);
            }
        }
    }

    /// <summary>Itens selecionados pelo laço.</summary>
    internal IReadOnlyCollection<ItemId> SelectedItems => _selectedItems;

    private bool HasSelection => _selection.Count > 0 || _selectedItems.Count > 0;

    /// <summary>Prévia de mover ou redimensionar a seleção, antes de soltar o mouse.</summary>
    private Matrix PreviewMatrix =>
        _rotating ? RotationPreview
        : _resizing
            ? Matrix.CreateTranslation(-_resizeAnchor.X, -_resizeAnchor.Y) * Matrix.CreateScale(_resizeScale, _resizeScale) * Matrix.CreateTranslation(_resizeAnchor.X, _resizeAnchor.Y)
            : Matrix.CreateTranslation(_dragOffset);

    /// <summary>Alça de redimensionar, no canto inferior direito da seleção.</summary>
    private Bounds ResizeHandle(Bounds selected)
    {
        double size = 10 / _viewport.Scale;
        Bounds b = selected.Inflate(6 / _viewport.Scale);
        return new Bounds(b.Right - (size / 2), b.Bottom - (size / 2), b.Right + (size / 2), b.Bottom + (size / 2));
    }

    /// <summary>Clique da ferramenta de texto: criar texto novo ou editar um existente.</summary>
    public event EventHandler<TextRequestEventArgs>? TextRequested;

    /// <summary>Último ponto do ponteiro sobre a lousa, em coordenadas da lousa.</summary>
    internal Point LastPointerBoard => _lastPointerBoard;

    internal double ViewScale => _viewport.Scale;

    internal Point BoardToScreen(Point board) => _viewport.ToScreen(board);

    /// <summary>Área da lousa visível na tela.</summary>
    internal Bounds VisibleArea
    {
        get
        {
            Point a = _viewport.ToBoard(new Point(0, 0));
            Point b = _viewport.ToBoard(new Point(base.Bounds.Width, base.Bounds.Height));
            return new Bounds(a.X, a.Y, b.X, b.Y);
        }
    }

    private void DrawItem(DrawingContext context, BoardItem item, BoardDocument document, IBrush? overrideBrush)
    {
        switch (item)
        {
            case ImageItem image:
                if (BitmapFor(image.ImageKey, document) is { } bitmap)
                {
                    Bounds p = image.Placement;
                    context.DrawImage(bitmap, new Rect(p.Left, p.Top, p.Width, p.Height));
                }

                if (overrideBrush is not null)
                {
                    Bounds p = image.Placement;
                    context.DrawRectangle(null, new Pen(overrideBrush, 2 / _viewport.Scale), new Rect(p.Left, p.Top, p.Width, p.Height));
                }

                break;
            case TextItem text:
                IBrush brush = overrideBrush ?? (text.ColorArgb == StrokeStyle.Default.ColorArgb ? InkBrush : new SolidColorBrush(Color.FromUInt32(text.ColorArgb)));
                if (text.IsFormula && FormulaLayout(text) is { } formula)
                {
                    _painter.Draw(context, formula, new Point(text.Placement.Left, text.Placement.Top + formula.Ascent), FormulaPainter.SeedOf(text.Id.Value), _ => brush);
                }
                else
                {
                    context.DrawText(CachedText(text, brush), new Point(text.Placement.Left, text.Placement.Top));
                }

                break;
            case ShapeItem shape:
                DrawShape(context, shape, overrideBrush ?? BrushFor(shape.Style));
                break;
            case SolidItem solid:
                DrawSolid(context, solid.Kind, solid.Placement, solid.Style.Width, overrideBrush ?? BrushFor(solid.Style), solid.Fill);
                break;
            case CoverItem:
                // Os cartões são desenhados por último, por cima da escrita (DrawCovers).
                break;
            case TableItem table:
                DrawTable(context, table, overrideBrush ?? BrushFor(table.Style));
                break;
            case CircuitItem circuit:
                DrawCircuit(context, CircuitPreview(circuit), overrideBrush ?? BrushFor(circuit.Style));
                break;
            case MoleculeItem molecule:
                DrawMolecule(context, molecule, overrideBrush ?? BrushFor(molecule.Style));
                break;
            case VectorItem vector:
                DrawVector(context, vector, overrideBrush ?? BrushFor(vector.Style));
                break;
            case AngleItem angle:
                DrawAngle(context, angle, overrideBrush ?? BrushFor(angle.Style));
                break;
        }
    }

    /// <summary>Grade da tabela; o traço abaixo do cabeçalho é mais grosso.</summary>
    internal static void DrawTable(DrawingContext context, TableItem table, IBrush brush)
    {
        var pen = new Pen(brush, table.Style.Width, lineCap: PenLineCap.Square);
        var header = new Pen(brush, table.Style.Width * 1.8, lineCap: PenLineCap.Square);
        Bounds p = table.Placement;
        context.DrawRectangle(null, pen, new Rect(p.Left, p.Top, p.Width, p.Height));
        for (int r = 1; r < table.Rows; r++)
        {
            double y = p.Top + (r * table.CellHeight);
            context.DrawLine(r == 1 ? header : pen, new Point(p.Left, y), new Point(p.Right, y));
        }

        for (int c = 1; c < table.Columns; c++)
        {
            double x = p.Left + (c * table.CellWidth);
            context.DrawLine(pen, new Point(x, p.Top), new Point(x, p.Bottom));
        }
    }

    internal static void DrawShape(DrawingContext context, ShapeItem shape, IBrush brush)
    {
        var pen = new Pen(brush, shape.Style.Width, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var points = shape.Points.Select(p => new Point(p.X, p.Y)).ToList();
        switch (shape.Kind)
        {
            case ShapeKind.Line:
                context.DrawLine(pen, points[0], points[1]);
                break;
            case ShapeKind.Arrow:
                context.DrawLine(pen, points[0], points[1]);
                Vector direction = points[1] - points[0];
                double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y));
                if (length > 0)
                {
                    Vector unit = direction / length;
                    double head = Math.Max(8, 0.15 * length);
                    var normal = new Vector(-unit.Y, unit.X);
                    context.DrawLine(pen, points[1], points[1] - (unit * head) + (normal * head * 0.5));
                    context.DrawLine(pen, points[1], points[1] - (unit * head) - (normal * head * 0.5));
                }

                break;
            case ShapeKind.Ellipse:
                Vector a = points[1] - points[0];
                Vector b = points[2] - points[0];
                var ellipse = new StreamGeometry();
                using (StreamGeometryContext g = ellipse.Open())
                {
                    const int Segments = 72;
                    for (int i = 0; i <= Segments; i++)
                    {
                        double t = 2 * Math.PI * i / Segments;
                        Point p = points[0] + (a * Math.Cos(t)) + (b * Math.Sin(t));
                        if (i == 0)
                        {
                            g.BeginFigure(p, true);
                        }
                        else
                        {
                            g.LineTo(p);
                        }
                    }

                    g.EndFigure(true);
                }

                FillInterior(context, shape.Fill, brush, ellipse);
                context.DrawGeometry(null, pen, ellipse);
                break;
            case ShapeKind.Curve:
                var curve = new StreamGeometry();
                using (StreamGeometryContext g = curve.Open())
                {
                    g.BeginFigure(points[0], false);
                    foreach (Point p in points.Skip(1))
                    {
                        g.LineTo(p);
                    }

                    g.EndFigure(false);
                }

                context.DrawGeometry(null, pen, curve);
                break;
            default:
                var geometry = new StreamGeometry();
                using (StreamGeometryContext g = geometry.Open())
                {
                    g.BeginFigure(points[0], true);
                    foreach (Point p in points.Skip(1))
                    {
                        g.LineTo(p);
                    }

                    g.EndFigure(true);
                }

                FillInterior(context, shape.Fill, brush, geometry);
                context.DrawGeometry(null, pen, geometry);
                break;
        }
    }

    private Avalonia.Media.Imaging.Bitmap? BitmapFor(string key, BoardDocument document)
    {
        if (_bitmaps.TryGetValue(key, out Avalonia.Media.Imaging.Bitmap? cached))
        {
            return cached;
        }

        if (!document.Images.TryGetValue(key, out byte[]? content))
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(content);
            var bitmap = new Avalonia.Media.Imaging.Bitmap(stream);
            _bitmaps[key] = bitmap;
            return bitmap;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Ferramenta e caneta de formas: ajusta o esboço a uma forma regular. Um traço desenhado logo depois de outros
    /// (até 3 s entre eles) é juntado a eles: dois "L" viram um retângulo, dois arcos um círculo, três retas um
    /// triângulo, uma ponta perto do fim de uma reta faz dela uma seta. Sem ajuste confiável, o esboço fica livre.
    /// </summary>
    private void AddShapeOrInk(List<InkPoint> drawn)
    {
        if (_history is null)
        {
            return;
        }

        BoardDocument document = _history.Document;
        StrokeStyle style = PenStyle;
        Stroke stroke = Stroke.Create(drawn, StrokeKind.Free, style);

        Stroke Original(SketchPiece piece) => piece.Item is { } id
            ? ((ShapeItem)document.FindItem(id)!).OriginalInk[0]
            : document.FindStroke(piece.Stroke!.Value)!;

        // Uma forma inteira recém-desenhada tem prioridade sobre juntar traços vizinhos.
        FittedShape? fitted = ShapeFitter.Fit([drawn]);
        if (fitted is { Confidence: >= MinShapeConfidence, Kind: not GeometricShapeKind.Line })
        {
            _recentSketch.Clear();
        }

        // Apenas o sufixo intacto pode participar de uma nova forma. Não absorve uma reta
        // que tenha sido travada, movida, recolorida ou corrigida desde o desenho.
        int stale = _recentSketch.FindLastIndex(p => p.Item is { } id
            ? document.IsLocked(id) || document.FindItem(id) is not ShapeItem { Version: 1, Kind: ShapeKind.Line, OriginalInk.IsEmpty: false }
            : document.FindStroke(p.Stroke!.Value) is not { Version: 1 });
        _recentSketch.RemoveRange(0, stale + 1);
        if (_recentSketch.Count > 0 && (drawn[0].TimestampMs - _recentSketch[^1].EndTimeMs > ShapeJoinMs
            || Original(_recentSketch[^1]).Style != style))
        {
            _recentSketch.Clear();
        }

        // Haste e asas separadas também pertencem ao mesmo comando, em qualquer ordem.
        for (int count = _recentSketch.Count; count >= 1; count--)
        {
            List<SketchPiece> pieces = _recentSketch[^count..];
            FittedShape? closed = ShapeFitter.Fit([.. pieces.Select(p => (IReadOnlyList<InkPoint>)p.Points), drawn]);
            if (closed is { Kind: not GeometricShapeKind.Line, Confidence: >= MinShapeConfidence })
            {
                _history.Execute(DocumentCommands.ReplaceWithItem(document,
                    pieces.Select(p => p.Stroke).OfType<StrokeId>(), pieces.Select(p => p.Item).OfType<ItemId>(),
                    ToShapeItem(closed, style, [.. pieces.Select(Original), stroke]), "Adicionar forma"));
                _recentSketch.Clear();
                ShapeAdded?.Invoke(this, closed.Detail);
                return;
            }
        }

        if (_recentSketch.Count == 5)
        {
            _recentSketch.RemoveAt(0);
        }

        if (fitted is { Confidence: >= MinShapeConfidence })
        {
            ShapeItem shape = ToShapeItem(fitted, style, [stroke]);
            _history.Execute(DocumentCommands.AddItem(shape));
            if (fitted.Kind == GeometricShapeKind.Line)
            {
                _recentSketch.Add(new SketchPiece(shape.Id, null, drawn, drawn[^1].TimestampMs));
            }
            else
            {
                _recentSketch.Clear();
            }

            ShapeAdded?.Invoke(this, fitted.Detail);
            return;
        }

        // Sem forma: o traço fica como foi desenhado, mas pode completar uma forma com o próximo.
        _history.Execute(DocumentCommands.AddStroke(stroke));
        _recentSketch.Add(new SketchPiece(null, stroke.Id, drawn, drawn[^1].TimestampMs));

        // Aguarda o prazo de junção. Um primeiro arco ou um L ainda pode ser parte da forma.
        DispatcherTimer.RunOnce(() =>
        {
            if (!_drawing && _recentSketch.LastOrDefault()?.Stroke == stroke.Id
                && ReferenceEquals(Document?.FindStroke(stroke.Id), stroke))
            {
                ShapeMissed?.Invoke(this, EventArgs.Empty);
            }
        }, TimeSpan.FromMilliseconds(ShapeJoinMs));
    }

    /// <summary>Uma forma foi reconhecida pela ferramenta Formas (o nome dela, para o aviso).</summary>
    public event EventHandler<ShapeDetail>? ShapeAdded;

    internal event EventHandler<ShapeItem>? ShapeContextRequested;

    internal event EventHandler? SelectionMoved;

    internal event EventHandler? ShapeMissed;

    private ShapeItem ToShapeItem(FittedShape fitted, StrokeStyle style, System.Collections.Immutable.ImmutableArray<Stroke> originalInk) =>
        new(ItemId.New(), fitted.Kind switch
        {
            GeometricShapeKind.Line => ShapeKind.Line,
            GeometricShapeKind.Arrow => ShapeKind.Arrow,
            GeometricShapeKind.Ellipse => ShapeKind.Ellipse,
            GeometricShapeKind.Rectangle => ShapeKind.Rectangle,
            GeometricShapeKind.Triangle => ShapeKind.Triangle,
            _ => ShapeKind.Polygon,
        }, fitted.ControlPoints, style, fill: ShapeFill, originalInk: originalInk);

    private StrokeKind CurrentKind => Tool switch
    {
        BoardTool.FormulaPen => StrokeKind.Formula,
        BoardTool.Highlighter => StrokeKind.Highlighter,
        _ => StrokeKind.Free,
    };

    private IBrush BrushFor(StrokeStyle style) =>
        style.ColorArgb == StrokeStyle.Default.ColorArgb ? InkBrush : Brush(Color.FromUInt32(style.ColorArgb));

    private static bool IsNear(Stroke stroke, Point p, double radius)
    {
        if (stroke.Points.Length == 1)
        {
            return Math.Abs(stroke.Points[0].X - p.X) <= radius && Math.Abs(stroke.Points[0].Y - p.Y) <= radius;
        }

        for (int i = 1; i < stroke.Points.Length; i++)
        {
            InkPoint a = stroke.Points[i - 1];
            InkPoint b = stroke.Points[i];
            double dx = b.X - a.X;
            double dy = b.Y - a.Y;
            double length = (dx * dx) + (dy * dy);
            double t = length <= double.Epsilon ? 0 : Math.Clamp((((p.X - a.X) * dx) + ((p.Y - a.Y) * dy)) / length, 0, 1);
            double ex = a.X + (t * dx) - p.X;
            double ey = a.Y + (t * dy) - p.Y;
            if ((ex * ex) + (ey * ey) <= radius * radius)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Estabilizador leve: média móvel que reduz o tremor do mouse sem deslocar as pontas.</summary>
    private static List<InkPoint> Smooth(List<InkPoint> points)
    {
        // Traços com poucos pontos (uma ponta de seta rápida, um ponto) não têm tremor para remover;
        // a média só achataria os cantos.
        if (points.Count < 12)
        {
            return [.. points];
        }

        var result = new List<InkPoint>(points.Count) { points[0] };
        for (int i = 1; i < points.Count - 1; i++)
        {
            int from = Math.Max(0, i - 2);
            int to = Math.Min(points.Count - 1, i + 2);
            double x = 0;
            double y = 0;
            for (int k = from; k <= to; k++)
            {
                x += points[k].X;
                y += points[k].Y;
            }

            int count = to - from + 1;
            result.Add(points[i] with { X = x / count, Y = y / count });
        }

        result.Add(points[^1]);
        return result;
    }

    /// <summary>Desenha um traço do documento reaproveitando a geometria enquanto a versão não muda.</summary>
    private void DrawCachedStroke(DrawingContext context, Stroke stroke, IBrush brush)
    {
        if (!_geometryCache.TryGetValue(stroke.Id, out (Stroke Stroke, StreamGeometry Geometry) cached) || !ReferenceEquals(cached.Stroke, stroke))
        {
            cached = (stroke, stroke.Kind == StrokeKind.Highlighter
                ? InkGeometry.Build(stroke.Points, InkGeometry.HighlighterOptions(stroke.Style.Width, finished: true))
                : InkGeometry.Build(stroke.Points, stroke.Style.Width, finished: true, InkLook, Stabilizer, InkCurve));
            _geometryCache[stroke.Id] = cached;
        }

        context.DrawGeometry(brush, null, cached.Geometry);
    }

    private (MathLayout Layout, double FontSize) LayoutFor(ConvertedExpression expression)
    {
        if (_layoutCache.TryGetValue(expression.Id, out (MathLayout Layout, double FontSize) cached))
        {
            return cached;
        }

        // A notação ocupa a mesma altura que a escrita à mão.
        MathLayout unit = _painter.Engine.Layout(expression.Root, 100);
        double fontSize = Math.Clamp(100 * expression.InkBounds.Height / Math.Max(1, unit.Height), 10, 400);
        cached = (_painter.Engine.Layout(expression.Root, fontSize), fontSize);
        _layoutCache[expression.Id] = cached;
        return cached;
    }

    private static Point LayoutOrigin(ConvertedExpression expression, MathLayout layout) =>
        new(expression.InkBounds.Left, expression.InkBounds.Top + layout.Ascent);

    private void DrawExpression(DrawingContext context, ConvertedExpression expression, IBrush? color = null)
    {
        (MathLayout layout, _) = LayoutFor(expression);
        IBrush ink = color ?? ExpressionBrush(expression);
        double progress = ReferenceEquals(expression, _animating) ? _progress : 1;
        _painter.Draw(context, layout, LayoutOrigin(expression, layout), FormulaPainter.SeedOf(expression.Id),
            strokes => strokes.Any(_erasing.Contains) ? MutedBrush : ink, progress, _writing);
        if (progress >= 1)
        {
            DrawDoubts(context, expression);
        }
    }

    /// <summary>Notação de uma fórmula digitada (reaproveitada enquanto o item não muda); nula se o texto não é uma fórmula válida.</summary>
    private MathLayout? FormulaLayout(TextItem item)
    {
        if (_formulaCache.TryGetValue(item.Id, out (TextItem Item, MathLayout? Layout) cached) && ReferenceEquals(cached.Item, item))
        {
            return cached.Layout;
        }

        MathLayout? layout = MathTextParser.TryParse(item.Text, out MathNode? node, out int _) && node is not null
            ? _painter.Engine.Layout(node, item.FontSize)
            : null;
        _formulaCache[item.Id] = (item, layout);
        return layout;
    }

    /// <summary>Área que uma fórmula digitada ocupa a partir do canto superior esquerdo (para criar o item).</summary>
    internal Bounds MeasureFormula(MathNode formula, double fontSize, Point topLeft)
    {
        MathLayout layout = _painter.Engine.Layout(formula, fontSize);
        return new Bounds(topLeft.X, topLeft.Y, topLeft.X + layout.Width, topLeft.Y + layout.Ascent + layout.Descent);
    }

    /// <summary>A sugestão ainda corresponde ao documento: nenhum traço dela foi apagado, alterado ou convertido.</summary>
    internal static bool IsLive(RecognizedExpression suggestion, BoardDocument? document) =>
        document is not null && suggestion.Symbols.SelectMany(s => s.Strokes)
            .All(s => ReferenceEquals(document.FindStroke(s.Id), s) && document.ExpressionFor(s.Id) is null);

    /// <summary>
    /// Sugestão em dúvida: contorno tracejado âmbar em volta do manuscrito e, acima dele, uma etiqueta
    /// arredondada com a leitura proposta (clique direito para aceitar ou manter à mão).
    /// </summary>
    private void DrawSuggestion(DrawingContext context, RecognizedExpression suggestion, BoardDocument document)
    {
        if (!IsLive(suggestion, document))
        {
            return;
        }

        var doubt = new SolidColorBrush(DoubtColor);
        double scale = _viewport.Scale;
        Bounds b = suggestion.InkBounds.Inflate(6 / scale);
        context.DrawRectangle(null, new Pen(doubt, 1.2 / scale, dashStyle: DashStyle.Dash), new Rect(b.Left, b.Top, b.Width, b.Height), 6 / scale, 6 / scale);

        // Etiqueta com tamanho constante na tela, qualquer que seja o zoom.
        FormattedText label = AvaloniaGlyphMeasurer.Format("? " + ReadableText.Format(suggestion.Root), 13 / scale, GlyphStyle.Upright, InkBrush);
        double padX = 8 / scale, padY = 3 / scale;
        var chip = new Rect(b.Left, b.Top - label.Height - (2 * padY) - (4 / scale), label.Width + (2 * padX), label.Height + (2 * padY));
        context.DrawRectangle(new SolidColorBrush(ThemeColor("Board.BackgroundColor", Colors.White)), new Pen(doubt, 1.2 / scale), chip, 8 / scale, 8 / scale);
        context.DrawText(label, new Point(chip.Left + padX, chip.Top + padY));
    }

    /// <summary>Símbolo desenhado de uma expressão convertida (glifo ou barra de fração) perto de um ponto.</summary>
    internal sealed record SymbolTarget(
        ConvertedExpression Expression,
        string Text,
        IReadOnlyList<StrokeId> Strokes,
        IReadOnlyList<StrokeId>? NextStrokes,
        double Distance,
        IReadOnlyList<StrokeId>? PreviousStrokes = null);

    /// <summary>Símbolos de expressões convertidas a até <paramref name="radius"/> do ponto (distância 0 = em cima).</summary>
    internal IEnumerable<SymbolTarget> SymbolTargets(Point board, double radius)
    {
        var probe = new Bounds(board.X, board.Y, board.X, board.Y);
        foreach (ConvertedExpression expression in Document?.Expressions ?? [])
        {
            List<SymbolPart> parts = SymbolParts(expression);
            for (int i = 0; i < parts.Count; i++)
            {
                double distance = parts[i].Box.Contains(board.X, board.Y) ? 0 : parts[i].Box.DistanceTo(probe);
                if (distance <= radius)
                {
                    IReadOnlyList<StrokeId>? next = i + 1 < parts.Count ? parts[i + 1].Strokes : null;
                    IReadOnlyList<StrokeId>? previous = i > 0 ? parts[i - 1].Strokes : null;
                    yield return new SymbolTarget(expression, parts[i].Text, parts[i].Strokes, next, distance, previous);
                }
            }
        }
    }

    private sealed record SymbolPart(Bounds Box, string Text, IReadOnlyList<StrokeId> Strokes);

    private List<SymbolPart> SymbolParts(ConvertedExpression expression)
    {
        (MathLayout layout, _) = LayoutFor(expression);
        Point origin = LayoutOrigin(expression, layout);
        List<SymbolPart> parts =
        [
            .. layout.Glyphs.Select(g => new SymbolPart(new Bounds(origin.X + g.X, origin.Y + g.Top, origin.X + g.X + g.Metrics.Width, origin.Y + g.Bottom), g.Text, g.SourceStrokes)),
            .. layout.Rules.Select(r => new SymbolPart(new Bounds(origin.X + r.X, origin.Y + r.Y, origin.X + r.X + r.Width, origin.Y + r.Y + r.Thickness), "—", r.SourceStrokes)),
            // No sinal da raiz, só a parte da ponta (o traço de cima cobre o radicando, que tem os próprios alvos).
            .. layout.Paths.Select(p => new SymbolPart(new Bounds(origin.X + p.Left, origin.Y + p.Top, origin.X + (p.Label == "√" ? p.Points[^2].X : p.Right), origin.Y + p.Bottom), p.Label, p.SourceStrokes)),
        ];
        parts.Sort((a, b) => a.Box.Left.CompareTo(b.Box.Left));
        return parts;
    }

    /// <summary>Clique direito sobre um símbolo convertido ou uma sugestão em dúvida.</summary>
    public event EventHandler<SymbolContextEventArgs>? SymbolContextRequested;

    /// <summary>Centro de cada glifo desenhado, em coordenadas da tela da lousa (para testes).</summary>
    internal IEnumerable<(string Text, Point Center)> GlyphCenters()
    {
        foreach (ConvertedExpression expression in Document?.Expressions ?? [])
        {
            (MathLayout layout, _) = LayoutFor(expression);
            Point origin = LayoutOrigin(expression, layout);
            foreach (PlacedGlyph glyph in layout.Glyphs)
            {
                var center = new Point(origin.X + glyph.X + (glyph.Metrics.Width / 2), origin.Y + ((glyph.Top + glyph.Bottom) / 2));
                yield return (glyph.Text, _viewport.ToScreen(center));
            }
        }
    }

    // Texto digitado já formatado, por item: formatar (medir e montar as letras) a cada quadro pesava no zoom.
    private readonly Dictionary<ItemId, (TextItem Item, IBrush Brush, FormattedText Text)> _textCache = [];

    private FormattedText CachedText(TextItem item, IBrush brush)
    {
        if (_textCache.TryGetValue(item.Id, out (TextItem Item, IBrush Brush, FormattedText Text) cached)
            && ReferenceEquals(cached.Item, item) && ReferenceEquals(cached.Brush, brush))
        {
            return cached.Text;
        }

        FormattedText text = TextLayout.Format(item.Text, item.FontSize, brush);
        _textCache[item.Id] = (item, brush, text);
        return text;
    }

    /// <summary>Remove do cache os layouts de expressões que saíram do documento.</summary>
    public void PruneLayouts()
    {
        BoardDocument? document = Document;
        if (document is null)
        {
            return;
        }

        foreach (Guid id in _layoutCache.Keys.Where(id => document.FindExpression(id) is null).ToList())
        {
            _layoutCache.Remove(id);
        }

        foreach (StrokeId id in _geometryCache.Keys.Where(id => document.FindStroke(id) is null).ToList())
        {
            _geometryCache.Remove(id);
        }

        foreach (ItemId id in _formulaCache.Keys.Where(id => document.FindItem(id) is null).ToList())
        {
            _formulaCache.Remove(id);
        }

        foreach (ItemId id in _textCache.Keys.Where(id => document.FindItem(id) is null).ToList())
        {
            _textCache.Remove(id);
        }
    }
}

/// <summary>Alvo de um clique direito: um símbolo convertido ou uma sugestão em dúvida.</summary>
public sealed class SymbolContextEventArgs : EventArgs
{
    internal SymbolContextEventArgs(BoardCanvas.SymbolTarget? symbol, RecognizedExpression? suggestion)
    {
        Symbol = symbol;
        Suggestion = suggestion;
    }

    internal BoardCanvas.SymbolTarget? Symbol { get; }

    public RecognizedExpression? Suggestion { get; }
}

/// <summary>Clique da ferramenta de texto ou de fórmula: onde foi, qual item foi atingido e em que modo editar.</summary>
public sealed class TextRequestEventArgs(Point boardPoint, TextItem? existing, bool formula = false) : EventArgs
{
    public Point BoardPoint { get; } = boardPoint;

    public TextItem? Existing { get; } = existing;

    public bool Formula { get; } = formula;
}
