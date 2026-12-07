using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using vCMATS.Client.Controls;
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
        Map.TrackClicked += OnTrackClicked;
    }

    /// <summary>The map display.</summary>
    public MapCanvas MapView => Map;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Escape || !Map.IsMeasuring) return;
        MeasureTool.IsChecked = false;
        e.Handled = true;
    }

    private void Attach(MainViewModel? viewModel)
    {
        if (_viewModel is not null) _viewModel.ViewRequested -= OnViewRequested;
        _viewModel = viewModel;
        if (_viewModel is not null) _viewModel.ViewRequested += OnViewRequested;
    }

    private void OnViewRequested(Coordinate centre, double range) => Map.ShowView(centre, range);

    /// <summary>Opens the callsign menu for a track: the actions that apply to that one flight.</summary>
    private void OnTrackClicked(DisplayTrack track, Point at)
    {
        if (_viewModel is not { } viewModel) return;

        var callsign = track.Track.Callsign;
        var assumed = viewModel.IsAssumed(callsign);

        var title = new MenuItem { Header = callsign, IsEnabled = false };
        var assume = new MenuItem { Header = assumed ? "De-assume" : "Assume" };
        assume.Click += (_, _) => viewModel.SetAssumed(callsign, !assumed);

        var menu = new ContextMenu { ItemsSource = new object[] { title, new Separator(), assume } };
        menu.Open(Map);
    }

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
