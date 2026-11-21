using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using vCMATS.Client.Core.Platform;
using vCMATS.Client.Core.Traffic;
using vCMATS.Client.ViewModels;
using vCMATS.Client.Views;

namespace vCMATS.Client;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var paths = AppPaths.ForCurrentUser();
            paths.EnsureCreated();

            // Until the client can connect to the network itself, traffic comes
            // from VATSIM's public, read-only data feed.
            var feed = new VatsimDataFeedSource();
            var viewModel = new MainViewModel(paths) { TrafficSource = feed };
            desktop.MainWindow = new MainWindow { DataContext = viewModel };
            desktop.Exit += (_, _) => feed.Dispose();

            _ = StartAsync(viewModel);
        }

        base.OnFrameworkInitializationCompleted();
    }

    // Runs on after the window is up; any failure ends up in the status lines.
    private static async Task StartAsync(MainViewModel viewModel)
    {
        await viewModel.LoadDefaultProfileAsync();
        viewModel.LiveTraffic = true;
    }
}
