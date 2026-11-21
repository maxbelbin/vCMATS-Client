using Avalonia;
using Avalonia.Headless;
using vCMATS.Client.Tests;

[assembly: AvaloniaTestApplication(typeof(TestApp))]

namespace vCMATS.Client.Tests;

/// <summary>Starts the real application on Avalonia's headless platform, so UI tests need no display.</summary>
public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
