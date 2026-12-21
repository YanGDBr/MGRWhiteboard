using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

using MGR.Core.Documents;
using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Core.Items;

namespace MGR.Core.Persistence;

/// <summary>
/// Arquivo de lousa <c>.mgrwb</c>: um ZIP versionado com <c>manifest.json</c> e <c>board.json</c>
/// (traços originais, correções manuais e expressões com a árvore completa). Identificadores e
/// versões são preservados, para que correções e símbolos continuem ligados aos traços.
/// </summary>
/// <remarks>
/// A gravação é atômica: o arquivo é escrito ao lado e só então substitui o anterior. Imagens e
/// estilo aplicado entram em versões futuras do formato, com migração automática.
/// </remarks>
public static class BoardFile
{
    public const string Extension = ".mgrwb";

    /// <summary>
    /// Versão mais nova que este app lê. A gravação usa a menor versão que descreve a lousa, para ela
    /// continuar abrindo nas versões anteriores do app: 1 sem nada novo, 2 com sólidos 3D e polígonos além de
    /// retângulo e triângulo, 3 com cartões que escondem a resposta, 4 com tabelas, vetores, ângulos,
    /// circuitos e moléculas.
    /// </summary>
    public const int FormatVersion = 5;

    private const string ManifestEntry = "manifest.json";
    private const string BoardEntry = "board.json";
    private const string FormatName = "mgrwb";
    private const string ImagesFolder = "images/";

    public static void Save(BoardDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrEmpty(path);

        string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        string temporary = path + ".tmp";
        using (FileStream stream = File.Create(temporary))
        {
            Write(document, stream);
        }

        File.Move(temporary, path, overwrite: true);
    }

    public static void Write(BoardDocument document, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(stream);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);

        var manifest = new JsonObject
        {
            ["format"] = FormatName,
            ["version"] = RequiredVersion(document),
            ["app"] = "MGRWhiteboard",
            ["savedAt"] = DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture),
        };
        WriteEntry(zip, ManifestEntry, manifest);

        var board = new JsonObject
        {
            ["strokes"] = new JsonArray([.. document.Strokes.Select(StrokeToJson)]),
            ["decisions"] = new JsonArray([.. document.Decisions.Select(DecisionToJson)]),
            ["expressions"] = new JsonArray([.. document.Expressions.Select(ExpressionToJson)]),
            ["items"] = new JsonArray([.. document.Items.Select(ItemToJson)]),
        };

        // Grupos e itens travados são opcionais: uma versão anterior do app abre a lousa e só não os vê.
        JsonArray groups = [.. document.Groups
            .Select(g => (Strokes: g.Strokes.Where(id => document.FindStroke(id) is not null).ToList(), Items: g.Items.Where(id => document.FindItem(id) is not null).ToList()))
            .Where(g => g.Strokes.Count + g.Items.Count >= 2)
            .Select(g => (JsonNode)new JsonObject
            {
                ["strokes"] = new JsonArray([.. g.Strokes.Select(id => (JsonNode)JsonValue.Create(id.Value))]),
                ["items"] = new JsonArray([.. g.Items.Select(id => (JsonNode)JsonValue.Create(id.Value))]),
            })];
        if (groups.Count > 0)
        {
            board["groups"] = groups;
        }

        if (document.Places.Count > 0)
        {
            board["places"] = new JsonArray([.. document.Places.Select(p => (JsonNode)new JsonObject
            {
                ["id"] = p.Id,
                ["name"] = p.Name,
                ["area"] = BoundsToJson(p.Area),
            })]);
        }

        JsonArray links = [.. document.Links
            .Where(l => l.Strokes.Any(id => document.FindStroke(id) is not null) || l.Items.Any(id => document.FindItem(id) is not null))
            .Select(l => (JsonNode)new JsonObject
            {
                ["id"] = l.Id,
                ["strokes"] = new JsonArray([.. l.Strokes.Where(id => document.FindStroke(id) is not null).Select(id => (JsonNode)JsonValue.Create(id.Value))]),
                ["items"] = new JsonArray([.. l.Items.Where(id => document.FindItem(id) is not null).Select(id => (JsonNode)JsonValue.Create(id.Value))]),
                ["place"] = l.PlaceId,
                ["board"] = l.BoardPath,
            })];
        if (links.Count > 0)
        {
            board["links"] = links;
        }

        List<ItemId> locked = [.. document.LockedItems.Where(id => document.FindItem(id) is not null)];
        if (locked.Count > 0)
        {
            board["locked"] = new JsonArray([.. locked.Select(id => (JsonNode)JsonValue.Create(id.Value))]);
        }

        WriteEntry(zip, BoardEntry, board);

        // Só as imagens ainda usadas: o documento guarda as removidas para o desfazer.
        foreach (string key in document.Items.OfType<ImageItem>().Select(i => i.ImageKey).Distinct())
        {
            ZipArchiveEntry entry = zip.CreateEntry(ImagesFolder + key, CompressionLevel.NoCompression);
            using Stream image = entry.Open();
            image.Write(document.Images[key]);
        }
    }

    public static BoardDocument Load(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Read(stream);
    }

    /// <summary>Lê uma lousa. Arquivos corrompidos ou de formato mais novo geram <see cref="InvalidDataException"/>.</summary>
    public static BoardDocument Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            JsonObject manifest = ReadEntry(zip, ManifestEntry);
            if ((string?)manifest["format"] != FormatName)
            {
                throw new InvalidDataException("O arquivo não é uma lousa do MGRWhiteboard.");
            }

            int version = (int?)manifest["version"] ?? 0;
            if (version > FormatVersion)
            {
                throw new InvalidDataException(
                    $"Esta lousa foi salva por uma versão mais nova do MGRWhiteboard (formato {version}).");
            }

            JsonObject board = ReadEntry(zip, BoardEntry);
            var document = new BoardDocument();
            foreach (JsonNode? node in Array(board, "strokes"))
            {
                document.InsertStroke(StrokeFromJson(Required(node)), document.Strokes.Count);
            }

            foreach (JsonNode? node in Array(board, "decisions"))
            {
                document.AddDecision(DecisionFromJson(Required(node)));
            }

            foreach (JsonNode? node in Array(board, "expressions"))
            {
                document.AddExpression(ExpressionFromJson(Required(node)));
            }

            foreach (ZipArchiveEntry entry in zip.Entries.Where(e => e.FullName.StartsWith(ImagesFolder, StringComparison.Ordinal) && e.Name.Length > 0))
            {
                using Stream image = entry.Open();
                using var content = new MemoryStream();
                image.CopyTo(content);
                document.AddImage(entry.Name, content.ToArray());
            }

            if (board["items"] is JsonArray items)
            {
                foreach (JsonNode? node in items)
                {
                    document.InsertItem(ItemFromJson(Required(node)), document.Items.Count);
                }
            }

            if (board["groups"] is JsonArray groups)
            {
                foreach (JsonObject group in groups.Select(Required))
                {
                    document.AddGroup(BoardGroup.Create(
                        Array(group, "strokes").Select(id => new StrokeId((Guid)id!)),
                        Array(group, "items").Select(id => new ItemId((Guid)id!))));
                }
            }

            if (board["places"] is JsonArray places)
            {
                foreach (JsonObject place in places.Select(Required))
                {
                    document.PutPlace(new BoardPlace((Guid)place["id"]!, (string?)place["name"] ?? "", BoundsFromJson(place["area"])));
                }
            }

            if (board["links"] is JsonArray savedLinks)
            {
                foreach (JsonObject link in savedLinks.Select(Required))
                {
                    document.PutLink(new BoardLink(
                        (Guid)link["id"]!,
                        [.. Array(link, "strokes").Select(id => new StrokeId((Guid)id!))],
                        [.. Array(link, "items").Select(id => new ItemId((Guid)id!))],
                        (Guid?)link["place"],
                        (string?)link["board"]));
                }
            }

            if (board["locked"] is JsonArray lockedItems)
            {
                foreach (JsonNode? id in lockedItems)
                {
                    document.SetLocked(new ItemId((Guid)id!), locked: true);
                }
            }

            return document;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException or FormatException
                                       or KeyNotFoundException or InvalidCastException or NullReferenceException)
        {
            throw new InvalidDataException("A lousa está corrompida ou incompleta.", ex);
        }
    }

    private static JsonObject StrokeToJson(Stroke stroke) => new()
    {
        ["id"] = stroke.Id.Value,
        ["kind"] = stroke.Kind switch
        {
            StrokeKind.Formula => "formula",
            StrokeKind.Highlighter => "highlighter",
            _ => "free",
        },
        ["color"] = stroke.Style.ColorArgb,
        ["width"] = stroke.Style.Width,
        ["version"] = stroke.Version,
        ["points"] = new JsonArray([.. stroke.Points.Select(PointToJson)]),
    };

    // O quarto valor é opcional. Leitores anteriores continuam usando os três primeiros.
    private static JsonNode PointToJson(InkPoint p)
    {
        var point = new JsonArray(Math.Round(p.X, 3), Math.Round(p.Y, 3), p.TimestampMs);
        if (p.Pressure is >= 0 and <= 1)
        {
            point.Add(p.Pressure.Value);
        }

        return point;
    }

    private static Stroke StrokeFromJson(JsonObject json) => new(
        new StrokeId((Guid)json["id"]!),
        [.. Array(json, "points").Select(p => Required<JsonArray>(p)).Select(p => new InkPoint(
            (double)p[0]!, (double)p[1]!, (long)p[2]!, p.Count > 3 && (float?)p[3] is >= 0 and <= 1 ? (float?)p[3] : null))],
        new StrokeStyle((uint)json["color"]!, (double)json["width"]!),
        // Versões antigas leem "highlighter" como traço livre: continua na lousa, translúcido pela cor.
        (string?)json["kind"] switch
        {
            "formula" => StrokeKind.Formula,
            "highlighter" => StrokeKind.Highlighter,
            _ => StrokeKind.Free,
        },
        (int)json["version"]!);

    private static JsonObject DecisionToJson(SymbolDecision decision) => new()
    {
        ["id"] = decision.Id,
        ["kind"] = decision.Kind switch
        {
            SymbolDecisionKind.Group => "group",
            SymbolDecisionKind.Label => "label",
            _ => "keepInk",
        },
        ["label"] = decision.Label,
        ["strokes"] = Ids(decision.StrokeIds),
    };

    private static SymbolDecision DecisionFromJson(JsonObject json) => new(
        (Guid)json["id"]!,
        StrokeIds(json, "strokes"),
        (string?)json["kind"] switch
        {
            "group" => SymbolDecisionKind.Group,
            "label" => SymbolDecisionKind.Label,
            "keepInk" => SymbolDecisionKind.KeepInk,
            var other => throw new InvalidDataException($"Tipo de decisão desconhecido: {other}"),
        },
        (string?)json["label"]);

    private static JsonObject ExpressionToJson(ConvertedExpression expression) => new()
    {
        ["id"] = expression.Id,
        ["inkBounds"] = new JsonArray(expression.InkBounds.Left, expression.InkBounds.Top, expression.InkBounds.Right, expression.InkBounds.Bottom),
        ["root"] = NodeToJson(expression.Root),
    };

    private static ConvertedExpression ExpressionFromJson(JsonObject json)
    {
        JsonArray b = Required<JsonArray>(json["inkBounds"]);
        return new ConvertedExpression(
            (Guid)json["id"]!,
            NodeFromJson(Required(json["root"])),
            new Bounds((double)b[0]!, (double)b[1]!, (double)b[2]!, (double)b[3]!));
    }

    /// <summary>A menor versão do formato que guarda tudo o que a lousa tem.</summary>
    private static int RequiredVersion(BoardDocument document) =>
        document.Items.Any(i => i is ShapeItem { Kind: ShapeKind.Curve }) ? 5
        : document.Items.Any(i => i is TableItem or VectorItem or AngleItem or CircuitItem or MoleculeItem) ? 4
        : document.Items.Any(i => i is CoverItem) ? 3
        : document.Items.Any(i => i is SolidItem or ShapeItem { Kind: ShapeKind.Polygon }) ? 2 : 1;

    private static JsonObject ItemToJson(BoardItem item)
    {
        var json = new JsonObject { ["id"] = item.Id.Value, ["version"] = item.Version };
        switch (item)
        {
            case ImageItem image:
                json["type"] = "image";
                json["image"] = image.ImageKey;
                json["placement"] = BoundsToJson(image.Placement);
                break;
            case TextItem text:
                json["type"] = "text";
                json["text"] = text.Text;
                json["placement"] = BoundsToJson(text.Placement);
                json["fontSize"] = text.FontSize;
                json["color"] = text.ColorArgb;
                if (text.IsFormula)
                {
                    json["formula"] = true;
                }

                break;
            case ShapeItem shape:
                json["type"] = "shape";
                json["kind"] = shape.Kind.ToString();
                json["points"] = new JsonArray([.. shape.Points.Select(p => (JsonNode)new JsonArray(p.X, p.Y))]);
                json["color"] = shape.Style.ColorArgb;
                json["width"] = shape.Style.Width;
                if (!shape.OriginalInk.IsEmpty)
                {
                    json["originalInk"] = new JsonArray([.. shape.OriginalInk.Select(StrokeToJson)]);
                }

                WriteFill(json, shape.Fill);
                break;
            case SolidItem solid:
                json["type"] = "solid";
                json["kind"] = solid.Kind.ToString();
                json["placement"] = BoundsToJson(solid.Placement);
                json["color"] = solid.Style.ColorArgb;
                json["width"] = solid.Style.Width;
                WriteFill(json, solid.Fill);
                break;
            case CoverItem cover:
                json["type"] = "cover";
                json["placement"] = BoundsToJson(cover.Placement);
                break;
            case VectorItem vector:
                json["type"] = "vector";
                json["start"] = new JsonArray(vector.Start.X, vector.Start.Y);
                json["end"] = new JsonArray(vector.End.X, vector.End.Y);
                json["label"] = vector.Label;
                json["components"] = vector.ShowComponents;
                json["size"] = vector.Size;
                json["color"] = vector.Style.ColorArgb;
                json["width"] = vector.Style.Width;
                break;
            case AngleItem angle:
                json["type"] = "angle";
                json["vertex"] = new JsonArray(angle.Vertex.X, angle.Vertex.Y);
                json["from"] = angle.FromDegrees;
                json["to"] = angle.ToDegrees;
                json["radius"] = angle.Radius;
                json["label"] = angle.Label;
                json["degrees"] = angle.ShowDegrees;
                json["size"] = angle.Size;
                json["color"] = angle.Style.ColorArgb;
                json["width"] = angle.Style.Width;
                break;
            case MoleculeItem molecule:
                json["type"] = "molecule";
                json["bondLength"] = molecule.BondLength;
                json["color"] = molecule.Style.ColorArgb;
                json["width"] = molecule.Style.Width;
                json["atoms"] = new JsonArray([.. molecule.Atoms.Select(a => (JsonNode)new JsonObject { ["x"] = a.X, ["y"] = a.Y, ["label"] = a.Label, ["charge"] = a.Charge })]);
                json["bonds"] = new JsonArray([.. molecule.Bonds.Select(b => (JsonNode)new JsonArray(b.A, b.B, b.Order))]);
                break;
            case CircuitItem circuit:
                json["type"] = "circuit";
                json["size"] = circuit.Size;
                json["color"] = circuit.Style.ColorArgb;
                json["width"] = circuit.Style.Width;
                json["components"] = new JsonArray([.. circuit.Components.Select(c => (JsonNode)new JsonObject
                {
                    ["part"] = c.Part.ToString(),
                    ["x"] = c.X,
                    ["y"] = c.Y,
                    ["rotation"] = c.Rotation,
                    ["label"] = c.Label,
                })]);
                json["wires"] = new JsonArray([.. circuit.Wires.Select(w => (JsonNode)new JsonObject { ["a"] = WireEndToJson(w.A), ["b"] = WireEndToJson(w.B) })]);
                break;
            case TableItem table:
                json["type"] = "table";
                json["placement"] = BoundsToJson(table.Placement);
                json["rows"] = table.Rows;
                json["columns"] = table.Columns;
                json["color"] = table.Style.ColorArgb;
                json["width"] = table.Style.Width;
                break;
            default:
                throw new NotSupportedException($"Item desconhecido: {item.GetType().Name}");
        }

        return json;
    }

    private static BoardItem ItemFromJson(JsonObject json)
    {
        var id = new ItemId((Guid)json["id"]!);
        int version = (int)json["version"]!;
        return (string?)json["type"] switch
        {
            "image" => new ImageItem(id, (string)json["image"]!, BoundsFromJson(json["placement"]), version),
            "text" => new TextItem(
                id, (string)json["text"]!, BoundsFromJson(json["placement"]), (double)json["fontSize"]!, (uint)json["color"]!, version,
                isFormula: (bool?)json["formula"] ?? false),
            "shape" => new ShapeItem(
                id,
                Enum.Parse<ShapeKind>((string)json["kind"]!),
                [.. Array(json, "points").Select(p => Required<JsonArray>(p)).Select(p => ((double)p[0]!, (double)p[1]!))],
                new StrokeStyle((uint)json["color"]!, (double)json["width"]!),
                version,
                ReadFill(json),
                json["originalInk"] is JsonArray ink ? [.. ink.Select(node => StrokeFromJson(Required(node)))] : []),
            "solid" => new SolidItem(
                id,
                Enum.Parse<SolidKind>((string)json["kind"]!),
                BoundsFromJson(json["placement"]),
                new StrokeStyle((uint)json["color"]!, (double)json["width"]!),
                version,
                ReadFill(json)),
            "cover" => new CoverItem(id, BoundsFromJson(json["placement"]), version),
            "vector" => new VectorItem(
                id, PointFromJson(json["start"]), PointFromJson(json["end"]), (string?)json["label"] ?? "",
                new StrokeStyle((uint)json["color"]!, (double)json["width"]!), (bool?)json["components"] ?? false, version, (double?)json["size"] ?? 1),
            "angle" => new AngleItem(
                id, PointFromJson(json["vertex"]), (double)json["from"]!, (double)json["to"]!, (double)json["radius"]!, (string?)json["label"] ?? "",
                new StrokeStyle((uint)json["color"]!, (double)json["width"]!), (bool?)json["degrees"] ?? true, version, (double?)json["size"] ?? 1),
            "molecule" => new MoleculeItem(
                id,
                [.. Array(json, "atoms").Select(Required).Select(a => new MoleculeAtom((double)a["x"]!, (double)a["y"]!, (string?)a["label"] ?? "", (int?)a["charge"] ?? 0))],
                [.. Array(json, "bonds").Select(b => Required<JsonArray>(b)).Select(b => new MoleculeBond((int)b[0]!, (int)b[1]!, (int)b[2]!))],
                new StrokeStyle((uint)json["color"]!, (double)json["width"]!), (double)json["bondLength"]!, version),
            "circuit" => new CircuitItem(
                id,
                [.. Array(json, "components").Select(Required).Select(c => new CircuitComponent(
                    Enum.Parse<CircuitPart>((string)c["part"]!), (double)c["x"]!, (double)c["y"]!, (int)c["rotation"]!, (string?)c["label"] ?? ""))],
                [.. Array(json, "wires").Select(Required).Select(w => new CircuitWire(WireEndFromJson(Required(w["a"])), WireEndFromJson(Required(w["b"]))))],
                new StrokeStyle((uint)json["color"]!, (double)json["width"]!), (double)json["size"]!, version),
            "table" => new TableItem(
                id, BoundsFromJson(json["placement"]), (int)json["rows"]!, (int)json["columns"]!,
                new StrokeStyle((uint)json["color"]!, (double)json["width"]!), version),
            var other => throw new InvalidDataException($"Item desconhecido no arquivo: {other}"),
        };
    }

    private static JsonArray BoundsToJson(Bounds b) => new(b.Left, b.Top, b.Right, b.Bottom);

    private static JsonObject WireEndToJson(WireEnd end) => end.Component is int c
        ? new JsonObject { ["component"] = c, ["terminal"] = end.Terminal }
        : new JsonObject { ["x"] = end.X, ["y"] = end.Y };

    private static WireEnd WireEndFromJson(JsonObject json) => json["component"] is JsonNode c
        ? WireEnd.On((int)c, (int?)json["terminal"] ?? 0)
        : WireEnd.At((double)json["x"]!, (double)json["y"]!);

    private static (double X, double Y) PointFromJson(JsonNode? node)
    {
        JsonArray point = Required<JsonArray>(node);
        return ((double)point[0]!, (double)point[1]!);
    }

    // Preenchimento é opcional no arquivo: ausente quer dizer só o contorno (como nas lousas antigas).
    private static void WriteFill(JsonObject json, FillStyle fill)
    {
        if (fill != FillStyle.None)
        {
            json["fill"] = fill == FillStyle.Solid ? "solid" : "light";
        }
    }

    private static FillStyle ReadFill(JsonObject json) => (string?)json["fill"] switch
    {
        "solid" => FillStyle.Solid,
        "light" => FillStyle.Light,
        _ => FillStyle.None,
    };

    private static Bounds BoundsFromJson(JsonNode? node)
    {
        JsonArray b = Required<JsonArray>(node);
        return new Bounds((double)b[0]!, (double)b[1]!, (double)b[2]!, (double)b[3]!);
    }

    private static JsonObject NodeToJson(MathNode node) => node switch
    {
        SymbolNode s => new JsonObject { ["type"] = "symbol", ["value"] = s.Value, ["role"] = s.Role.ToString(), ["strokes"] = Ids(s.Strokes) },
        RowNode r => new JsonObject { ["type"] = "row", ["children"] = new JsonArray([.. r.Children.Select(c => (JsonNode)NodeToJson(c))]) },
        ScriptNode s => new JsonObject
        {
            ["type"] = "script",
            ["base"] = NodeToJson(s.Base),
            ["superscript"] = s.Superscript is null ? null : NodeToJson(s.Superscript),
            ["subscript"] = s.Subscript is null ? null : NodeToJson(s.Subscript),
        },
        BinomialNode n => new JsonObject
        {
            ["type"] = "binomial",
            ["top"] = NodeToJson(n.Top),
            ["bottom"] = NodeToJson(n.Bottom),
            ["left"] = Ids(n.LeftStrokes),
            ["right"] = Ids(n.RightStrokes),
        },
        MatrixNode m => new JsonObject
        {
            ["type"] = "matrix",
            ["delimiter"] = MathText.EnvironmentOf(m.Delimiter),
            ["rows"] = new JsonArray([.. m.Rows.Select(r => (JsonNode)new JsonArray([.. r.Select(c => (JsonNode)NodeToJson(c))]))]),
            ["left"] = Ids(m.LeftStrokes),
            ["right"] = Ids(m.RightStrokes),
        },
        PrescriptNode p => new JsonObject
        {
            ["type"] = "prescript",
            ["base"] = NodeToJson(p.Base),
            ["superscript"] = p.Superscript is null ? null : NodeToJson(p.Superscript),
            ["subscript"] = p.Subscript is null ? null : NodeToJson(p.Subscript),
        },
        StackNode k => new JsonObject
        {
            ["type"] = "stack",
            ["base"] = NodeToJson(k.Base),
            ["over"] = k.Over is null ? null : NodeToJson(k.Over),
            ["under"] = k.Under is null ? null : NodeToJson(k.Under),
        },
        AccentNode a => new JsonObject
        {
            ["type"] = "accent",
            ["kind"] = a.Kind switch
            {
                AccentKind.Arrow => "arrow",
                AccentKind.Arc => "arc",
                _ => "bar",
            },
            ["base"] = NodeToJson(a.Base),
            ["mark"] = Ids(a.AccentStrokes),
        },
        RootNode o => new JsonObject
        {
            ["type"] = "root",
            ["radicand"] = NodeToJson(o.Radicand),
            ["index"] = o.Index is null ? null : NodeToJson(o.Index),
            ["radical"] = Ids(o.RadicalStrokes),
        },
        SystemNode y => new JsonObject
        {
            ["type"] = "system",
            ["lines"] = new JsonArray([.. y.Lines.Select(l => (JsonNode)NodeToJson(l))]),
            ["brace"] = Ids(y.BraceStrokes),
        },
        FractionNode f => new JsonObject
        {
            ["type"] = "fraction",
            ["numerator"] = NodeToJson(f.Numerator),
            ["denominator"] = NodeToJson(f.Denominator),
            ["bar"] = Ids(f.BarStrokes),
        },
        _ => throw new NotSupportedException($"Nó desconhecido: {node.GetType().Name}"),
    };

    private static MathNode NodeFromJson(JsonObject json) => (string?)json["type"] switch
    {
        "symbol" => new SymbolNode(
            (string)json["value"]!,
            Enum.Parse<SymbolRole>((string)json["role"]!),
            StrokeIds(json, "strokes")),
        "row" => new RowNode([.. Array(json, "children").Select(c => NodeFromJson(Required(c)))]),
        "script" => new ScriptNode(
            NodeFromJson(Required(json["base"])),
            json["superscript"] is JsonObject sup ? NodeFromJson(sup) : null,
            json["subscript"] is JsonObject sub ? NodeFromJson(sub) : null),
        "binomial" => new BinomialNode(
            NodeFromJson(Required(json["top"])),
            NodeFromJson(Required(json["bottom"])),
            StrokeIds(json, "left"),
            StrokeIds(json, "right")),
        "matrix" => new MatrixNode(
            [.. Array(json, "rows").Select(r => (ImmutableArray<MathNode>)[.. (r as JsonArray ?? throw new InvalidDataException("Linha de matriz inválida no arquivo"))
                .Select(c => NodeFromJson(Required(c)))])],
            (string?)json["delimiter"] switch
            {
                "pmatrix" => MatrixDelimiter.Parentheses,
                "bmatrix" => MatrixDelimiter.Brackets,
                "vmatrix" => MatrixDelimiter.Bars,
                "matrix" => MatrixDelimiter.None,
                var other => throw new InvalidDataException($"Delimitador de matriz desconhecido no arquivo: {other}"),
            },
            StrokeIds(json, "left"),
            StrokeIds(json, "right")),
        "prescript" => new PrescriptNode(
            NodeFromJson(Required(json["base"])),
            json["superscript"] is JsonObject preSup ? NodeFromJson(preSup) : null,
            json["subscript"] is JsonObject preSub ? NodeFromJson(preSub) : null),
        "stack" => new StackNode(
            NodeFromJson(Required(json["base"])),
            json["over"] is JsonObject over ? NodeFromJson(over) : null,
            json["under"] is JsonObject under ? NodeFromJson(under) : null),
        "accent" => new AccentNode(
            NodeFromJson(Required(json["base"])),
            (string?)json["kind"] switch
            {
                "arrow" => AccentKind.Arrow,
                "bar" => AccentKind.Bar,
                "arc" => AccentKind.Arc,
                var other => throw new InvalidDataException($"Acento desconhecido no arquivo: {other}"),
            },
            StrokeIds(json, "mark")),
        "root" => new RootNode(
            NodeFromJson(Required(json["radicand"])),
            json["index"] is JsonObject index ? NodeFromJson(index) : null,
            StrokeIds(json, "radical")),
        "system" => new SystemNode([.. Array(json, "lines").Select(l => NodeFromJson(Required(l)))], StrokeIds(json, "brace")),
        "fraction" => new FractionNode(
            NodeFromJson(Required(json["numerator"])),
            NodeFromJson(Required(json["denominator"])),
            StrokeIds(json, "bar")),
        var other => throw new InvalidDataException($"Nó desconhecido no arquivo: {other}"),
    };

    private static JsonArray Ids(IEnumerable<StrokeId> ids) => new([.. ids.Select(id => (JsonNode)JsonValue.Create(id.Value))]);

    private static ImmutableArray<StrokeId> StrokeIds(JsonObject json, string property) =>
        [.. Array(json, property).Select(n => new StrokeId((Guid)n!))];

    private static JsonArray Array(JsonObject json, string property) => Required<JsonArray>(json[property]);

    private static JsonObject Required(JsonNode? node) => Required<JsonObject>(node);

    private static T Required<T>(JsonNode? node)
        where T : JsonNode =>
        node as T ?? throw new InvalidDataException("A lousa está corrompida ou incompleta.");

    private static void WriteEntry(ZipArchive zip, string name, JsonNode content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        using var writer = new Utf8JsonWriter(stream);
        content.WriteTo(writer);
    }

    private static JsonObject ReadEntry(ZipArchive zip, string name)
    {
        ZipArchiveEntry entry = zip.GetEntry(name) ?? throw new InvalidDataException($"Falta {name} na lousa.");
        using Stream stream = entry.Open();
        return JsonNode.Parse(stream) as JsonObject ?? throw new InvalidDataException($"{name} inválido.");
    }
}
