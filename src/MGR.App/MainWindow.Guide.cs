using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.Core.Expressions;
using MGR.Core.Ink;

namespace MGR.App;

public partial class MainWindow
{
    private const int GuideComplete = 10;
    private static readonly string[] Lessons = ["Write", "Correct", "Undo", "Move", "Pen", "Shape", "Library"];
    private IReadOnlyCollection<StrokeId>? _lessonStrokes;
    private bool _changedColor;
    private bool _changedWidth;

    private void SetUpGuide()
    {
        TutorialMenuItem.Click += (_, _) => StartGuide(0);
        WritingTipsMenuItem.Click += (_, _) => ShowWritingTips();
        HelpShortcutsMenuItem.Click += (_, _) => OpenCommandPalette();
        LessonNext.Click += (_, _) => AdvanceLesson(_settings.TutorialStep);
        LessonTips.Click += (_, _) => ShowWritingTips();
        LessonClose.Click += (_, _) => ConfirmSkip();
        LessonCard.LayoutUpdated += (_, _) => PositionGuide();
        Board.ScaleChanged += (_, _) => PositionGuide();
        Board.ViewPanned += (_, _) => PositionGuide();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime)
        {
            Opened += (_, _) =>
            {
                if (RecoveryBanner.IsVisible)
                {
                    RecoveryBanner.PropertyChanged += AfterRecovery;
                }
                else
                {
                    ResumeGuide();
                }
            };
        }
    }

    private void AfterRecovery(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == IsVisibleProperty && !RecoveryBanner.IsVisible)
        {
            RecoveryBanner.PropertyChanged -= AfterRecovery;
            Dispatcher.UIThread.Post(ResumeGuide);
        }
    }

    private bool NeedsExamples => !_settings.SkipHandwritingReminder
        && EssentialSymbols.All.Any(s => !EssentialSymbols.IsTaught(_profile.CountFor, s));

    internal void ResumeGuide()
    {
        if (_settings.TutorialStep < GuideComplete)
        {
            StartGuide(_settings.TutorialStep);
        }
        else if (NeedsExamples)
        {
            InviteHandwriting(GuideComplete);
        }
    }

    private static TextBlock GuideText(string key, double size = 15) => new()
    {
        Text = Text(key),
        FontSize = size,
        TextWrapping = TextWrapping.Wrap,
        FontWeight = size > 15 ? FontWeight.SemiBold : FontWeight.Normal,
    };

    private static Button GuideButton(string key, Action run, bool primary = false)
    {
        var button = new Button
        {
            Content = GuideText(key, 14),
            Classes = { "action" },
            Margin = new Thickness(0, 4, 8, 4),
            MaxWidth = 430,
            MinWidth = 100,
        };
        if (primary)
        {
            button.Classes.Add("primary");
        }

        button.Click += (_, _) => run();
        return button;
    }

    private void ShowGuidePanel(string title, IEnumerable<Control> body, IEnumerable<Button> buttons, Action close)
    {
        var column = new StackPanel { Margin = new Thickness(32, 30, 28, 26), Spacing = 16 };
        column.Children.Add(GuideText(title, 24));
        column.Children.AddRange(body);
        var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        actions.Children.AddRange(buttons);
        column.Children.Add(actions);
        var panel = new ScrollViewer { Width = 538, Content = column };
        ShowOverlay(panel, () =>
        {
            HideOverlay(panel);
            Dispatcher.UIThread.Post(close);
        });
    }

    private void DismissGuide() => HideOverlay(OverlayContent);

    internal void StartGuide(int step)
    {
        DismissGuide();
        LessonCard.IsVisible = false;
        LessonHighlight.IsVisible = false;
        if (_settings.TutorialStep != step)
        {
            UpdateSettings(_settings with { TutorialStep = step });
        }

        switch (step)
        {
            case 0:
                ShowGuidePanel("Guide.Title", [new GuidePreview { Welcome = true, Height = 108 }, GuideText("Guide.Intro")],
                    [GuideButton("Guide.Start", () => StartGuide(1), true), GuideButton("Guide.Skip", ConfirmSkip)], ConfirmSkip);
                break;
            case 1:
                ShowGuidePanel("Guide.Subject", [GuideText("Guide.Context")],
                    Enum.GetValues<Subject>().Select(subject => GuideButton($"ContextMode.{subject}", () =>
                    {
                        ChooseSubject(subject);
                        StartGuide(2);
                    }, subject == _settings.Subject)), ConfirmSkip);
                break;
            case 2:
                InviteHandwriting(3);
                break;
            case GuideComplete:
                StatusText.Text = Text("Guide.Done");
                ShowToast();
                break;
            default:
                ShowLesson(step);
                break;
        }
    }

    private void ConfirmSkip()
    {
        int step = _settings.TutorialStep;
        DismissGuide();
        ShowGuidePanel("Guide.Skip", [GuideText("Guide.Warning")],
            [GuideButton("Guide.Continue", () => StartGuide(step), true),
             GuideButton("Guide.Skip", () => StartGuide(GuideComplete))], () => StartGuide(step));
    }

    private void InviteHandwriting(int next)
    {
        void Continue()
        {
            DismissGuide();
            if (next != GuideComplete)
            {
                StartGuide(next);
            }
        }

        ShowGuidePanel("Action.HandwritingProfile", [GuideText("Guide.Personal")],
        [
            GuideButton("Guide.Focus", () =>
            {
                DismissGuide();
                var profile = OpenHandwritingProfile();
                profile.Closed += (_, _) => Continue();
                profile.OpenFocus();
            }, true),
            GuideButton("Guide.Later", Continue),
            GuideButton("Guide.Never", () =>
            {
                UpdateSettings(_settings with { SkipHandwritingReminder = true });
                Continue();
            }),
        ], Continue);
    }

    private void ShowWritingTips()
    {
        ShowGuidePanel("Guide.Tips",
            [GuideText("Guide.Spacing"), GuideText("Guide.Fractions"), GuideText("Guide.Fix", 18),
                GuideText("Guide.Repair"), GuideText("Guide.Teach")],
            [GuideButton("Action.HandwritingProfile", () =>
            {
                DismissGuide();
                OpenHandwritingProfile();
            }, true), GuideButton("Guide.Close", DismissGuide)], () => { });
    }

    private void ShowLesson(int step)
    {
        if (step == 3)
        {
            _lessonStrokes = null;
            SelectTool(BoardTool.FormulaPen);
        }

        if (step == 7)
        {
            _changedWidth = _changedColor = false;
        }

        UpdateLessonText(step);
        LessonCard.IsVisible = true;
        Board.Focus();
        PositionGuide();
    }

    private void UpdateLessonText(int step)
    {
        LessonProgress.Text = Format("Guide.Progress", step - 2, Lessons.Length);
        string key = $"Guide.{Lessons[step - 3]}";
        LessonBody.Text = step switch
        {
            6 => Format(key, KeyHint(BoardTool.Select)),
            8 => Format(key, KeyHint(BoardTool.ShapePen)),
            _ => Text(key),
        };
        LessonNext.Content = Text(step == 9 ? "Guide.Finish" : "Guide.Next");
    }

    private void PositionGuide()
    {
        if (!LessonCard.IsVisible)
        {
            return;
        }

        if (_settings.TutorialStep == 4 && _lessonStrokes?.FirstOrDefault() is { } stroke
            && _history.Document.ExpressionFor(stroke) is { } expression)
        {
            Rect area = Board.CorrectionArea(expression);
            Highlight(Board, area.Intersect(new Rect(Board.Bounds.Size)));
            return;
        }

        Control? target = _settings.TutorialStep switch
        {
            3 => FormulaPenButton.IsEffectivelyVisible ? FormulaPenButton : PenGroupButton,
            4 => null,
            5 => UndoButton,
            6 => SelectButton.IsEffectivelyVisible ? SelectButton : NavGroupButton,
            7 => StyleRow.IsEffectivelyVisible && PenColors.IsEffectivelyVisible ? StyleRow : PenGroupButton,
            8 => ShapePenButton.IsEffectivelyVisible ? ShapePenButton : PenGroupButton,
            9 => LibraryPanel.IsVisible ? PreferencesButton : LibraryButton,
            _ => null,
        };
        if (target is { IsEffectivelyVisible: true })
        {
            Highlight(target, new Rect(target.Bounds.Size));
        }
        else
        {
            LessonHighlight.IsVisible = false;
        }
    }

    private void Highlight(Control target, Rect area)
    {
        // Bounds é anterior à escala dos painéis. Projetar a caixa inteira também cobre
        // o espelhamento da interface e a mudança da origem quando a biblioteca abre.
        if (area.Width <= 0 || area.Height <= 0 || target.TransformToVisual(LessonPointer) is not { } transform)
        {
            LessonHighlight.IsVisible = false;
            return;
        }

        Rect box = area.TransformToAABB(transform).Inflate(4).Intersect(new Rect(LessonPointer.Bounds.Size));
        LessonHighlight.IsVisible = box.Width > 0 && box.Height > 0;
        if (!LessonHighlight.IsVisible)
        {
            return;
        }

        Canvas.SetLeft(LessonHighlight, Math.Floor(box.X));
        Canvas.SetTop(LessonHighlight, Math.Floor(box.Y));
        LessonHighlight.Width = Math.Ceiling(box.Right) - Math.Floor(box.X);
        LessonHighlight.Height = Math.Ceiling(box.Bottom) - Math.Floor(box.Y);
    }

    private bool OnLesson(int step) => LessonCard.IsVisible && !IsOverlayOpen && _settings.TutorialStep == step;

    private void AdvanceLesson(int step)
    {
        if (OnLesson(step))
        {
            StartGuide(step + 1);
        }
    }

    private void GuideConverted(ConvertedExpression expression)
    {
        if (OnLesson(3))
        {
            _lessonStrokes = expression.Strokes;
            AdvanceLesson(3);
        }
    }

    private void GuideUndo()
    {
        if (OnLesson(5) && (_lessonStrokes is null || _lessonStrokes.All(id =>
            _history.Document.FindStroke(id) is not null && _history.Document.ExpressionFor(id) is null)))
        {
            AdvanceLesson(5);
        }
    }

    private void GuidePen(uint? color, double? width)
    {
        if (OnLesson(7))
        {
            _changedColor |= color.HasValue;
            _changedWidth |= width.HasValue;
            if (_changedColor && _changedWidth)
            {
                AdvanceLesson(7);
            }
        }
    }
}
