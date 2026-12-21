using Avalonia;

namespace MGR.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using var instance = new DesktopInstance();
        if (!instance.IsPrimary)
        {
            instance.Forward(args.FirstOrDefault());
            return;
        }

        App.Instance = instance;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashReport.Record(e.ExceptionObject);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Usado também pelo designer visual do Avalonia.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
