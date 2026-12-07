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
        viewModel.SelectTrack(callsign);
        var assumed = viewModel.IsAssumed(callsign);

        var title = new MenuItem { Header = callsign, IsEnabled = false };
        var details = new MenuItem { Header = "Show flight details" };
        details.Click += (_, _) => TrafficTool.IsChecked = true;
        var assume = new MenuItem { Header = assumed ? "Release local assumption" : "Assume locally" };
        assume.Click += (_, _) => viewModel.SetAssumed(callsign, !assumed);

        var menu = new ContextMenu { ItemsSource = new object[] { title, new Separator(), details, assume } };
        menu.Open(Map);
    }

    private void OnTrafficSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: TrafficRowViewModel row })
            _viewModel?.SelectTrack(row.Callsign);
    }

    private void OnCentreTrackClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel?.SelectedFlight is { } flight)
            Map.ShowView(flight.Position, Map.Range);
    }

    private void OnTrafficPaneSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        FlightDetailsScroll.MaxHeight = Math.Clamp(e.NewSize.Height * 0.42, 100, 250);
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
