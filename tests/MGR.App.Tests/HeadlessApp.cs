using Avalonia;
using Avalonia.Headless;

namespace MGR.App.Tests;

/// <summary>Aplicativo real, sem janela, com renderização Skia para capturar imagens.</summary>
public static class HeadlessApp
{
    private static readonly Lazy<HeadlessUnitTestSession> LazySession =
        new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessApp)));

    public static HeadlessUnitTestSession Session => LazySession.Value;

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
