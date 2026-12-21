using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace MGR.App;

public partial class App : Application
{
    internal static DesktopInstance? Instance { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            string? path = DesktopInstance.BoardPath(desktop.Args?.FirstOrDefault());
            // O ZIP pode levar os dados junto se a pessoa criar o marcador em uma pasta gravável.
            var window = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag"))
                ? new MainWindow(Path.Combine(CrashReport.DataFolder, "recovery", "autosave.mgrwb"),
                    Path.Combine(CrashReport.DataFolder, "handwriting-profile.json"), Path.Combine(CrashReport.DataFolder, "settings.json"),
                    Path.Combine(CrashReport.DataFolder, "Boards"), path)
                : new MainWindow(BoardFileSession.DefaultRecoveryPath, launchPath: path);
            desktop.MainWindow = window;
            window.Opened += (_, _) =>
            {
                Instance?.Listen(window);
                window.CheckCrashReport();
            };
            Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) => CrashReport.Record(e.Exception);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
