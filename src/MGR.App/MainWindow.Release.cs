using System.Diagnostics;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

using MGR.Recognition.SecondOpinion;

namespace MGR.App;

public partial class MainWindow
{
    private const string ProjectUrl = "https://github.com/YanGDBr/MGRWhiteboard";
    private readonly Queue<string> _incomingBoards = new();
    private bool _openingBoard;

    internal void ReceiveBoard(string? path)
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        if (path is not null)
        {
            _incomingBoards.Enqueue(path);
            ProcessIncomingBoards();
        }
    }

    // Só troca de lousa depois que a pessoa decidir o que fazer com uma recuperação pendente.
    private async void ProcessIncomingBoards()
    {
        if (_openingBoard || RecoveryBanner.IsVisible)
        {
            return;
        }

        _openingBoard = true;
        try
        {
            while (_incomingBoards.TryDequeue(out string? path))
            {
                if (!string.Equals(path, _session.CurrentPath, StringComparison.OrdinalIgnoreCase))
                {
                    await OpenRecentAsync(path);
                    ShowToast();
                }
            }
        }
        finally
        {
            _openingBoard = false;
        }
    }

    private void OpenDestination(string destination)
    {
        try
        {
            Process.Start(new ProcessStartInfo(destination) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            StatusText.Text = Format("File.OpenFailed", ex.Message);
            ShowToast();
        }
    }

    private void ShowAbout()
    {
        string[] build = CrashReport.Version.Split('+', 2);
        string revision = build.Length > 1 ? build[1][..Math.Min(10, build[1].Length)] : string.Empty;
        bool full = SecondOpinionReaders.IsAvailable(RecognitionEngine.Combined);
        var panel = new ScrollViewer { Width = 512 };
        var stack = new StackPanel { Margin = new Thickness(28), Spacing = 14 };
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://MGRWhiteboard/Assets/brand.png"));
        var icon = new Avalonia.Media.Imaging.Bitmap(stream);
        panel.DetachedFromVisualTree += (_, _) => icon.Dispose();
        heading.Children.Add(new Image { Source = icon, Width = 64, Height = 64 });
        var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 3 };
        name.Children.Add(new TextBlock { Text = "MGRWhiteboard", FontSize = 24, FontWeight = FontWeight.SemiBold });
        name.Children.Add(new TextBlock { Text = $"{build[0]}{(full ? string.Empty : " Lite")}  ·  {revision}", Classes = { "hint" } });
        heading.Children.Add(name);
        stack.Children.Add(heading);
        stack.Children.Add(GuideText("About.Credits", 14));
        if (full)
        {
            stack.Children.Add(GuideText("About.Models", 14));
        }

        var actions = new WrapPanel();
        actions.Children.Add(GuideButton("About.Releases", () => OpenDestination(ProjectUrl + "/releases"), true));
        actions.Children.Add(GuideButton("About.Licenses", () =>
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "licenses");
            OpenDestination(Directory.Exists(folder) ? folder : ProjectUrl + "/blob/main/THIRD-PARTY-NOTICES.md");
        }));
        actions.Children.Add(GuideButton("Guide.Close", () => HideOverlay(panel)));
        stack.Children.Add(actions);
        panel.Content = stack;
        ShowOverlay(panel, () => HideOverlay(panel));
    }

    internal void CheckCrashReport()
    {
        if (!File.Exists(CrashReport.Pending))
        {
            return;
        }

        try
        {
            string name = Path.GetFileName(File.ReadAllText(CrashReport.Pending));
            if (!name.StartsWith("MGRWhiteboard-", StringComparison.Ordinal) || !name.EndsWith(".txt", StringComparison.Ordinal))
            {
                return;
            }

            string details = File.ReadAllText(Path.Combine(CrashReport.Folder, name));
            File.Delete(CrashReport.Pending);
            Dispatcher.UIThread.Post(() => ShowGuidePanel("Crash.Title", [GuideText("Crash.Hint"),
                new TextBox { Text = details, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 140 }],
            [
                GuideButton("Crash.Copy", async () =>
                {
                    if (Clipboard is { } clipboard)
                    {
                        try
                        {
                            await clipboard.SetTextAsync(details);
                        }
                        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.ExternalException)
                        {
                            OpenDestination(CrashReport.Folder);
                        }
                    }
                }),
                GuideButton("Crash.Logs", () => OpenDestination(CrashReport.Folder)),
                GuideButton("Crash.Report", () => OpenDestination(ProjectUrl + "/issues/new/choose")),
                GuideButton("Guide.Close", DismissGuide, true),
            ], () => { }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CrashReport.Log(ex);
        }
    }
}
