using Avalonia.Headless.XUnit;
using vCMATS.Client.Core.Platform;
using vCMATS.Client.ViewModels;
using vCMATS.Client.Views;

namespace vCMATS.Client.Tests.Views;

public class MainWindowTests
{
    [AvaloniaFact]
    public void Main_window_opens_on_this_platform()
    {
        var window = new MainWindow
        {
            DataContext = new MainViewModel(AppPaths.ForCurrentUser()),
        };

        window.Show();

        Assert.True(window.IsVisible);
        Assert.Equal("vCMATS", window.Title);
    }
}
