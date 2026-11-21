using CommunityToolkit.Mvvm.ComponentModel;
using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Datasets.VatSys;
using vCMATS.Client.Core.Geo;
using vCMATS.Client.Core.Platform;

namespace vCMATS.Client.ViewModels;

/// <summary>
/// The main window: loads a dataset and decides which of its maps are shown.
/// </summary>
public sealed partial class MainViewModel : ViewModelBase
{
    private bool _updatingMaps;

    public MainViewModel(AppPaths paths)
    {
        Paths = paths;
    }

    public AppPaths Paths { get; }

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

        await LoadProfileAsync(profiles[0]);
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
        if (SelectedPosition is null) RebuildVisibleMaps();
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
