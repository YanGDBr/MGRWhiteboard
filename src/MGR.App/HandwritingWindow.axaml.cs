using System.Globalization;

using Avalonia.Controls;
using Avalonia.Layout;

using MGR.App.Board;
using MGR.Core.Geometry;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.App;

/// <summary>
/// "Minha caligrafia": a pessoa escolhe um símbolo, desenha exemplos, vê na hora como seriam
/// lidos (e se conflitam com outro símbolo) e testa uma escrita nova com e sem o perfil.
/// Cada alteração é salva imediatamente no perfil local.
/// </summary>
public partial class HandwritingWindow : Window
{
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
    ];

    private readonly IReadOnlyList<ShapeTemplate> _defaults;
    private readonly ShapeRecognizer _defaultRecognizer;
    private readonly string _profilePath;
    private HandwritingProfile _profile;
    private ShapeRecognizer _profileRecognizer;

    // Necessário para o designer visual do Avalonia.
    public HandwritingWindow()
        : this(HandwritingProfile.Empty, Path.GetTempFileName(), DefaultTemplates.Create())
    {
    }

    public HandwritingWindow(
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
        _defaultRecognizer = new ShapeRecognizer(defaults);
        _profileRecognizer = profile.CreateRecognizer(defaults);

        ShapeList.ItemsSource = Repertoire.Select(Label).ToList();
        ShapeList.SelectionChanged += (_, _) => ShowShape();
        TeachPad.StrokesChanged += (_, _) => CheckSample();
        TestPad.StrokesChanged += (_, _) => RunTest();
        ClearTeachButton.Click += (_, _) => TeachPad.Clear();
        ClearTestButton.Click += (_, _) => TestPad.Clear();
        SaveButton.Click += (_, _) => SaveSample();

        ShapeList.SelectedIndex = Math.Max(0, Array.IndexOf(Repertoire, initialShape ?? ShapeClasses.X));
        if (initialStrokes is not null)
        {
            TeachPad.SetStrokes(initialStrokes);
        }
    }

    /// <summary>Disparado a cada exemplo salvo ou apagado, com o perfil novo já gravado em disco.</summary>
    public event EventHandler<HandwritingProfile>? ProfileChanged;

    private string SelectedShape => Repertoire[Math.Max(0, ShapeList.SelectedIndex)];

    private static string Text(string key) =>
        Avalonia.Application.Current?.FindResource(key) as string ?? key;

    private static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Text(key), args);

    private static string Label(string shapeClass) => Text($"Shape.{shapeClass}");

    private static string Short(string shapeClass) => Label(shapeClass).Split(' ')[0];

    private void ShowShape()
    {
        Instruction.Text = Format("Profile.Instruction", Short(SelectedShape), _profile.CountFor(SelectedShape));
        TeachPad.Clear();
        RefreshSamples();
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

        string Read(ShapeRecognizer recognizer)
        {
            var candidates = recognizer.Classify(TestPad.Strokes);
            return candidates.IsEmpty ? Text("Profile.Nothing") : Short(candidates[0].ShapeClass);
        }

        TestText.Text = Format("Profile.TestResult", Read(_defaultRecognizer), Read(_profileRecognizer));
    }

    private void UpdateProfile(HandwritingProfile profile)
    {
        HandwritingProfileStore.Save(profile, _profilePath);
        _profile = profile;
        _profileRecognizer = profile.CreateRecognizer(_defaults);
        Instruction.Text = Format("Profile.Instruction", Short(SelectedShape), _profile.CountFor(SelectedShape));
        RefreshSamples();
        RunTest();
        ProfileChanged?.Invoke(this, profile);
    }

    private void RefreshSamples()
    {
        SamplesPanel.Children.Clear();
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
            delete.Click += (_, _) => UpdateProfile(_profile.Remove(sample.Id));

            SamplesPanel.Children.Add(new Grid
            {
                Margin = new Avalonia.Thickness(0, 0, 8, 8),
                Children = { thumbnail, delete },
            });
        }
    }
}
