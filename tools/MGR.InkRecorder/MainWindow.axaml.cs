using System.Globalization;
using System.Text;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

using MGR.Core.Expressions;
using MGR.Recognition;
using MGR.Recognition.Evaluation;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;
using MGR.Recognition.Shapes;

namespace MGR.InkRecorder;

public sealed partial class MainWindow : Window
{
    private static readonly CultureInfo Portuguese = CultureInfo.GetCultureInfo("pt-BR");
    private readonly string _samplesDirectory = RecorderFiles.FindSamplesDirectory();
    // A pré-anotação usa a caligrafia cadastrada em "Minha caligrafia", como a lousa.
    private readonly ISymbolClassifier _shapes = CreateClassifier(LoadProfile());

    /// <summary>Pré-anotação com o mesmo classificador do app: neural com o perfil, ou $Q se o modelo não carregar.</summary>
    private static ISymbolClassifier CreateClassifier(HandwritingProfile profile) =>
        (ISymbolClassifier?)NeuralShapeClassifier.CreateDefault()?.WithProfile(profile) ?? profile.CreateRecognizer(DefaultTemplates.Create());

    private static HandwritingProfile LoadProfile()
    {
        try
        {
            return HandwritingProfileStore.Load(HandwritingProfileStore.DefaultPath);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or UnauthorizedAccessException)
        {
            return HandwritingProfile.Empty;
        }
    }
    private readonly HashSet<int> _selected = [];
    private readonly CompositeFormat _progressFormat;
    private readonly CompositeFormat _savedFormat;
    private IReadOnlyList<string> _prompts = [];
    private string _writer = string.Empty;
    private string _device = string.Empty;
    private SampleSplit _split;
    private int _promptIndex;
    private InkAnnotation? _annotation;
    private bool _updatingLabel;

    public MainWindow()
    {
        InitializeComponent();
        Expected.TextChanged += (_, _) => UpdateSaveState();
        _progressFormat = CompositeFormat.Parse(Text("Writing.Progress"));
        _savedFormat = CompositeFormat.Parse(Text("Result.Saved"));
        Pad.StrokesChanged += OnStrokesChanged;
        Pad.StrokeClicked += SelectStroke;
        GroupLabel.TextChanging += OnLabelChanging;
        Opened += (_, _) => Writer.Focus();
    }

    private string CurrentPrompt => _prompts[_promptIndex];

    private bool IsScribblePrompt => string.Equals(CurrentPrompt, RecorderFiles.ScribblePrompt, StringComparison.OrdinalIgnoreCase);

    internal static string Text(string key) => (string)Application.Current!.FindResource(key)!;

    private void Start(object? sender, RoutedEventArgs e)
    {
        string writer = Writer.Text?.Trim() ?? string.Empty;
        string device = Device.Text?.Trim() ?? string.Empty;
        if (writer.Length == 0 || !writer.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
        {
            ShowSetupError("Setup.InvalidWriter");
            Writer.Focus();
            return;
        }

        if (device.Length == 0)
        {
            ShowSetupError("Setup.MissingDevice");
            Device.Focus();
            return;
        }

        try
        {
            _prompts = RecorderFiles.LoadPrompts(_samplesDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowSetupError("Setup.PromptError");
            return;
        }

        if (_prompts.Count == 0)
        {
            ShowSetupError("Setup.EmptyPrompts");
            return;
        }

        _writer = writer;
        _device = device;
        _split = SplitPicker.SelectedIndex switch
        {
            1 => SampleSplit.Validation,
            2 => SampleSplit.Test,
            _ => SampleSplit.Train,
        };
        _promptIndex = 0;
        Setup.IsVisible = false;
        Work.IsVisible = true;
        BeginPrompt();
    }

    private void ShowSetupError(string key)
    {
        SetupStatus.Text = Text(key);
        SetupStatus.IsVisible = true;
    }

    private void BeginPrompt()
    {
        ShowWriting();
        Pad.Clear();
        // O roteiro pode ser escrito como se digita ("x^2 + 2x = 3"): a tela mostra a fórmula legível
        // (x² + 2x = 3) e a estrutura esperada fica no formato que o avaliador compara (x^{2}+2x=3).
        if (!IsScribblePrompt && MathTextParser.TryParse(CurrentPrompt, out MathNode? node, out int _) && node is not null)
        {
            Target.Text = MGR.Rendering.ReadableText.Format(node);
            Expected.Text = MathText.Format(node);
        }
        else
        {
            Target.Text = CurrentPrompt;
            Expected.Text = CurrentPrompt;
        }
        Progress.Text = string.Format(Portuguese, _progressFormat, _promptIndex + 1, _prompts.Count);
    }

    private void ShowWriting()
    {
        _selected.Clear();
        Pad.ShowAnnotation(null, _selected);
        AnnotationActions.IsVisible = false;
        WritingActions.IsVisible = true;
        Instruction.Text = Text(IsScribblePrompt ? "Writing.Scribble" : "Writing.Instruction");
    }

    private void OnStrokesChanged(object? sender, EventArgs e)
    {
        _annotation = null;
        bool hasStrokes = Pad.Strokes.Count > 0;
        UndoStrokeButton.IsEnabled = hasStrokes;
        ClearButton.IsEnabled = hasStrokes;
        AnnotateButton.IsEnabled = hasStrokes;
    }

    private void UndoStroke(object? sender, RoutedEventArgs e) => Pad.UndoStroke();

    private void Clear(object? sender, RoutedEventArgs e) => Pad.Clear();

    private async void Annotate(object? sender, RoutedEventArgs e)
    {
        if (!WritingActions.IsEnabled)
        {
            return;
        }

        Pad.CompleteActiveStroke();
        if (Pad.Strokes.Count == 0)
        {
            return;
        }

        if (_annotation is null)
        {
            if (IsScribblePrompt)
            {
                _annotation = InkAnnotation.ForScribble(Pad.Strokes.Count);
            }
            else
            {
                SampleStroke[] strokes = [.. Pad.Strokes];
                WritingActions.IsEnabled = false;
                Pad.IsEnabled = false;
                WritingStatus.Text = Text("Writing.Recognizing");
                try
                {
                    _annotation = await Task.Run(() => InkAnnotation.PreAnnotate(strokes, new ExpressionRecognizer(_shapes)));
                }
                finally
                {
                    WritingStatus.Text = null;
                    Pad.IsEnabled = true;
                    WritingActions.IsEnabled = true;
                }
            }
        }

        WritingActions.IsVisible = false;
        AnnotationActions.IsVisible = true;
        GroupActions.IsVisible = !IsScribblePrompt;
        Instruction.Text = Text(IsScribblePrompt ? "Annotation.Scribble" : "Annotation.Instruction");
        RefreshSelection();
    }

    private void BackToWriting(object? sender, RoutedEventArgs e) => ShowWriting();

    private void SelectStroke(object? sender, int index)
    {
        if (IsScribblePrompt)
        {
            return;
        }

        if (!_selected.Add(index))
        {
            _selected.Remove(index);
        }

        RefreshSelection();
    }

    private void Group(object? sender, RoutedEventArgs e)
    {
        _annotation!.GroupSelection(_selected);
        RefreshSelection();
        GroupLabel.Focus();
    }

    private void Separate(object? sender, RoutedEventArgs e)
    {
        if (_annotation!.SelectedGroup(_selected) is { } group)
        {
            _annotation.Separate(group);
            _selected.Clear();
            RefreshSelection();
        }
    }

    private void OnLabelChanging(object? sender, TextChangingEventArgs e)
    {
        if (!_updatingLabel && _annotation?.SelectedGroup(_selected) is { } group)
        {
            string label = GroupLabel.Text?.Trim() ?? string.Empty;
            _annotation.SetLabel(group, label.Length > 0 ? label : null);
            Pad.InvalidateVisual();
            UpdateSaveState();
        }
    }

    private void MarkScribble(object? sender, RoutedEventArgs e) => GroupLabel.Text = SampleSymbol.ScribbleLabel;

    private void RefreshSelection()
    {
        StrokeGroup? group = _annotation!.SelectedGroup(_selected);
        GroupButton.IsEnabled = _selected.Count > 0 && (group is null || _selected.Count < group.Indices.Length);
        SeparateButton.IsEnabled = group is { Indices.Length: > 1 };
        GroupLabel.IsEnabled = group is not null;
        MarkScribbleButton.IsEnabled = group is not null;

        _updatingLabel = true;
        GroupLabel.Text = group?.Label;
        _updatingLabel = false;

        Pad.ShowAnnotation(_annotation, _selected);
        UpdateSaveState();
    }

    private void UpdateSaveState()
    {
        bool complete = _annotation?.IsComplete == true;
        if (!complete)
        {
            SaveButton.IsEnabled = false;
            AnnotationStatus.Text = Text("Annotation.MissingLabels");
            return;
        }

        // A anotação é a resposta certa da amostra: precisa bater com a estrutura esperada.
        string expected = Expected.Text?.Trim() ?? string.Empty;
        bool checkable = expected.Length > 0 && !(IsScribblePrompt && string.Equals(expected, CurrentPrompt, StringComparison.OrdinalIgnoreCase));
        if (checkable)
        {
            (var missing, var extra) = ExpectedSymbols.Compare(
                expected, _annotation!.ToSampleSymbols(Pad.Strokes).Select(s => s.Label));
            if (missing.Length > 0 || extra.Length > 0)
            {
                SaveButton.IsEnabled = false;
                AnnotationStatus.Text = Text("Annotation.Mismatch")
                    .Replace("{0}", missing.Length == 0 ? "—" : string.Join(" ", missing), StringComparison.Ordinal)
                    .Replace("{1}", extra.Length == 0 ? "—" : string.Join(" ", extra), StringComparison.Ordinal);
                return;
            }
        }

        SaveButton.IsEnabled = true;
        AnnotationStatus.Text = null;
    }

    private void Save(object? sender, RoutedEventArgs e)
    {
        if (_annotation is not { IsComplete: true } annotation)
        {
            return;
        }

        string expected = Expected.Text?.Trim() ?? string.Empty;
        if (IsScribblePrompt && string.Equals(expected, CurrentPrompt, StringComparison.OrdinalIgnoreCase))
        {
            expected = string.Empty;
        }

        var sample = new InkSample(_writer, _split, expected, [.. Pad.Strokes],
            annotation.ToSampleSymbols(Pad.Strokes), DateTimeOffset.Now, _device);
        try
        {
            RecorderFiles.Save(sample, _samplesDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AnnotationStatus.Text = Text("Annotation.SaveError");
            return;
        }

        _promptIndex++;
        if (_promptIndex < _prompts.Count)
        {
            BeginPrompt();
            return;
        }

        _selected.Clear();
        Pad.ShowAnnotation(null, _selected);
        Pad.Clear();
        Work.IsVisible = false;
        Result.Text = string.Format(Portuguese, _savedFormat, _prompts.Count);
        Complete.IsVisible = true;
    }

    private void Restart(object? sender, RoutedEventArgs e)
    {
        Complete.IsVisible = false;
        SetupStatus.IsVisible = false;
        Writer.Text = null;
        Device.Text = Text("Setup.DefaultDevice");
        SplitPicker.SelectedIndex = 0;
        Setup.IsVisible = true;
        Writer.Focus();
    }
}