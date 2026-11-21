using Avalonia;

namespace vCMATS.Client;

internal static class Program
{
    // Don't use Avalonia, third-party APIs or anything that relies on a
    // SynchronizationContext before the app has started: nothing is initialised yet.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    // Also used by the visual designer, so keep the name and signature.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
