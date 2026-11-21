using Avalonia;
using Avalonia.Headless;
using vCMATS.Client.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace vCMATS.Client.Tests;

/// <summary>
/// Starts the real application on Avalonia's headless platform, so UI tests
/// need no display. Drawing still goes through Skia, the renderer the app
/// uses on every operating system, so a test can inspect what was painted.
/// </summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
