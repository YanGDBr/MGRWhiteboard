using System.Globalization;

using Avalonia.Controls;

using MGR.Core.Expressions;
using MGR.Core.Geometry;
using MGR.Core.Ink;
using MGR.Recognition.Neural;
using MGR.Recognition.Profile;

namespace MGR.App;

/// <summary>
/// "Minha caligrafia" por fórmulas: a pessoa copia fórmulas curtas e o app descobre sozinho os traços de cada símbolo.
/// No fim, um autoteste compara a leitura com e sem o que foi ensinado, e só então o perfil é guardado. Pode parar
/// quando quiser: as primeiras fórmulas têm os símbolos mais usados.
/// </summary>
public partial class CalibrationPanel : UserControl
{
    /// <summary>Abaixo disto, a cópia provavelmente não é a fórmula mostrada: pede para conferir.</summary>
    private const double MinAlignment = 0.25;

    private readonly NeuralShapeClassifier? _model = NeuralShapeClassifier.CreateDefault();
    private readonly HandwritingProfile _start;
    private readonly List<Calibration.Copy> _copies = [];
    private int _index;
    private bool _askedToCheck;
    private bool _finished;
    private HandwritingProfile? _learned;

    // Necessário para o designer visual do Avalonia.
    public CalibrationPanel()
        : this(HandwritingProfile.Empty)
    {
    }

    public CalibrationPanel(HandwritingProfile profile)
    {
        InitializeComponent();
        _start = profile ?? throw new ArgumentNullException(nameof(profile));
        Progress.Maximum = Calibration.Formulas.Length;
        ClearButton.Click += (_, _) => Pad.Clear();
        SkipButton.Click += (_, _) => Advance();
        NextButton.Click += async (_, _) => await NextAsync();
        FinishButton.Click += async (_, _) => await FinishAsync();
        Pad.StrokesChanged += (_, _) => _askedToCheck = false;

        // Esc fecha só a calibração, sem fechar "Minha caligrafia" por trás.
        KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
        ShowFormula();
    }

    /// <summary>Disparado ao fechar: ao guardar, ao descartar ou com Esc.</summary>
    public event EventHandler? Closed;

    /// <summary>Fecha a calibração; quem a mostra tira-a da tela ao receber <see cref="Closed"/>.</summary>
    public void Close() => Closed?.Invoke(this, EventArgs.Empty);

    /// <summary>Perfil com o que foi ensinado, quando a pessoa decide guardar.</summary>
    public event EventHandler<HandwritingProfile>? Learned;

    internal int CopiedCount => _copies.Count;

    /// <summary>Confere a cópia e passa à próxima fórmula; uma cópia que não encaixa pede confirmação antes de contar.</summary>
    internal async Task NextAsync()
    {
        if (_finished)
        {
            Save();
            return;
        }

        if (Pad.IsEmpty)
        {
            Message.Text = Text("Calibration.Empty");
            return;
        }

        MathNode formula = Current;
        Stroke[] strokes = [.. Pad.Strokes.Where(s => s.Count > 0).Select(s => Stroke.Create([.. s], StrokeKind.Formula))];
        NextButton.IsEnabled = false;
        FormulaAlignmentResult? alignment = _model is null ? null : await Task.Run(() => FormulaAlignment.Align(formula, strokes, _model));
        NextButton.IsEnabled = true;
        if (alignment is null)
        {
            Message.Text = Text("Calibration.NoMatch");
            return;
        }

        if (alignment.Confidence < MinAlignment && !_askedToCheck)
        {
            _askedToCheck = true;
            Message.Text = Text("Calibration.Unsure");
            return;
        }

        _copies.Add(new Calibration.Copy(formula, [.. strokes], alignment));
        Advance();
    }

    /// <summary>Autoteste e resumo; o botão principal passa a guardar o perfil.</summary>
    internal async Task FinishAsync()
    {
        if (_finished || _copies.Count == 0 || _model is null)
        {
            Close();
            return;
        }

        _finished = true;
        SkipButton.IsVisible = ClearButton.IsVisible = Pad.IsEnabled = NextButton.IsEnabled = FinishButton.IsEnabled = false;
        Message.Text = Text("Calibration.Testing");
        HandwritingProfile learned = _copies.Aggregate(_start, (p, c) => Calibration.Absorb(p, c.Formula, c.Alignment, HandwritingPanel.RepertoireEntryFor));
        Calibration.Copy[] copies = [.. _copies];
        (int before, int after, int total) = await Task.Run(() => Calibration.Check(_start, copies, _model, HandwritingPanel.RepertoireEntryFor));
        _learned = learned;
        Message.Text = Format(after >= before ? "Calibration.Better" : "Calibration.Worse", before, after, total, learned.Samples.Length - _start.Samples.Length);
        NextButton.Content = Text("Calibration.Save");
        FinishButton.Content = Text("Calibration.Discard");
        NextButton.IsEnabled = FinishButton.IsEnabled = true;
        // Se piorou, o caminho fácil é não guardar.
        NextButton.Classes.Set("accent", after >= before);
        FinishButton.Classes.Set("accent", after < before);
    }

    internal void SetInk(IEnumerable<IEnumerable<InkPoint>> strokes) => Pad.SetStrokes(strokes);

    private MathNode Current => MathTextParser.Parse(Calibration.Formulas[_index]);

    private void Save()
    {
        if (_learned is { } profile)
        {
            Learned?.Invoke(this, profile);
        }

        Close();
    }

    private async void Advance()
    {
        Pad.Clear();
        Message.Text = Text("Calibration.Hint");
        _index++;
        if (_index < Calibration.Formulas.Length)
        {
            ShowFormula();
            return;
        }

        Progress.Value = _index;
        await FinishAsync();
    }

    private void ShowFormula()
    {
        Model.Formula = Current;
        Progress.Value = _index;
        ProgressText.Text = Format("Calibration.Progress", _index + 1, Calibration.Formulas.Length);
    }

    private static string Text(string key) => Avalonia.Application.Current?.FindResource(key) as string ?? key;

    private static string Format(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, Text(key), args);
}
