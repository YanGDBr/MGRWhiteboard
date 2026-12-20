using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

using MGR.App.Board;
using MGR.Core.Expressions;
using MGR.Recognition.Shapes;

namespace MGR.App.Tests;

/// <summary>
/// Conduz a janela real no modo headless: escreve com o mouse, espera o reconhecimento e lê o documento.
/// </summary>
/// <remarks>
/// Cada <c>Dispatch</c> da sessão headless cria uma instância nova do app e reinicia o despachante
/// no final, descartando trabalho postado depois. Por isso cada cenário roda inteiro dentro de um
/// único <see cref="RunAsync"/>, e todos os métodos daqui assumem que já estão na thread da interface.
/// </remarks>
internal sealed class BoardDriver
{
    private const double Scale = 2;
    private static readonly Point Offset = new(80, 120);

    private readonly Random _random = new(7);

    private BoardDriver(MainWindow window) => Window = window;

    public MainWindow Window { get; }

    /// <summary>Abre a janela e executa o cenário inteiro na thread da interface.</summary>
    public static Task RunAsync(Func<BoardDriver, Task> scenario, TimeSpan? idleDelay = null) =>
        HeadlessApp.Session.Dispatch(
            async () =>
            {
                string recovery = Path.Combine(Path.GetTempPath(), $"mgr-recovery-{Guid.NewGuid():N}.mgrwb");
                // Perfil temporário e vazio: os testes nunca leem nem gravam o perfil real da pessoa.
                string profile = Path.Combine(Path.GetTempPath(), $"mgr-profile-{Guid.NewGuid():N}.json");
                string settings = Path.Combine(Path.GetTempPath(), $"mgr-settings-{Guid.NewGuid():N}.json");
                // Sem a segunda opinião: os cenários conferem a leitura do próprio app (ContextModeTests liga a opção).
                // A biblioteca começa recolhida, para a lousa ter a largura toda (LibraryTests a abre).
                File.WriteAllText(settings, """{ "useSecondOpinion": false, "libraryOpen": false }""");
                var window = new MainWindow(recovery, profile, settings) { Width = 900, Height = 500 };
                window.Show();
                window.Recognition.IdleDelay = idleDelay ?? TimeSpan.FromHours(1);
                window.UpdateLayout();
                window.Board.Focus();
                Dispatcher.UIThread.RunJobs();
                try
                {
                    await scenario(new BoardDriver(window));
                }
                finally
                {
                    window.CloseWithoutPrompt();
                    File.Delete(recovery);
                    File.Delete(profile);
                    File.Delete(settings);
                    File.Delete(Path.ChangeExtension(settings, ".recent.json"));
                    string library = MainWindow.TestLibraryRoot(settings);
                    if (Directory.Exists(library))
                    {
                        Directory.Delete(library, recursive: true);
                    }
                }

                return true;
            },
            TestContext.Current.CancellationToken);

    /// <summary>Escreve uma forma-base (com variação) numa caixa em coordenadas da lousa.</summary>
    public void Write(string shapeClass, double left, double top, double size, int strokeIndex = -1)
    {
        List<List<(double X, double Y)>> shape = DefaultTemplates.BaseShapes().First(b => b.ShapeClass == shapeClass).Shape;
        List<List<(double X, double Y)>> varied = DefaultTemplates.Vary(shape, _random);
        IEnumerable<List<(double X, double Y)>> strokes = strokeIndex < 0 ? varied : [varied[strokeIndex]];
        Window.UpdateLayout();
        Point origin = Window.Board.TranslatePoint(new Point(0, 0), Window) ?? throw new InvalidOperationException("Lousa fora da janela.");
        foreach (List<(double X, double Y)> stroke in strokes)
        {
            Point At((double X, double Y) p) =>
                origin + Offset + new Point((left + ((p.X + 0.5) * size)) * Scale, (top + ((p.Y + 0.5) * size)) * Scale);

            Window.MouseDown(At(stroke[0]), MouseButton.Left);
            for (int i = 1; i < stroke.Count; i++)
            {
                for (int k = 1; k <= 6; k++)
                {
                    double t = k / 6.0;
                    Window.MouseMove(At((stroke[i - 1].X + ((stroke[i].X - stroke[i - 1].X) * t), stroke[i - 1].Y + ((stroke[i].Y - stroke[i - 1].Y) * t))));
                }
            }

            Window.MouseUp(At(stroke[^1]), MouseButton.Left);
        }
    }

    /// <summary>Clica com o botão esquerdo num ponto da lousa dado em coordenadas da tela da lousa.</summary>
    public void ClickOnBoard(Point boardScreenPoint)
    {
        Point origin = Window.Board.TranslatePoint(new Point(0, 0), Window) ?? throw new InvalidOperationException("Lousa fora da janela.");
        Window.MouseDown(origin + boardScreenPoint, MouseButton.Left);
        Window.MouseUp(origin + boardScreenPoint, MouseButton.Left);
    }

    /// <summary>Arrasta com o botão esquerdo por uma sequência de pontos (coordenadas da tela da lousa).</summary>
    public void DragOnBoard(params Point[] path)
    {
        Point origin = Window.Board.TranslatePoint(new Point(0, 0), Window) ?? throw new InvalidOperationException("Lousa fora da janela.");
        Window.MouseDown(origin + path[0], MouseButton.Left);
        for (int i = 1; i < path.Length; i++)
        {
            // Pontos intermediários a cada ~4 px, como o mouse entrega.
            Vector step = path[i] - path[i - 1];
            int count = Math.Max(1, (int)(Math.Sqrt((step.X * step.X) + (step.Y * step.Y)) / 4));
            for (int k = 1; k <= count; k++)
            {
                Window.MouseMove(origin + path[i - 1] + (step * (k / (double)count)), RawInputModifiers.LeftMouseButton);
            }
        }

        Window.MouseUp(origin + path[^1], MouseButton.Left);
    }

    /// <summary>Clique direito num ponto da lousa; devolve os itens do menu que abriria.</summary>
    public List<Avalonia.Controls.MenuItem> RightClickMenu(Point boardScreenPoint)
    {
        SymbolContextEventArgs? captured = null;
        void Capture(object? sender, SymbolContextEventArgs e) => captured = e;
        Window.Board.SymbolContextRequested += Capture;
        Point origin = Window.Board.TranslatePoint(new Point(0, 0), Window) ?? throw new InvalidOperationException("Lousa fora da janela.");
        Window.MouseDown(origin + boardScreenPoint, MouseButton.Right);
        Window.MouseUp(origin + boardScreenPoint, MouseButton.Right);
        Window.Board.SymbolContextRequested -= Capture;
        return captured is null ? [] : Window.BuildSymbolMenu(captured);
    }

    /// <summary>Gira a roda do mouse sobre um ponto da lousa (coordenadas da tela da lousa).</summary>
    public void Wheel(Point boardScreenPoint, Vector delta, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Point origin = Window.Board.TranslatePoint(new Point(0, 0), Window) ?? throw new InvalidOperationException("Lousa fora da janela.");
        Window.MouseWheel(origin + boardScreenPoint, delta, modifiers);
    }

    public static void Choose(List<Avalonia.Controls.MenuItem> menu, string headerStart) =>
        menu.First(i => ((string)i.Header!).StartsWith(headerStart, StringComparison.Ordinal))
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));

    public void Key(Key key, RawInputModifiers modifiers = RawInputModifiers.None) =>
        Window.KeyPress(key, modifiers, PhysicalOf(key), null);

    /// <summary>Espera as análises em andamento terminarem e os resultados serem aplicados (ou descartados).</summary>
    public async Task SettleAsync()
    {
        for (int attempt = 0; attempt < 600; attempt++)
        {
            Dispatcher.UIThread.RunJobs();
            if (Window.Recognition.LastRecognition.IsCompleted && Window.Recognition.PendingApplications == 0)
            {
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException("O resultado do reconhecimento não chegou à interface.");
    }

    /// <summary>Deixa o tempo passar processando a fila (para timers como o de ociosidade).</summary>
    public static async Task WaitAsync(TimeSpan time)
    {
        DateTime until = DateTime.UtcNow + time;
        while (DateTime.UtcNow < until)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
    }

    public string[] Expressions() =>
        [.. Window.History.Document.Expressions.Select(e => MathText.Format(e.Root)).Order(StringComparer.Ordinal)];

    /// <summary>Desenha a janela numa imagem PNG em bin/.../artifacts e devolve o caminho.</summary>
    public string Snapshot(string name)
    {
        Dispatcher.UIThread.RunJobs();
        string directory = Path.Combine(AppContext.BaseDirectory, "artifacts");
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name);
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Window.Bounds.Width, (int)Window.Bounds.Height));
        bitmap.Render(Window);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    private static PhysicalKey PhysicalOf(Key key) => key switch
    {
        Avalonia.Input.Key.Enter => PhysicalKey.Enter,
        Avalonia.Input.Key.Z => PhysicalKey.Z,
        Avalonia.Input.Key.Y => PhysicalKey.Y,
        Avalonia.Input.Key.E => PhysicalKey.E,
        Avalonia.Input.Key.F => PhysicalKey.F,
        Avalonia.Input.Key.P => PhysicalKey.P,
        Avalonia.Input.Key.M => PhysicalKey.M,
        Avalonia.Input.Key.T => PhysicalKey.T,
        Avalonia.Input.Key.H => PhysicalKey.H,
        Avalonia.Input.Key.L => PhysicalKey.L,
        Avalonia.Input.Key.Q => PhysicalKey.Q,
        Avalonia.Input.Key.J => PhysicalKey.J,
        Avalonia.Input.Key.K => PhysicalKey.K,
        Avalonia.Input.Key.A => PhysicalKey.A,
        Avalonia.Input.Key.C => PhysicalKey.C,
        Avalonia.Input.Key.D => PhysicalKey.D,
        Avalonia.Input.Key.V => PhysicalKey.V,
        Avalonia.Input.Key.Escape => PhysicalKey.Escape,
        Avalonia.Input.Key.Delete => PhysicalKey.Delete,
        Avalonia.Input.Key.F1 => PhysicalKey.F1,
        Avalonia.Input.Key.F5 => PhysicalKey.F5,
        Avalonia.Input.Key.F11 => PhysicalKey.F11,
        Avalonia.Input.Key.Left => PhysicalKey.ArrowLeft,
        Avalonia.Input.Key.Right => PhysicalKey.ArrowRight,
        Avalonia.Input.Key.Up => PhysicalKey.ArrowUp,
        Avalonia.Input.Key.Down => PhysicalKey.ArrowDown,
        _ => PhysicalKey.None,
    };
}
