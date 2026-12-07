using Avalonia;

namespace vCMATS.Launcher;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => AppBuilder.Configure<LauncherApp>()
        .UsePlatformDetect()
        .WithInterFont()
        .StartWithClassicDesktopLifetime(args);
}
