using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using vCMATS.Client.Controls;
using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Datasets.VatSys;
using vCMATS.Client.Core.Geo;
using vCMATS.Client.Core.Hmi;
using vCMATS.Client.Core.Platform;
using vCMATS.Client.Core.Traffic;

namespace vCMATS.Client.ViewModels;

/// <summary>
/// The main window: loads a dataset, decides which of its maps are shown, and
/// keeps the traffic picture up to date.
/// </summary>
public sealed partial class MainViewModel : ViewModelBase
{
    private readonly TrackStore _trackStore = new();
    private readonly HashSet<string> _assumed = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<Track> _latestTracks = [];
    private JurisdictionArea _area = JurisdictionArea.Empty;
    private CancellationTokenSource? _trafficLoop;
    private DateTimeOffset? _lastFetch;
    private bool _updatingMaps;

    public MainViewModel(AppPaths paths)
    {
        Paths = paths;
    }

    public AppPaths Paths { get; }

    /// <summary>Where position reports come from. Null means no traffic is shown.</summary>
    public ITrafficSource? TrafficSource { get; set; }

    /// <summary>How often the traffic source is asked for new positions.</summary>
    public TimeSpan TrafficInterval { get; set; } = VatsimDataFeedSource.MinimumInterval;

    /// <summary>Asks the view to move to a position's default centre and range.</summary>
    public event Action<Coordinate, double>? ViewRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    private Dataset? _dataset;

    [ObservableProperty]
    private IReadOnlyList<MapItemViewModel> _maps = [];

    [ObservableProperty]
    private IReadOnlyList<PositionItemViewModel> _positions = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSectorScope))]
    private PositionItemViewModel? _selectedPosition;

    [ObservableProperty]
    private IReadOnlyList<MapDefinition> _visibleMaps = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiagnosticsHeader), nameof(HasDiagnostics))]
    private IReadOnlyList<DatasetDiagnostic> _diagnostics = [];

    [ObservableProperty]
    private string _status = "No dataset loaded.";

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private IReadOnlyList<DisplayTrack> _tracks = [];

    [ObservableProperty]
    private bool _liveTraffic;

    [ObservableProperty]
    private string _trafficStatus = "Traffic off";

    [ObservableProperty]
    private int _vectorMinutes = 1;

    [ObservableProperty]
    private int _historyDots = 5;

    public IReadOnlyList<int> VectorOptions { get; } = [0, 1, 2, 3, 5, 10];

    public IReadOnlyList<int> HistoryOptions { get; } = [0, 3, 5, 10];

    public string Title => Dataset is null ? "vCMATS" : $"vCMATS — {Dataset.Info.FullName}";

    public bool HasDiagnostics => Diagnostics.Count > 0;

    public string DiagnosticsHeader => $"Dataset notes ({Diagnostics.Count})";

    public string About { get; } =
        $"vCMATS {typeof(MainViewModel).Assembly.GetName().Version?.ToString(3)} · "
        + $"{PlatformInfo.RuntimeIdentifier} · {PlatformInfo.RuntimeDescription}";

    /// <summary>Loads the first vatSys profile found on this machine, if there is one.</summary>
    public async Task LoadDefaultProfileAsync()
    {
        var profiles = await Task.Run(() => VatSysProfileLocator.FindProfiles(Paths));
        if (profiles.Count == 0)
        {
            var roots = string.Join(" or ", VatSysProfileLocator.SearchRoots(Paths));
            Status = $"No vatSys profile found in {roots}. Use Open profile to choose one.";
            return;
        }

        // Australia is the profile the client is being built against, so it is
        // opened in preference to whatever sorts first.
        var preferred = profiles.FirstOrDefault(p =>
            Path.GetFileName(p).Equals("Australia", StringComparison.OrdinalIgnoreCase)) ?? profiles[0];
        await LoadProfileAsync(preferred);
    }

    /// <summary>Loads the vatSys profile in a folder and shows its first position.</summary>
    public async Task LoadProfileAsync(string directory)
    {
        IsLoading = true;
        Status = $"Loading {directory}…";
        try
        {
            var result = await Task.Run(() => VatSysProfileLoader.Load(directory));
            Apply(result);
        }
        catch (DatasetLoadException e)
        {
            Status = e.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>Asks the traffic source for new positions once and updates the tracks.</summary>
    public async Task RefreshTrafficAsync(CancellationToken cancellationToken = default)
    {
        if (TrafficSource is not { } source) return;

        try
        {
            var reports = await source.FetchAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            _latestTracks = _trackStore.Update(reports);
            _lastFetch = DateTimeOffset.UtcNow;
            _assumed.IntersectWith(_latestTracks.Select(t => t.Callsign));
            RebuildTracks();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException or IOException)
        {
            // The last picture stays up; it is better than an empty screen.
            TrafficStatus = $"{source.Name} unavailable: {e.Message}";
        }
    }

    /// <summary>Takes a flight as your own, or gives it up. Local to this client: nothing is sent anywhere.</summary>
    public void SetAssumed(string callsign, bool assumed)
    {
        var changed = assumed ? _assumed.Add(callsign) : _assumed.Remove(callsign);
        if (changed) RebuildTracks();
    }

    public bool IsAssumed(string callsign) => _assumed.Contains(callsign);

    partial void OnLiveTrafficChanged(bool value)
    {
        _trafficLoop?.Cancel();
        _trafficLoop = null;

        if (!value)
        {
            _latestTracks = [];
            _assumed.Clear();
            Tracks = [];
            TrafficStatus = "Traffic off";
            return;
        }

        if (TrafficSource is null)
        {
            TrafficStatus = "No traffic source";
            return;
        }

        TrafficStatus = $"Contacting {TrafficSource.Name}…";
        _trafficLoop = new CancellationTokenSource();
        _ = RunTrafficLoopAsync(_trafficLoop.Token);
    }

    private async Task RunTrafficLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(TrafficInterval);
            do
            {
                await RefreshTrafficAsync(cancellationToken);
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException)
        {
            // Traffic was switched off.
        }
    }

    private void Apply(DatasetLoadResult result)
    {
        var dataset = result.Dataset;

        _updatingMaps = true;
        Dataset = dataset;
        Maps = dataset.Maps
            .OrderBy(m => m.Folder, StringComparer.OrdinalIgnoreCase)
            .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Select(m => new MapItemViewModel(m, OnMapVisibilityChanged))
            .ToList();
        Positions = dataset.Positions.Select(p => new PositionItemViewModel(p)).ToList();
        Diagnostics = result.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning).ToList();
        _updatingMaps = false;

        var info = dataset.Info;
        Status = $"{info.Name} AIRAC {info.Airac}{info.Revision} · {dataset.Maps.Count} maps · "
               + $"{dataset.Sectors.Count} sectors · {dataset.Positions.Count} positions";

        // Open on an air situation display if the dataset has one.
        SelectedPosition = Positions.FirstOrDefault(p => p.Position.Type == PositionType.ASD)
                           ?? Positions.FirstOrDefault();
        if (SelectedPosition is null)
        {
            _area = JurisdictionArea.Empty;
            RebuildVisibleMaps();
            RebuildTracks();
        }
    }

    partial void OnSelectedPositionChanged(PositionItemViewModel? value)
    {
        if (value is null || Dataset is null) return;

        // Selecting a position shows exactly the maps it lists.
        var wanted = value.Position.MapReferences
            .Select(Dataset.FindMap)
            .OfType<MapDefinition>()
            .ToHashSet();

        _updatingMaps = true;
        foreach (var map in Maps) map.IsVisible = wanted.Contains(map.Map);
        _updatingMaps = false;
        RebuildVisibleMaps();

        // The position's sectors are the airspace this controller is responsible for.
        _area = JurisdictionArea.For(Dataset, value.Position.SectorNames);
        RebuildTracks();

        if (value.Position is { DefaultCentre: { } centre, DefaultRange: { } range })
        {
            ViewRequested?.Invoke(centre, range);
        }
    }

    private void OnMapVisibilityChanged()
    {
        if (!_updatingMaps) RebuildVisibleMaps();
    }

    private void RebuildVisibleMaps() =>
        VisibleMaps = Maps.Where(m => m.IsVisible).Select(m => m.Map).ToList();

    /// <summary>Below this ground speed, in knots, an aircraft is taken to be on the ground.</summary>
    public const int AirborneSpeed = 40;

    private void RebuildTracks()
    {
        // An air situation display leaves out aircraft on the ground, which
        // would otherwise pile up on top of each other at every airport. A
        // ground display shows everything.
        var showGround = SelectedPosition?.Position.Type == PositionType.ASMGCS;

        var tracks = new List<DisplayTrack>(_latestTracks.Count);
        var concerned = 0;
        foreach (var track in _latestTracks)
        {
            var assumed = _assumed.Contains(track.Callsign);
            if (!showGround && !assumed && track.GroundSpeed < AirborneSpeed) continue;

            var state = assumed ? TrackState.Assumed
                : _area.Contains(track.Position, track.Altitude) ? TrackState.Concerned
                : TrackState.Unconcerned;
            if (state != TrackState.Unconcerned) concerned++;
            tracks.Add(new DisplayTrack(track, state));
        }

        Tracks = tracks;
        if (_lastFetch is { } fetched)
        {
            TrafficStatus = $"{concerned} in your airspace · {_assumed.Count} assumed · "
                          + $"{_latestTracks.Count} on the network · {TrafficSource?.Name} {fetched:HH:mm:ss}Z";
        }
    }
}

/// <summary>One map in the list, with its on/off state.</summary>
public sealed partial class MapItemViewModel(MapDefinition map, Action visibilityChanged) : ObservableObject
{
    public MapDefinition Map { get; } = map;

    public string Id => Map.Id;

    [ObservableProperty]
    private bool _isVisible;

    partial void OnIsVisibleChanged(bool value) => visibilityChanged();
}

/// <summary>One position in the position list.</summary>
public sealed class PositionItemViewModel(Position position)
{
    public Position Position { get; } = position;

    public string Label { get; } = position.Group is null ? position.Name : $"{position.Group} — {position.Name}";
}
