using System.Collections.Immutable;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Commands;

/// <summary>
/// Fábrica dos comandos do documento. Cada método lê o estado atual e monta a lista
/// de operações necessária; o comando deve ser executado logo em seguida.
/// </summary>
public static class DocumentCommands
{
    /// <summary>Corrige a forma mantendo sua identidade, ou devolve seus traços sem reutilizar IDs de cópias.</summary>
    public static DocumentCommand CorrectShape(BoardDocument document, ItemId id, ShapePreset preset)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.RequireItem(id) is not ShapeItem shape || shape.OriginalInk.IsEmpty || document.IsLocked(id))
        {
            throw new InvalidOperationException("A forma não pode ser corrigida.");
        }

        if (preset == ShapePreset.Freehand)
        {
            DocumentCommand erase = EraseSelection(document, [], [id]);
            return new("Restaurar desenho", [.. erase.Operations, .. shape.OriginalInk.Select(s =>
                new AddStrokeOperation(Stroke.Create(s.Points, StrokeKind.Free, s.Style)))]);
        }

        Bounds bounds = shape.OriginalInk.Aggregate(Bounds.Empty, (b, s) => b.Union(s.Bounds));
        var start = (bounds.Left, bounds.Top);
        var end = (bounds.Right, bounds.Bottom);
        if (preset is ShapePreset.Line or ShapePreset.Arrow && shape.Kind is ShapeKind.Line or ShapeKind.Arrow)
        {
            start = shape.Points[0];
            end = shape.Points[1];
        }
        else if (preset is not (ShapePreset.Line or ShapePreset.Arrow))
        {
            // Uma reta horizontal ou vertical também precisa dar uma figura com área.
            double min = Math.Max(2, Math.Max(bounds.Width, bounds.Height) * 0.15);
            double w = Math.Max(bounds.Width, min), h = Math.Max(bounds.Height, min);
            if (ShapePresets.KeepsProportion(preset))
            {
                w = h = Math.Max(w, h);
            }

            double cx = (bounds.Left + bounds.Right) / 2, cy = (bounds.Top + bounds.Bottom) / 2;
            start = (cx - (w / 2), cy - (h / 2));
            end = (cx + (w / 2), cy + (h / 2));
        }

        var built = ShapePresets.Build(preset, start, end) ?? throw new ArgumentOutOfRangeException(nameof(preset));
        var replacement = new ShapeItem(id, built.Kind, built.Points, shape.Style, shape.Version + 1, shape.Fill, shape.OriginalInk);
        return new("Trocar forma", [new ReplaceItemOperation(shape, replacement)]);
    }

    public static DocumentCommand AddStroke(Stroke stroke, string description = "Desenhar")
    {
        ArgumentNullException.ThrowIfNull(stroke);
        return new(description, [new AddStrokeOperation(stroke)]);
    }

    /// <summary>
    /// Borracha parcial, num único passo: cada traço indicado é trocado pelos pedaços que sobraram (traços
    /// novos, com a mesma cor, espessura e tipo). Expressões e decisões manuais que usavam esses traços são
    /// desfeitas, como na borracha de traço inteiro. Devolve também os traços novos.
    /// </summary>
    public static (DocumentCommand Command, ImmutableArray<StrokeId> Pieces) ErasePartially(
        BoardDocument document, IReadOnlyDictionary<StrokeId, IReadOnlyList<ImmutableArray<InkPoint>>> remaining)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(remaining);
        var ids = remaining.Keys.Where(id => document.FindStroke(id) is not null).ToHashSet();
        var operations = new List<DocumentOperation>();
        operations.AddRange(RemoveExpressionsTouching(document, ids));
        operations.AddRange(RemoveDecisionsTouching(document, ids));
        var pieces = ImmutableArray.CreateBuilder<StrokeId>();
        foreach (StrokeId id in ids)
        {
            Stroke original = document.RequireStroke(id);
            operations.Add(new RemoveStrokeOperation(id));
            foreach (ImmutableArray<InkPoint> points in remaining[id].Where(p => !p.IsDefaultOrEmpty))
            {
                var piece = new Stroke(StrokeId.New(), points, original.Style, original.Kind);
                operations.Add(new AddStrokeOperation(piece));
                pieces.Add(piece.Id);
            }
        }

        return (new DocumentCommand("Apagar", operations), pieces.ToImmutable());
    }

    /// <summary>
    /// Apaga traços. Expressões que usavam algum deles são desfeitas (os outros traços voltam
    /// a ser manuscrito) e decisões manuais sobre eles são removidas.
    /// </summary>
    public static DocumentCommand EraseStrokes(BoardDocument document, IEnumerable<StrokeId> strokeIds)
    {
        ArgumentNullException.ThrowIfNull(document);
        var ids = strokeIds.Where(id => document.FindStroke(id) is not null).ToHashSet();
        var operations = new List<DocumentOperation>();
        operations.AddRange(RemoveExpressionsTouching(document, ids));
        operations.AddRange(RemoveDecisionsTouching(document, ids));
        operations.AddRange(ids.Select(id => new RemoveStrokeOperation(id)));
        return new("Apagar", operations);
    }

    /// <summary>Move traços (atalho para <see cref="TransformSelection"/> com deslocamento).</summary>
    public static DocumentCommand TranslateStrokes(BoardDocument document, IEnumerable<StrokeId> strokeIds, double dx, double dy) =>
        TransformSelection(document, strokeIds, [], Transform2D.Translation(dx, dy), "Mover");

    /// <summary>
    /// Move ou redimensiona uma seleção de traços e itens. Uma expressão convertida transformada por
    /// inteiro continua convertida, no novo lugar e tamanho; transformada só em parte, é desfeita
    /// (os traços voltam a ser manuscrito, para nova análise).
    /// </summary>
    public static DocumentCommand TransformSelection(
        BoardDocument document,
        IEnumerable<StrokeId> strokeIds,
        IEnumerable<ItemId> itemIds,
        Transform2D transform,
        string description = "Transformar")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(strokeIds);
        ArgumentNullException.ThrowIfNull(itemIds);
        var ids = strokeIds.Where(id => document.FindStroke(id) is not null).ToHashSet();
        var items = itemIds.Select(document.FindItem).OfType<BoardItem>().DistinctBy(i => i.Id).ToList();
        if ((ids.Count == 0 && items.Count == 0) || transform.IsIdentity)
        {
            return new(description, []);
        }

        var operations = new List<DocumentOperation>();
        var expressions = ids.Select(document.ExpressionFor).OfType<ConvertedExpression>().DistinctBy(e => e.Id).ToList();
        operations.AddRange(expressions.Select(e => new RemoveExpressionOperation(e)));
        foreach (StrokeId id in ids)
        {
            Stroke before = document.RequireStroke(id);
            operations.Add(new ReplaceStrokeOperation(before, before.Transform(transform)));
        }

        foreach (ConvertedExpression expression in expressions.Where(e => e.Strokes.IsSubsetOf(ids)))
        {
            operations.Add(new AddExpressionOperation(new ConvertedExpression(expression.Root, transform.Apply(expression.InkBounds))));
        }

        operations.AddRange(items.Select(i => new ReplaceItemOperation(i, i.Transform(transform))));
        return new(description, operations);
    }

    /// <summary>
    /// Gira a seleção em volta do centro (ângulo em radianos, horário na tela). Traços soltos e formas giram;
    /// textos, imagens, sólidos, cartões e expressões convertidas não têm giro: andam em volta do centro e
    /// continuam de pé (a expressão inteira anda junto, e continua convertida).
    /// </summary>
    public static DocumentCommand RotateSelection(
        BoardDocument document,
        IEnumerable<StrokeId> strokeIds,
        IEnumerable<ItemId> itemIds,
        double centerX,
        double centerY,
        double angle,
        string description = "Girar")
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(strokeIds);
        ArgumentNullException.ThrowIfNull(itemIds);
        var ids = strokeIds.Where(id => document.FindStroke(id) is not null).ToHashSet();
        var items = itemIds.Select(document.FindItem).OfType<BoardItem>().DistinctBy(i => i.Id).ToList();
        if ((ids.Count == 0 && items.Count == 0) || Math.Abs(angle) < 1e-9)
        {
            return new(description, []);
        }

        Transform2D Around(Bounds area)
        {
            (double x, double y) = Transform2D.Rotate(area.CenterX, area.CenterY, centerX, centerY, angle);
            return Transform2D.Translation(x - area.CenterX, y - area.CenterY);
        }

        var operations = new List<DocumentOperation>();
        var expressions = ids.Select(document.ExpressionFor).OfType<ConvertedExpression>().DistinctBy(e => e.Id).ToList();
        foreach (ConvertedExpression expression in expressions)
        {
            Transform2D shift = Around(expression.InkBounds);
            operations.Add(new RemoveExpressionOperation(expression));
            foreach (StrokeId id in expression.Strokes.Where(ids.Contains))
            {
                Stroke before = document.RequireStroke(id);
                operations.Add(new ReplaceStrokeOperation(before, before.Transform(shift)));
            }

            if (expression.Strokes.IsSubsetOf(ids))
            {
                operations.Add(new AddExpressionOperation(new ConvertedExpression(expression.Root, shift.Apply(expression.InkBounds))));
            }
        }

        foreach (StrokeId id in ids.Where(id => document.ExpressionFor(id) is null))
        {
            Stroke before = document.RequireStroke(id);
            operations.Add(new ReplaceStrokeOperation(before, before.Rotate(centerX, centerY, angle)));
        }

        operations.AddRange(items.Select(i => new ReplaceItemOperation(i, i switch
        {
            ShapeItem shape => shape.Rotate(centerX, centerY, angle),
            VectorItem vector => vector.Rotate(centerX, centerY, angle),
            AngleItem mark => mark.Rotate(centerX, centerY, angle),
            MoleculeItem molecule => molecule.Rotate(centerX, centerY, angle),
            _ => i.Transform(Around(i.Bounds)),
        })));
        return new(description, operations);
    }

    /// <summary>
    /// Cola uma cópia deslocada de (<paramref name="dx"/>, <paramref name="dy"/>), num único passo: traços,
    /// decisões e itens ganham identificadores novos, e as expressões convertidas continuam convertidas,
    /// apontando para os traços novos. Devolve também os novos identificadores, para selecionar a cópia.
    /// </summary>
    public static PastedClip Paste(BoardClip clip, double dx, double dy, string description = "Colar")
    {
        ArgumentNullException.ThrowIfNull(clip);
        Transform2D shift = Transform2D.Translation(dx, dy);
        Dictionary<StrokeId, StrokeId> map = clip.Strokes.ToDictionary(s => s.Id, _ => StrokeId.New());
        var operations = new List<DocumentOperation>();
        foreach (Stroke stroke in clip.Strokes)
        {
            operations.Add(new AddStrokeOperation(new Stroke(map[stroke.Id], [.. stroke.Points.Select(shift.Apply)], stroke.Style, stroke.Kind)));
        }

        operations.AddRange(clip.Decisions.Select(d => new AddDecisionOperation(new SymbolDecision(d.StrokeIds.Select(id => map[id]), d.Kind, d.Label))));
        operations.AddRange(clip.Expressions.Select(e => new AddExpressionOperation(new ConvertedExpression(RemapStrokes(e.Root, map), shift.Apply(e.InkBounds)))));

        var items = new List<ItemId>(clip.Items.Length);
        foreach (BoardItem item in clip.Items)
        {
            BoardItem copy = item.Transform(shift).WithId(ItemId.New());
            byte[]? content = copy is ImageItem image ? clip.Images.GetValueOrDefault(image.ImageKey) : null;
            if (copy is ImageItem && content is null)
            {
                continue;
            }

            operations.Add(new AddItemOperation(copy, content));
            items.Add(copy.Id);
        }

        return new PastedClip(new DocumentCommand(description, operations), [.. map.Values], [.. items]);
    }

    private static MathNode RemapStrokes(MathNode node, IReadOnlyDictionary<StrokeId, StrokeId> map) => node switch
    {
        SymbolNode symbol => symbol with { Strokes = [.. symbol.Strokes.Select(id => map[id])] },
        RowNode row => row with { Children = [.. row.Children.Select(c => RemapStrokes(c, map))] },
        ScriptNode script => script with
        {
            Base = RemapStrokes(script.Base, map),
            Superscript = script.Superscript is null ? null : RemapStrokes(script.Superscript, map),
            Subscript = script.Subscript is null ? null : RemapStrokes(script.Subscript, map),
        },
        BinomialNode binomial => binomial with
        {
            Top = RemapStrokes(binomial.Top, map),
            Bottom = RemapStrokes(binomial.Bottom, map),
            LeftStrokes = [.. binomial.LeftStrokes.Select(id => map[id])],
            RightStrokes = [.. binomial.RightStrokes.Select(id => map[id])],
        },
        MatrixNode matrix => matrix with
        {
            Rows = [.. matrix.Rows.Select(r => (ImmutableArray<MathNode>)[.. r.Select(c => RemapStrokes(c, map))])],
            LeftStrokes = [.. matrix.LeftStrokes.Select(id => map[id])],
            RightStrokes = [.. matrix.RightStrokes.Select(id => map[id])],
        },
        PrescriptNode prescript => prescript with
        {
            Base = RemapStrokes(prescript.Base, map),
            Superscript = prescript.Superscript is null ? null : RemapStrokes(prescript.Superscript, map),
            Subscript = prescript.Subscript is null ? null : RemapStrokes(prescript.Subscript, map),
        },
        StackNode stack => stack with
        {
            Base = RemapStrokes(stack.Base, map),
            Over = stack.Over is null ? null : RemapStrokes(stack.Over, map),
            Under = stack.Under is null ? null : RemapStrokes(stack.Under, map),
        },
        AccentNode accent => accent with
        {
            Base = RemapStrokes(accent.Base, map),
            AccentStrokes = [.. accent.AccentStrokes.Select(id => map[id])],
        },
        RootNode root => root with
        {
            Radicand = RemapStrokes(root.Radicand, map),
            Index = root.Index is null ? null : RemapStrokes(root.Index, map),
            RadicalStrokes = [.. root.RadicalStrokes.Select(id => map[id])],
        },
        SystemNode system => system with
        {
            Lines = [.. system.Lines.Select(l => RemapStrokes(l, map))],
            BraceStrokes = [.. system.BraceStrokes.Select(id => map[id])],
        },
        FractionNode fraction => fraction with
        {
            Numerator = RemapStrokes(fraction.Numerator, map),
            Denominator = RemapStrokes(fraction.Denominator, map),
            BarStrokes = [.. fraction.BarStrokes.Select(id => map[id])],
        },
        _ => throw new NotSupportedException($"Nó desconhecido: {node.GetType().Name}"),
    };

    /// <summary>Adiciona um item; para imagens, informe o conteúdo, guardado no documento pela chave.</summary>
    public static DocumentCommand AddItem(BoardItem item, byte[]? imageContent = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item is ImageItem && imageContent is null)
        {
            throw new ArgumentException("Uma imagem precisa do conteúdo.", nameof(imageContent));
        }

        string description = item switch
        {
            ImageItem => "Colar imagem",
            CoverItem => "Esconder",
            TextItem { IsFormula: true } => "Adicionar fórmula",
            TextItem => "Adicionar texto",
            _ => "Adicionar forma",
        };
        return new(description, [new AddItemOperation(item, imageContent)]);
    }

    /// <summary>
    /// Agrupa traços e itens para serem selecionados e movidos juntos. Quem já estava em outro grupo sai
    /// dele (um traço ou item fica em um grupo só); grupos que sobram com menos de dois membros somem.
    /// </summary>
    public static DocumentCommand Group(BoardDocument document, IEnumerable<StrokeId> strokeIds, IEnumerable<ItemId> itemIds)
    {
        ArgumentNullException.ThrowIfNull(document);
        var strokes = strokeIds.Where(id => document.FindStroke(id) is not null).ToHashSet();
        var items = itemIds.Where(id => document.FindItem(id) is not null).ToHashSet();
        if (strokes.Count + items.Count < 2)
        {
            return new("Agrupar", []);
        }

        var operations = new List<DocumentOperation>();
        foreach (BoardGroup old in document.Groups.Where(g => g.Strokes.Overlaps(strokes) || g.Items.Overlaps(items)).ToList())
        {
            operations.Add(new RemoveGroupOperation(old));
            BoardGroup rest = old with { Strokes = old.Strokes.Except(strokes), Items = old.Items.Except(items) };
            if (rest.Strokes.Count + rest.Items.Count >= 2)
            {
                operations.Add(new AddGroupOperation(rest));
            }
        }

        operations.Add(new AddGroupOperation(BoardGroup.Create(strokes, items)));
        return new("Agrupar", operations);
    }

    /// <summary>Desfaz os grupos que têm algum dos traços ou itens.</summary>
    public static DocumentCommand Ungroup(BoardDocument document, IEnumerable<StrokeId> strokeIds, IEnumerable<ItemId> itemIds)
    {
        ArgumentNullException.ThrowIfNull(document);
        var strokes = strokeIds.ToHashSet();
        var items = itemIds.ToHashSet();
        return new("Desagrupar", [.. document.Groups
            .Where(g => g.Strokes.Overlaps(strokes) || g.Items.Overlaps(items))
            .Select(g => (DocumentOperation)new RemoveGroupOperation(g))]);
    }

    /// <summary>Marca um lugar (ou renomeia/move um existente, com o mesmo id).</summary>
    public static DocumentCommand PutPlace(BoardPlace place, string description = "Marcar lugar")
    {
        ArgumentNullException.ThrowIfNull(place);
        return new(description, [new PutPlaceOperation(place)]);
    }

    /// <summary>Tira um lugar e as ligações que levavam a ele.</summary>
    public static DocumentCommand RemovePlace(BoardDocument document, Guid placeId)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.FindPlace(placeId) is not { } place)
        {
            return new("Tirar lugar", []);
        }

        return new("Tirar lugar",
        [
            .. document.Links.Where(l => l.PlaceId == placeId).Select(l => (DocumentOperation)new RemoveLinkOperation(l)),
            new RemovePlaceOperation(place),
        ]);
    }

    /// <summary>Liga traços e itens a um lugar ou a outra lousa (tira ligações anteriores dos mesmos objetos).</summary>
    public static DocumentCommand Link(BoardDocument document, BoardLink link)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(link);
        return new("Ligar",
        [
            .. document.Links.Where(l => l.Strokes.SetEquals(link.Strokes) && l.Items.SetEquals(link.Items)).Select(l => (DocumentOperation)new RemoveLinkOperation(l)),
            new PutLinkOperation(link),
        ]);
    }

    public static DocumentCommand Unlink(BoardDocument document, Guid linkId)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new("Tirar ligação", [.. document.Links.Where(l => l.Id == linkId).Select(l => (DocumentOperation)new RemoveLinkOperation(l))]);
    }

    /// <summary>Trava ou destrava itens (travados não são selecionados, movidos nem apagados por engano).</summary>
    public static DocumentCommand SetLocked(BoardDocument document, IEnumerable<ItemId> itemIds, bool locked)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new(locked ? "Travar" : "Destravar", [.. itemIds
            .Where(id => document.FindItem(id) is not null && document.IsLocked(id) != locked)
            .Distinct()
            .Select(id => (DocumentOperation)new LockItemOperation(id, locked))]);
    }

    /// <summary>
    /// Leva os itens para cima de todos os outros (<paramref name="toFront"/>) ou para baixo, mantendo a ordem
    /// entre eles. Traços e expressões continuam sempre por cima dos itens.
    /// </summary>
    public static DocumentCommand Reorder(BoardDocument document, IEnumerable<ItemId> itemIds, bool toFront)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(itemIds);
        var chosen = itemIds.ToHashSet();
        List<ItemId> ordered = [.. document.Items.Where(i => chosen.Contains(i.Id)).Select(i => i.Id)];
        List<DocumentOperation> operations = toFront
            ? [.. ordered.Select(id => (DocumentOperation)new MoveItemOperation(id, int.MaxValue))]
            : [.. Enumerable.Reverse(ordered).Select(id => (DocumentOperation)new MoveItemOperation(id, 0))];
        return new(toFront ? "Trazer para frente" : "Enviar para trás", operations);
    }

    /// <summary>
    /// Páginas de um PDF ou uma imagem, num passo só. Como fundo, elas vão para trás de tudo e ficam travadas: não são
    /// selecionadas pelo laço nem pelo clique, e a escrita fica por cima.
    /// </summary>
    public static DocumentCommand AddPages(IReadOnlyList<(ImageItem Page, byte[] Content)> pages, bool background)
    {
        ArgumentNullException.ThrowIfNull(pages);
        List<DocumentOperation> operations = [.. pages.Select(p => (DocumentOperation)new AddItemOperation(p.Page, p.Content))];
        if (background)
        {
            // A primeira página termina por baixo de todas.
            operations.AddRange(pages.Reverse().Select(p => (DocumentOperation)new MoveItemOperation(p.Page.Id, 0)));
            operations.AddRange(pages.Select(p => (DocumentOperation)new LockItemOperation(p.Page.Id, true)));
        }

        return new(background ? "Usar como fundo" : "Inserir páginas", operations);
    }

    /// <summary>Adiciona vários itens num passo só, agrupados se pedido (ex.: um modelo de página).</summary>
    public static DocumentCommand AddItems(IEnumerable<BoardItem> items, string description, bool group)
    {
        ArgumentNullException.ThrowIfNull(items);
        List<BoardItem> list = [.. items];
        if (list.Any(i => i is ImageItem))
        {
            throw new ArgumentException("Imagens são adicionadas com AddItem, junto com o conteúdo.", nameof(items));
        }

        List<DocumentOperation> operations = [.. list.Select(i => (DocumentOperation)new AddItemOperation(i, null))];
        if (group && list.Count >= 2)
        {
            operations.Add(new AddGroupOperation(BoardGroup.Create([], list.Select(i => i.Id))));
        }

        return new(description, operations);
    }

    /// <summary>Troca vários itens pelas versões novas deles (mesmos ids), num passo só.</summary>
    public static DocumentCommand ReplaceEach(BoardDocument document, IEnumerable<BoardItem> replacements, string description)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(replacements);
        return new(description, [.. replacements
            .Where(r => document.FindItem(r.Id) is not null)
            .Select(r => (DocumentOperation)new ReplaceItemOperation(document.RequireItem(r.Id), r))]);
    }

    /// <summary>Troca um item por outro num único passo (ex.: a reta que ganhou ponta e virou seta).</summary>
    public static DocumentCommand ReplaceItem(BoardDocument document, ItemId oldId, BoardItem replacement, string description)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(replacement);
        document.RequireItem(oldId);
        return new(description, [new RemoveItemOperation(oldId), new AddItemOperation(replacement, null)]);
    }

    /// <summary>Troca vários itens por um só num único passo (ex.: três retas desenhadas que viraram um triângulo).</summary>
    /// <summary>
    /// Troca traços e itens desenhados em seguida (uma forma feita em vários pedaços) pela forma reconhecida, num
    /// único passo de desfazer.
    /// </summary>
    public static DocumentCommand ReplaceWithItem(
        BoardDocument document, IEnumerable<StrokeId> strokeIds, IEnumerable<ItemId> itemIds, BoardItem replacement, string description)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(replacement);
        DocumentCommand erase = EraseSelection(document, strokeIds, itemIds);
        return new(description, [.. erase.Operations, new AddItemOperation(replacement, null)]);
    }

    public static DocumentCommand ReplaceItems(BoardDocument document, IEnumerable<ItemId> oldIds, BoardItem replacement, string description)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(oldIds);
        ArgumentNullException.ThrowIfNull(replacement);
        List<DocumentOperation> operations = [.. oldIds.Distinct().Select(id =>
        {
            document.RequireItem(id);
            return (DocumentOperation)new RemoveItemOperation(id);
        })];
        operations.Add(new AddItemOperation(replacement, null));
        return new(description, operations);
    }

    /// <summary>
    /// Troca a cor, a espessura e/ou o preenchimento de uma seleção num único passo (nulo = não muda).
    /// Traços continuam nas expressões convertidas; textos e fórmulas digitadas só mudam de cor; imagens não mudam.
    /// </summary>
    public static DocumentCommand Restyle(
        BoardDocument document, IEnumerable<StrokeId> strokeIds, IEnumerable<ItemId> itemIds, uint? color, double? width, FillStyle? fill)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(strokeIds);
        ArgumentNullException.ThrowIfNull(itemIds);
        StrokeStyle Apply(StrokeStyle style) => new(color ?? style.ColorArgb, width ?? style.Width);
        var operations = new List<DocumentOperation>();
        foreach (Stroke stroke in strokeIds.Distinct().Select(document.FindStroke).OfType<Stroke>())
        {
            // O marca-texto guarda a transparência e a largura dele; só o tom da cor muda.
            StrokeStyle style = stroke.Kind == StrokeKind.Highlighter
                ? new StrokeStyle(((color ?? stroke.Style.ColorArgb) & 0x00FFFFFF) | (stroke.Style.ColorArgb & 0xFF000000), stroke.Style.Width)
                : Apply(stroke.Style);

            if (style != stroke.Style)
            {
                operations.Add(new ReplaceStrokeOperation(stroke, stroke.WithStyle(style)));
            }
        }

        foreach (BoardItem item in itemIds.Distinct().Select(document.FindItem).OfType<BoardItem>())
        {
            BoardItem? updated = item switch
            {
                ShapeItem shape when Apply(shape.Style) != shape.Style || (fill ?? shape.Fill) != shape.Fill => shape.Restyle(Apply(shape.Style), fill ?? shape.Fill),
                SolidItem solid when Apply(solid.Style) != solid.Style || (fill ?? solid.Fill) != solid.Fill => solid.Restyle(Apply(solid.Style), fill ?? solid.Fill),
                TextItem text when color is { } c && c != text.ColorArgb => text.WithColor(c),
                TableItem table when Apply(table.Style) != table.Style => table.Restyle(Apply(table.Style)),
                VectorItem vector when Apply(vector.Style) != vector.Style => vector.With(style: Apply(vector.Style)),
                CircuitItem circuit when Apply(circuit.Style) != circuit.Style => circuit.Restyle(Apply(circuit.Style)),
                MoleculeItem molecule when Apply(molecule.Style) != molecule.Style => molecule.Restyle(Apply(molecule.Style)),
                AngleItem angle when Apply(angle.Style) != angle.Style => angle.With(style: Apply(angle.Style)),
                _ => null,
            };
            if (updated is not null)
            {
                operations.Add(new ReplaceItemOperation(item, updated));
            }
        }

        return new("Mudar estilo", operations);
    }

    /// <summary>Apaga uma seleção de traços e itens num único passo.</summary>
    public static DocumentCommand EraseSelection(BoardDocument document, IEnumerable<StrokeId> strokeIds, IEnumerable<ItemId> itemIds)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(itemIds);
        DocumentCommand strokes = EraseStrokes(document, strokeIds);
        var operations = new List<DocumentOperation>(strokes.Operations);
        operations.AddRange(itemIds.Where(id => document.FindItem(id) is not null).Distinct().Select(id => new RemoveItemOperation(id)));
        return new("Apagar", operations);
    }

    /// <summary>Troca o texto de um item de texto (a área nova vem da medição da interface).</summary>
    public static DocumentCommand EditText(BoardDocument document, ItemId id, string text, Bounds placement)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.FindItem(id) is not TextItem current)
        {
            throw new InvalidOperationException($"O item {id} não é um texto.");
        }

        return current.Text == text && current.Placement == placement
            ? new("Editar texto", [])
            : new("Editar texto", [new ReplaceItemOperation(current, current.WithText(text, placement))]);
    }

    /// <summary>
    /// Aplica o resultado do reconhecimento: adiciona as expressões e substitui as que
    /// usavam algum dos mesmos traços (por exemplo, quando um expoente é acrescentado depois).
    /// </summary>
    public static DocumentCommand ApplyRecognition(BoardDocument document, IEnumerable<ConvertedExpression> expressions) =>
        ApplyRecognition(document, expressions, []);

    /// <summary>
    /// Aplica o resultado do reconhecimento e, além disso, desfaz as conversões que usavam
    /// <paramref name="releasedStrokes"/>: traços cuja nova leitura ficou em dúvida voltam a aparecer
    /// como manuscrito, para a dúvida ficar visível.
    /// </summary>
    public static DocumentCommand ApplyRecognition(
        BoardDocument document,
        IEnumerable<ConvertedExpression> expressions,
        IEnumerable<StrokeId> releasedStrokes)
    {
        ArgumentNullException.ThrowIfNull(releasedStrokes);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(expressions);
        var added = expressions.ToList();
        var touched = new HashSet<StrokeId>();
        foreach (StrokeId id in added.SelectMany(e => e.Strokes))
        {
            document.RequireStroke(id);
            if (!touched.Add(id))
            {
                throw new ArgumentException($"O traço {id} aparece em mais de uma expressão.", nameof(expressions));
            }
        }

        var operations = new List<DocumentOperation>();
        operations.AddRange(RemoveExpressionsTouching(document, touched.Concat(releasedStrokes)));
        operations.AddRange(added.Select(e => new AddExpressionOperation(e)));
        return new("Converter", operations);
    }

    /// <summary>Desfaz uma conversão e marca os traços para continuarem manuscritos.</summary>
    public static DocumentCommand RestoreInk(BoardDocument document, Guid expressionId)
    {
        ArgumentNullException.ThrowIfNull(document);
        ConvertedExpression expression = document.FindExpression(expressionId)
            ?? throw new InvalidOperationException($"A expressão {expressionId} não está no documento.");
        return Decide(
            document,
            [new SymbolDecision(expression.Strokes, SymbolDecisionKind.KeepInk)],
            "Restaurar manuscrito");
    }

    /// <summary>Une os traços em um único símbolo, com leitura automática.</summary>
    public static DocumentCommand MergeStrokes(BoardDocument document, IEnumerable<StrokeId> strokeIds) =>
        Decide(document, [new SymbolDecision(strokeIds, SymbolDecisionKind.Group)], "Unir traços");

    /// <summary>
    /// Redistribui traços entre símbolos: separar um símbolo em dois ou reatribuir um traço
    /// ao vizinho. Cada grupo vira um símbolo com leitura automática.
    /// </summary>
    public static DocumentCommand Regroup(BoardDocument document, IEnumerable<IEnumerable<StrokeId>> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return Decide(
            document,
            [.. groups.Select(g => new SymbolDecision(g, SymbolDecisionKind.Group))],
            "Corrigir agrupamento");
    }

    /// <summary>
    /// Passa para o símbolo vizinho o traço de <paramref name="from"/> mais próximo dele (ex.: o traço
    /// vertical do "+" que foi agrupado com o "2" ao lado). Os dois grupos viram símbolos com leitura automática.
    /// </summary>
    public static DocumentCommand MoveStrokeToNeighbor(BoardDocument document, IReadOnlyList<StrokeId> from, IReadOnlyList<StrokeId> to)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (from.Count < 2 || to.Count == 0)
        {
            throw new ArgumentException("O símbolo precisa de ao menos dois traços e o vizinho de ao menos um.", nameof(from));
        }

        Stroke[] neighbor = [.. to.Select(document.FindStroke).OfType<Stroke>()];
        StrokeId moved = from.MinBy(id => document.FindStroke(id) is { } stroke ? InkDistance(stroke, neighbor) : double.PositiveInfinity);
        return Decide(
            document,
            [
                new SymbolDecision(from.Where(id => id != moved), SymbolDecisionKind.Group),
                new SymbolDecision([.. to, moved], SymbolDecisionKind.Group),
            ],
            "Passar traço ao vizinho");
    }

    /// <summary>Menor distância entre pontos de um traço e os de outros (a caixa de um contorno engoliria o vizinho).</summary>
    private static double InkDistance(Stroke stroke, IReadOnlyList<Stroke> others)
    {
        double best = double.PositiveInfinity;
        foreach (InkPoint p in stroke.Points)
        {
            foreach (Stroke other in others)
            {
                foreach (InkPoint q in other.Points)
                {
                    best = Math.Min(best, ((p.X - q.X) * (p.X - q.X)) + ((p.Y - q.Y) * (p.Y - q.Y)));
                }
            }
        }

        return Math.Sqrt(best);
    }

    /// <summary>Fixa a leitura escolhida pela pessoa para os traços de um símbolo.</summary>
    public static DocumentCommand ChooseReading(BoardDocument document, IEnumerable<StrokeId> strokeIds, string label) =>
        Decide(document, [new SymbolDecision(strokeIds, SymbolDecisionKind.Label, label)], "Escolher leitura");

    /// <summary>
    /// Registra decisões manuais. Decisões antigas que envolvem os mesmos traços são substituídas
    /// e expressões que os usam são desfeitas, para que a região seja analisada de novo
    /// respeitando a correção.
    /// </summary>
    public static DocumentCommand Decide(BoardDocument document, IReadOnlyList<SymbolDecision> decisions, string description)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(decisions);
        var touched = new HashSet<StrokeId>();
        foreach (SymbolDecision decision in decisions)
        {
            foreach (StrokeId id in decision.StrokeIds)
            {
                document.RequireStroke(id);
                if (!touched.Add(id))
                {
                    throw new ArgumentException($"O traço {id} aparece em mais de uma decisão.", nameof(decisions));
                }
            }
        }

        var operations = new List<DocumentOperation>();
        operations.AddRange(RemoveExpressionsTouching(document, touched));
        operations.AddRange(RemoveDecisionsTouching(document, touched));
        operations.AddRange(decisions.Select(d => new AddDecisionOperation(d)));
        return new(description, operations);
    }

    private static IEnumerable<DocumentOperation> RemoveExpressionsTouching(BoardDocument document, IEnumerable<StrokeId> ids) =>
        ids.Select(document.ExpressionFor)
            .OfType<ConvertedExpression>()
            .DistinctBy(e => e.Id)
            .Select(e => new RemoveExpressionOperation(e));

    private static IEnumerable<DocumentOperation> RemoveDecisionsTouching(BoardDocument document, IEnumerable<StrokeId> ids) =>
        ids.Select(document.DecisionFor)
            .OfType<SymbolDecision>()
            .DistinctBy(d => d.Id)
            .Select(d => new RemoveDecisionOperation(d));
}

/// <summary>Resultado de colar: o comando e os identificadores do que foi criado.</summary>
public sealed record PastedClip(DocumentCommand Command, System.Collections.Immutable.ImmutableArray<StrokeId> Strokes, System.Collections.Immutable.ImmutableArray<ItemId> Items);
