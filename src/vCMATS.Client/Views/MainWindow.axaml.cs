using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using vCMATS.Client.Core.Geo;
using vCMATS.Client.ViewModels;

namespace vCMATS.Client.Views;

public partial class MainWindow : Window
{
    private MainViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as MainViewModel);
    }

    /// <summary>The map display.</summary>
    public Controls.MapCanvas MapView => Map;

    private void Attach(MainViewModel? viewModel)
    {
        if (_viewModel is not null) _viewModel.ViewRequested -= OnViewRequested;
        _viewModel = viewModel;
        if (_viewModel is not null) _viewModel.ViewRequested += OnViewRequested;
    }

    private void OnViewRequested(Coordinate centre, double range) => Map.ShowView(centre, range);

    private async void OnOpenProfileClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose a vatSys profile folder",
            AllowMultiple = false,
        });

        // Remote or virtual locations have no path on disk and cannot be read.
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            await _viewModel.LoadProfileAsync(path);
        }
    }
}
