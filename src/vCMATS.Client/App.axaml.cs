using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using vCMATS.Client.Core.Platform;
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

            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainViewModel(paths),
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
