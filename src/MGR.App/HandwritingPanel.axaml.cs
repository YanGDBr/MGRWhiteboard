using System.Globalization;

using Avalonia.Controls;
using Avalonia.Layout;

using MGR.App.Board;
using MGR.Core.Geometry;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.App;

/// <summary>
/// "Minha caligrafia": a pessoa escolhe um símbolo na grade (agrupada por categoria, com o número de
/// exemplos de cada um), desenha exemplos, vê na hora como seriam lidos (e se conflitam com outro
/// símbolo) e testa uma escrita nova com e sem o perfil. Cada alteração é salva imediatamente.
/// </summary>
public partial class HandwritingPanel : UserControl
{
    /// <summary>
    /// Símbolos que só o modelo neural lê (letras, gregas, parênteses, relações): o rótulo é o próprio
    /// símbolo. Ordem: minúsculas, maiúsculas, gregas e o resto.
    /// </summary>
    private static readonly string[] OtherSymbols =
    [
        .. NeuralShapeClassifier.Vocabulary.Concat(NeuralShapeClassifier.SameShapeUppercase)
            .Where(label => ShapeMeanings.ShapeOf(label) is null && label != "·")
            .OrderBy(label => label switch
            {
                [>= 'a' and <= 'z'] => 0,
                [>= 'A' and <= 'Z'] => 1,
                [>= '\u0370' and <= '\u03FF'] => 2,
                _ => 3,
            })
            .ThenBy(label => label, StringComparer.Ordinal),
    ];

    private static readonly string[] Repertoire =
    [
        ShapeClasses.X,
        .. Enumerable.Range(0, 10).Select(ShapeClasses.Digit),
        ShapeClasses.Plus,
        ShapeClasses.HorizontalLine,
        ShapeClasses.EqualsSign,
        ShapeClasses.ArrowRight,
        ShapeClasses.ArrowLeft,
        ShapeClasses.HarpoonRight,
        ShapeClasses.HarpoonLeft,
        .. OtherSymbols,
    ];

    /// <summary>Categorias da grade, na ordem em que aparecem.</summary>
    private static readonly (string Key, Func<string, bool> Belongs)[] Groups =
    [
        ("Profile.Group.Digits", s => ShapeClasses.IsDigit(s)),
        ("Profile.Group.Lowercase", s => s is [>= 'a' and <= 'z']),
        ("Profile.Group.Operators", s => !ShapeClasses.IsDigit(s) && s is not [>= 'a' and <= 'z'] && s is not [>= 'A' and <= 'Z'] && s is not [>= '\u0370' and <= '\u03FF']),
        ("Profile.Group.Uppercase", s => s is [>= 'A' and <= 'Z']),
        ("Profile.Group.Greek", s => s is [>= '\u0370' and <= '\u03FF']),
    ];

    /// <summary>Botões de cada símbolo (um na grade completa e, nos essenciais, outro no grupo deles).</summary>
    private readonly Dictionary<string, List<(Button Tile, TextBlock Badge)>> _tiles = new(StringComparer.Ordinal);
    private string _selectedShape = ShapeClasses.X;
    private readonly IReadOnlyList<ShapeTemplate> _defaults;
    private readonly NeuralShapeClassifier? _neural = NeuralShapeClassifier.CreateDefault();
    private readonly ISymbolClassifier _defaultRecognizer;
    private readonly string _profilePath;
    private HandwritingProfile _profile;
    private ISymbolClassifier _profileRecognizer;

    // Necessário para o designer visual do Avalonia.
    public HandwritingPanel()
        : this(HandwritingProfile.Empty, Path.GetTempFileName(), DefaultTemplates.Create())
    {
    }

    public HandwritingPanel(
        HandwritingProfile profile,
        string profilePath,
        IReadOnlyList<ShapeTemplate> defaults,
        string? initialShape = null,
        IReadOnlyList<IReadOnlyList<InkPoint>>? initialStrokes = null)
    {
        InitializeComponent();
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _profilePath = profilePath;
        _defaults = defaults;
        _defaultRecognizer = (ISymbolClassifier?)_neural ?? new ShapeRecognizer(defaults);
        _profileRecognizer = CreateProfileRecognizer(profile);

        BuildTiles();
        TeachPad.StrokesChanged += (_, _) => CheckSample();
        TestPad.StrokesChanged += (_, _) => RunTest();
        ClearTeachButton.Click += (_, _) => TeachPad.Clear();
        ClearTestButton.Click += (_, _) => TestPad.Clear();
        SaveButton.Click += (_, _) => SaveSample();
        CalibrateButton.Click += (_, _) => OpenCalibration();
        FocusButton.Click += (_, _) => OpenFocus();
        ShowAllButton.Click += (_, _) => ShowAllSymbols(!SymbolGroups.IsVisible);
        CloseButton.Click += (_, _) => Close();

        // Com a calibração aberta, a Esc fecha só ela (o foco pode ter ficado no botão que a abriu).
        KeyDown += (_, e) =>
        {
            if (e.Key != Avalonia.Input.Key.Escape)
            {
                return;
            }

            if (FocusHost.Child is FocusTeachPanel focus)
            {
                focus.Close();
                e.Handled = true;
            }
            else if (CalibrationHost.Child is CalibrationPanel calibration)
            {
                calibration.Close();
                e.Handled = true;
            }
        };

        Teach(initialShape, initialStrokes);
    }

    /// <summary>
    /// Entrada da lista para um símbolo da lousa: a própria entrada, a classe de forma do significado
    /// ("+" → "plus") ou a barra de fração ("—", desenhada como "−"). Nulo se o símbolo não pode ser ensinado.
    /// </summary>
    internal static string? RepertoireEntryFor(string symbol)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        string? entry = symbol == "—" ? ShapeClasses.HorizontalLine : ShapeMeanings.ShapeOf(symbol) ?? symbol;
        return Array.IndexOf(Repertoire, entry) >= 0 ? entry : Array.IndexOf(Repertoire, symbol) >= 0 ? symbol : null;
    }

    /// <summary>Seleciona o símbolo e, se houver, coloca o desenho na área de ensinar (janela já aberta ou nova).</summary>
    internal void Teach(string? symbol, IReadOnlyList<IReadOnlyList<InkPoint>>? strokes)
    {
        string? entry = symbol is null ? null : RepertoireEntryFor(symbol);
        SelectShape(entry ?? ShapeClasses.X);
        if (entry is not null && strokes is not null)
        {
            TeachPad.SetStrokes(strokes);
        }
    }

    /// <summary>
    /// O perfil mudou fora desta janela (uma correção na lousa virou exemplo): passa a mostrar e a usar o
    /// novo, para que salvar daqui não apague o exemplo que chegou.
    /// </summary>
    internal void UseProfile(HandwritingProfile profile)
    {
        _profile = profile ?? throw new ArgumentNullException(nameof(profile));
        _profileRecognizer = CreateProfileRecognizer(profile);
        ShowCounts();
        RunTest();
    }

    /// <summary>Disparado a cada exemplo salvo ou apagado, com o perfil novo já gravado em disco.</summary>
    public event EventHandler<HandwritingProfile>? ProfileChanged;

    private string SelectedShape => _selectedShape;

    /// <summary>
    /// Monta a grade de símbolos: um título por categoria e um botão por símbolo, com o número de exemplos. A grade
    /// começa só com os essenciais; "Mostrar todos" abre as categorias completas.
    /// </summary>
    private void BuildTiles()
    {
        EssentialGroups.Children.Add(TileGroup("Profile.Group.Essentials", EssentialSymbols.All));
        foreach ((string key, Func<string, bool> belongs) in Groups)
        {
            SymbolGroups.Children.Add(TileGroup(key, Repertoire.Where(belongs)));
        }
    }

    private StackPanel TileGroup(string key, IEnumerable<string> shapes)
    {
        {
            var tiles = new WrapPanel();
            foreach (string shape in shapes)
            {
                var badge = new TextBlock { Classes = { "badge" } };
                var tile = new Button
                {
                    Classes = { "symbolTile" },
                    Content = new Grid
                    {
                        Children =
                        {
                            new TextBlock { Text = Short(shape), FontSize = 18, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                            badge,
                        },
                    },
                };
                ToolTip.SetTip(tile, Label(shape));
                tile.Click += (_, _) => SelectShape(shape);
                tiles.Children.Add(tile);
                if (!_tiles.TryGetValue(shape, out List<(Button, TextBlock)>? list))
                {
                    _tiles[shape] = list = [];
                }

                list.Add((tile, badge));
            }

            return new StackPanel
            {
                Spacing = 6,
                Children = { new TextBlock { Text = Text(key), Classes = { "hint" } }, tiles },
            };
        }
    }

    /// <summary>Mostra a grade completa (todas as categorias) ou só os essenciais.</summary>
    internal void ShowAllSymbols(bool all)
    {
        SymbolGroups.IsVisible = all;
        EssentialGroups.IsVisible = !all;
        ShowAllButton.Content = Text(all ? "Profile.ShowEssentials" : "Profile.ShowAll");
    }

    private void SelectShape(string shape)
    {
        _selectedShape = shape;
        foreach ((string key, List<(Button Tile, TextBlock Badge)> tiles) in _tiles)
        {
            foreach ((Button tile, _) in tiles)
            {
                tile.Classes.Set("selected", key == shape);
            }
        }

        // Um símbolo fora dos essenciais (vindo de uma correção na lousa) abre a grade completa.
        if (!EssentialSymbols.All.Contains(shape))
        {
            ShowAllSymbols(true);
        }

        ShowShape();
    }

    /// <summary>Número de exemplos de cada símbolo na grade e do símbolo escolhido no cabeçalho.</summary>
    private void ShowCounts()
    {
        foreach ((string shape, List<(Button Tile, TextBlock Badge)> tiles) in _tiles)
        {
            int count = _profile.CountFor(shape);
            foreach ((_, TextBlock badge) in tiles)
            {
                badge.Text = count.ToString(CultureInfo.CurrentCulture);
                badge.IsVisible = count > 0;
            }
        }

        int taught = EssentialSymbols.All.Count(s => EssentialSymbols.IsTaught(_profile.CountFor, s));
        FocusProgressText.Text = taught == EssentialSymbols.All.Count
            ? Text("Profile.Focus.Done")
            : Format("Profile.Focus.Progress", taught, EssentialSymbols.All.Count);

        Instruction.Text = Format("Profile.Instruction", Short(SelectedShape), _profile.CountFor(SelectedShape));
        RefreshSamples();
    }

    private static string Text(string key) =>
        Avalonia.Application.Current?.FindResource(key) as string ?? key;

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Text(key), args);

    /// <summary>Nome do símbolo na lista: a descrição dos recursos, ou o próprio símbolo quando não há.</summary>
    private static string Label(string shapeClass) =>
        Avalonia.Application.Current?.FindResource($"Shape.{shapeClass}") as string ?? shapeClass;

    /// <summary>Mesmo classificador da lousa: o modelo neural com o perfil, ou o $Q se o modelo não carregar.</summary>
    private ISymbolClassifier CreateProfileRecognizer(HandwritingProfile profile) =>
        (ISymbolClassifier?)_neural?.WithProfile(profile) ?? profile.CreateRecognizer(_defaults);

    private static string Short(string shapeClass) => Label(shapeClass).Split(' ')[0];

    private void ShowShape()
    {
        SelectedGlyph.Text = Short(SelectedShape);
        SelectedName.Text = Label(SelectedShape);
        TeachPad.Clear();
        ShowCounts();
    }

    private void CheckSample()
    {
        ConflictText.Text = string.Empty;
        if (TeachPad.IsEmpty)
        {
            CheckText.Text = string.Empty;
            SaveButton.IsEnabled = false;
            return;
        }

        SaveButton.IsEnabled = true;
        SampleCheckResult check = SampleCheck.Check(_profileRecognizer, SelectedShape, TeachPad.Strokes);
        CheckText.Text = Format("Profile.ReadAs", check.RecognizedAs is null ? Text("Profile.Nothing") : Short(check.RecognizedAs));
        if (check.ConflictsWith is not null)
        {
            ConflictText.Text = Format("Profile.Conflict", Short(check.ConflictsWith));
        }
    }

    /// <summary>Abre a cópia de fórmulas por cima, dentro deste painel; fecha ao terminar, descartar ou com Esc.</summary>
    internal CalibrationPanel OpenCalibration()
    {
        var calibration = new CalibrationPanel(_profile);
        calibration.Learned += (_, profile) => UpdateProfile(profile);
        calibration.Closed += (_, _) =>
        {
            CalibrationHost.Child = null;
            CalibrationHost.IsVisible = false;
        };
        CalibrationHost.Child = calibration;
        CalibrationHost.IsVisible = true;
        return calibration;
    }

    /// <summary>
    /// Abre o modo foco por cima, dentro deste painel: os essenciais um por vez, cada exemplo salvo na hora.
    /// "Mais símbolos" volta ao painel com a grade completa; "Voltar à lousa" fecha tudo.
    /// </summary>
    internal FocusTeachPanel OpenFocus()
    {
        var focus = new FocusTeachPanel(_profile, UpdateProfile, () => _profileRecognizer);
        void CloseFocus()
        {
            FocusHost.Child = null;
            FocusHost.IsVisible = false;
        }

        focus.Closed += (_, _) => CloseFocus();
        focus.MoreSymbolsRequested += (_, _) =>
        {
            CloseFocus();
            ShowAllSymbols(true);
        };
        focus.BackToBoardRequested += (_, _) =>
        {
            CloseFocus();
            Close();
        };
        FocusHost.Child = focus;
        FocusHost.IsVisible = true;
        return focus;
    }

    /// <summary>Disparado ao fechar (✕, Esc ou clique fora do painel).</summary>
    public event EventHandler? Closed;

    /// <summary>Fecha o painel (e a calibração, se estiver aberta).</summary>
    public void Close()
    {
        if (FocusHost.Child is FocusTeachPanel focus)
        {
            focus.Close();
        }

        if (CalibrationHost.Child is CalibrationPanel calibration)
        {
            calibration.Close();
        }

        Closed?.Invoke(this, EventArgs.Empty);
    }

    private void SaveSample()
    {
        if (TeachPad.IsEmpty)
        {
            return;
        }

        UpdateProfile(_profile.Add(PersonalSample.Create(SelectedShape, TeachPad.Strokes)));
        TeachPad.Clear();
        CheckText.Text = Text("Profile.SavedStatus");
    }

    private void RunTest()
    {
        if (TestPad.IsEmpty)
        {
            TestText.Text = string.Empty;
            return;
        }

        string Read(ISymbolClassifier recognizer)
        {
            string? best = recognizer.ClassifyBatch([TestPad.Strokes])[0].FirstOrDefault(c => !c.IsJunk).ShapeClass;
            return best is null ? Text("Profile.Nothing") : Short(best);
        }

        TestText.Text = Format("Profile.TestResult", Read(_defaultRecognizer), Read(_profileRecognizer));
    }

    private void UpdateProfile(HandwritingProfile profile)
    {
        HandwritingProfileStore.Save(profile, _profilePath);
        _profile = profile;
        _profileRecognizer = CreateProfileRecognizer(profile);
        ShowCounts();
        RunTest();
        ProfileChanged?.Invoke(this, profile);
    }

    private void RefreshSamples()
    {
        SamplesPanel.Children.Clear();
        NoSamplesText.IsVisible = _profile.CountFor(SelectedShape) == 0;
        foreach (PersonalSample sample in _profile.SamplesFor(SelectedShape))
        {
            var thumbnail = new InkPad { IsReadOnly = true, Width = 84, Height = 84 };
            thumbnail.SetStrokes(sample.Strokes.Select(s => (IEnumerable<InkPoint>)s));
            var delete = new Button
            {
                Content = "×",
                Padding = new Avalonia.Thickness(6, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
            };
            ToolTip.SetTip(delete, Text("Profile.Delete"));
            if (sample.Source == SampleSource.Correction)
            {
                ToolTip.SetTip(thumbnail, Text("Profile.FromCorrection"));
            }
            delete.Click += (_, _) => UpdateProfile(_profile.Remove(sample.Id));

            SamplesPanel.Children.Add(new Grid { Children = { thumbnail, delete } });
        }
    }
}
