using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

using MGR.App.Board;
using MGR.App.Settings;
using MGR.Rendering;
using MGR.Rendering.Handwriting;
using MGR.Rendering.Ink;

namespace MGR.App;

/// <summary>
/// Seções das Preferências (navegação à esquerda, uma página por vez) e os cartões das galerias: tema,
/// aparência da transcrição e tinta, cada um com uma prévia do que a escolha faz.
/// </summary>
public partial class PreferencesPanel
{
    private const double TileWidth = 168;

    private StackPanel[] Pages => [AppearancePage, InkPage, BoardPage, RecognitionPage, ShortcutsPage];

    private void BuildSectionItems()
    {
        (string Key, string Icon)[] sections =
        [
            ("Prefs.Appearance", "Icon.Theme"),
            ("Prefs.Drawing", "Icon.PenFree"),
            ("Prefs.Board", "Icon.Board"),
            ("Prefs.Recognition", "Icon.ConvertNow"),
            ("Prefs.Shortcuts", "Icon.Keyboard"),
        ];
        SectionList.ItemsSource = sections.Select(s =>
        {
            var icon = new Avalonia.Controls.Shapes.Path { Data = Resource<Geometry>(s.Icon), VerticalAlignment = VerticalAlignment.Center };
            icon.Classes.Add("icon");
            return new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children = { new Panel { Width = 20, Height = 20, Children = { icon } }, new TextBlock { Text = Text(s.Key), FontSize = 13.5, MaxWidth = 144, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center } },
            };
        }).ToList();
        SectionList.SelectedIndex = 0;
    }

    private void BuildSections()
    {
        BuildSectionItems();
        SectionList.SelectionChanged += (_, _) => ShowSection(SectionList.SelectedIndex);
        ShowSection(0);

        // As galerias rolam até a opção escolhida ao carregar: a página abre do topo.
        Loaded += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => PageScroll.Offset = default, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Mostra uma seção (0 = Aparência … 4 = Atalhos) e volta a rolagem para o topo.</summary>
    internal void ShowSection(int index)
    {
        index = Math.Clamp(index, 0, Pages.Length - 1);
        for (int i = 0; i < Pages.Length; i++)
        {
            Pages[i].IsVisible = i == index;
        }

        PageScroll.Offset = default;
        if (SectionList.SelectedIndex != index)
        {
            SectionList.SelectedIndex = index;
        }
    }

    /// <summary>Tema: uma janelinha desenhada nas cores do tema (metade clara e metade escura para "Seguir o Windows").</summary>
    private static Control ThemeTile(ThemeMode theme)
    {
        static Control Mock(Color page, Color panel, Color line) => new Border
        {
            Background = new SolidColorBrush(page),
            Padding = new Thickness(8),
            Child = new StackPanel
            {
                Spacing = 5,
                Children =
                {
                    new Border { Background = new SolidColorBrush(panel), CornerRadius = new CornerRadius(4), Height = 12, Width = 58, HorizontalAlignment = HorizontalAlignment.Left },
                    new Border { Background = new SolidColorBrush(line), CornerRadius = new CornerRadius(2), Height = 5, Width = 90, HorizontalAlignment = HorizontalAlignment.Left },
                    new Border { Background = new SolidColorBrush(line), CornerRadius = new CornerRadius(2), Height = 5, Width = 70, HorizontalAlignment = HorizontalAlignment.Left },
                    new Border { Background = new SolidColorBrush(panel), CornerRadius = new CornerRadius(4), Height = 16, Width = 40, HorizontalAlignment = HorizontalAlignment.Right },
                },
            },
        };
        Control light = Mock(Color.FromRgb(0xF3, 0xF3, 0xF5), Colors.White, Color.FromRgb(0xD9, 0xD9, 0xDE));
        Control dark = Mock(Color.FromRgb(0x14, 0x14, 0x14), Color.FromRgb(0x2C, 0x2C, 0x30), Color.FromRgb(0x3A, 0x3A, 0x3F));
        Control preview = theme switch
        {
            ThemeMode.Light => light,
            ThemeMode.Dark => dark,
            _ => new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Children = { light, Column(dark, 1) } },
        };
        return Tile(preview, 84, Text($"Prefs.Theme.{theme}"), null, 160);
    }

    /// <summary>Transcrição: a mesma fórmula na caneta ou na fonte da opção.</summary>
    private static Control TranscriptionTile((string Key, TranscriptionStyle Style, HandwritingPen Pen, HandwritingFont Hand, TypesetFont Font) option)
    {
        var preview = new FormulaPreview { Formulas = ["x^2 + 2x = 3"], FormulaSize = 22, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0) };
        preview.Show(TranscriptionLook.Default with { Style = option.Style, Pen = option.Pen, Font = option.Font, Hand = option.Hand });
        return Tile(preview, 58, Text($"Prefs.Transcription.{option.Key}.Short"), Text($"Prefs.Transcription.{option.Key}.Hint"), TileWidth);
    }

    /// <summary>Tinta: o mesmo traço de exemplo desenhado por ela.</summary>
    private Control InkTile(InkLook look)
    {
        var preview = new InkPreview { Look = look, Height = 60, Margin = new Thickness(4, 0) };
        _inkTilePreviews.Add(preview);
        return Tile(preview, 64, Text($"Prefs.Ink.{look}"), Text($"Prefs.Ink.{look}.Origin"), TileWidth);
    }

    private static Border Tile(Control preview, double previewHeight, string title, string? hint, double width)
    {
        var frame = new Border { Height = previewHeight, Child = preview };
        frame.Classes.Add("tilePreview");
        var content = new StackPanel { Children = { frame, Classed(new TextBlock { Text = title }, "tileTitle") } };
        if (hint is not null)
        {
            content.Children.Add(Classed(new TextBlock { Text = hint }, "tileHint"));
        }

        return Classed(new Border { Width = width, Child = content }, "tile");
    }

    private static T Classed<T>(T control, string name)
        where T : Control
    {
        control.Classes.Add(name);
        return control;
    }

    private static Control Column(Control control, int column)
    {
        Grid.SetColumn(control, column);
        return control;
    }

    private static T? Resource<T>(string key)
        where T : class => Application.Current?.FindResource(key) as T;
}
