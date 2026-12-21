using System.Reflection;

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace MGR.App;

/// <summary>Somente armazenamento local. A próxima inicialização oferece o relatório, sem enviá-lo.</summary>
internal static class CrashReport
{
    private static int s_recorded;
    public static string Version { get; } = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
    public static string DataFolder { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.flag"))
        ? Path.Combine(AppContext.BaseDirectory, "Data")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MGRWhiteboard");
    public static string Folder { get; } = Path.Combine(DataFolder, "logs");
    public static string Pending { get; } = Path.Combine(Folder, "pending.txt");

    public static void Record(object? failure)
    {
        if (Interlocked.Exchange(ref s_recorded, 1) != 0)
        {
            return;
        }

        try
        {
            if (Dispatcher.UIThread.CheckAccess()
                && Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow window }
                && !window.RecoveryBanner.IsVisible)
            {
                window.Session.Autosave();
            }
        }
        catch (Exception ex)
        {
            Log(ex);
        }

        Log(failure, pending: true);
    }

    public static void Log(object? failure, bool pending = false)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
            string file = Path.Combine(Folder, $"MGRWhiteboard-{stamp}.txt");
            File.WriteAllText(file, $"MGRWhiteboard {Version}{Environment.NewLine}{failure}");
            if (pending)
            {
                File.WriteAllText(Pending, Path.GetFileName(file));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Uma falha no disco não deve causar outra exceção durante o encerramento.
        }
    }
}
