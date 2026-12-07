using CommunityToolkit.Mvvm.ComponentModel;
using vCMATS.Client.Controls;
using vCMATS.Client.Core.Hmi;

namespace vCMATS.Client.ViewModels;

public sealed partial class MainViewModel
{
    private string? _selectedCallsign;

    [ObservableProperty]
    private string? _mapQuery;

    [ObservableProperty]
    private IReadOnlyList<MapItemViewModel> _filteredMaps = [];

    [ObservableProperty]
    private string? _trafficQuery;

    [ObservableProperty]
    private bool _showAllTraffic;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTrafficRows))]
    private IReadOnlyList<TrafficRowViewModel> _trafficRows = [];

    [ObservableProperty]
    private TrafficRowViewModel? _selectedTrafficRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedFlight))]
    private FlightDetailsViewModel? _selectedFlight;

    public string? SelectedCallsign => _selectedCallsign;

    public bool HasSelectedFlight => SelectedFlight is not null;

    public bool HasTrafficRows => TrafficRows.Count > 0;

    public bool HasSectorScope => SelectedPosition?.Position.SectorNames.Count > 0;

    partial void OnMapQueryChanged(string? value) => FilterMaps();

    partial void OnMapsChanged(IReadOnlyList<MapItemViewModel> value) => FilterMaps();

    partial void OnTrafficQueryChanged(string? value) => FilterTraffic();

    partial void OnShowAllTrafficChanged(bool value) => FilterTraffic();

    partial void OnTracksChanged(IReadOnlyList<DisplayTrack> value)
    {
        SetSelection(value.FirstOrDefault(IsSelected));
        FilterTraffic();
    }

    public void SelectTrack(string callsign)
    {
        var track = Tracks.FirstOrDefault(t => t.Track.Callsign.Equals(callsign, StringComparison.OrdinalIgnoreCase));
        if (track is null || IsSelected(track)) return;
        SetSelection(track);
        UpdateSelectedRow();
    }

    private void SetSelection(DisplayTrack? track)
    {
        SetProperty(ref _selectedCallsign, track?.Track.Callsign, nameof(SelectedCallsign));
        SelectedFlight = track is null ? null : new FlightDetailsViewModel(track);
    }

    private void FilterMaps()
    {
        var query = MapQuery?.Trim() ?? string.Empty;
        FilteredMaps = query.Length == 0 ? Maps : Maps
            .Where(m => Matches(m.Id, query) || Matches(m.Map.Name, query))
            .ToArray();
    }

    private void FilterTraffic()
    {
        var query = TrafficQuery?.Trim() ?? string.Empty;
        var all = ShowAllTraffic || !HasSectorScope || query.Length > 0;
        TrafficRows = Tracks
            .Where(t => all || t.State != TrackState.Unconcerned)
            .Where(t => query.Length == 0 || Matches(t.Track.Callsign, query)
                || Matches(t.Track.FlightPlan?.Departure, query) || Matches(t.Track.FlightPlan?.Arrival, query))
            .OrderByDescending(t => t.State)
            .ThenBy(t => t.Track.Callsign, StringComparer.OrdinalIgnoreCase)
            .Select(t => new TrafficRowViewModel(t))
            .ToArray();
        UpdateSelectedRow();
    }

    private void UpdateSelectedRow() => SelectedTrafficRow = TrafficRows.FirstOrDefault(row => IsSelected(row.Display));

    private bool IsSelected(DisplayTrack track) =>
        track.Track.Callsign.Equals(SelectedCallsign, StringComparison.OrdinalIgnoreCase);

    private static bool Matches(string? value, string query) =>
        value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
}
