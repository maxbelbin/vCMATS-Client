namespace vCMATS.Client.Core.Datasets;

/// <summary>
/// Everything the client knows about a piece of airspace: the points, maps,
/// sectors and positions a division publishes. The shape follows the vatSys
/// profile format, because that is what divisions already maintain.
/// </summary>
public sealed class Dataset
{
    private readonly Lazy<Dictionary<string, MapDefinition>> _mapsById;
    private readonly Lazy<ILookup<string, MapDefinition>> _mapsByName;

    public Dataset()
    {
        _mapsById = new(() =>
        {
            var byId = new Dictionary<string, MapDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (var map in Maps) byId.TryAdd(map.Id, map);
            return byId;
        });
        _mapsByName = new(() => Maps.ToLookup(m => m.Name, StringComparer.OrdinalIgnoreCase));
    }

    public required DatasetInfo Info { get; init; }
    public Airspace Airspace { get; init; } = Airspace.Empty;
    public IReadOnlyList<DatasetColour> Colours { get; init; } = [];
    public IReadOnlyList<MapDefinition> Maps { get; init; } = [];
    public IReadOnlyList<Boundary> Boundaries { get; init; } = [];
    public IReadOnlyList<Volume> Volumes { get; init; } = [];
    public IReadOnlyList<Sector> Sectors { get; init; } = [];
    public IReadOnlyList<Position> Positions { get; init; } = [];
    public IReadOnlyList<RestrictedArea> RestrictedAreas { get; init; } = [];
    public IReadOnlyList<Radar> Radars { get; init; } = [];

    /// <summary>Maps in the order they should be painted: highest priority number first, 0 last and so on top.</summary>
    public IEnumerable<MapDefinition> InDrawOrder(IEnumerable<MapDefinition> maps) =>
        maps.OrderByDescending(m => m.Priority);

    /// <summary>
    /// Finds the map a position refers to. References are the map's folder and
    /// name, such as <c>Adelaide/ASMGCS_YPAD_RWY</c>, or just the name for a map
    /// in the top-level folder. Letter case is ignored.
    /// </summary>
    public MapDefinition? FindMap(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference)) return null;

        var key = reference.Trim().Replace('\\', '/');
        if (_mapsById.Value.TryGetValue(key, out var map)) return map;

        // A bare name that is unique across every folder is unambiguous.
        var named = _mapsByName.Value[key].Take(2).ToList();
        return named.Count == 1 ? named[0] : null;
    }

    /// <summary>The colour a map is drawn in, or null when the dataset does not define it.</summary>
    public DatasetColour? ColourFor(MapDefinition map)
    {
        if (!string.IsNullOrEmpty(map.CustomColourName))
        {
            var custom = Colours.FirstOrDefault(c =>
                c.Id.Equals("Custom", StringComparison.OrdinalIgnoreCase)
                && c.Name.Equals(map.CustomColourName, StringComparison.OrdinalIgnoreCase));
            if (custom is not null) return custom;
        }

        // The same pairing of map type to colour that vatSys uses, so a profile
        // looks the way its authors designed it.
        var id = map.Type switch
        {
            MapType.System2 or MapType.Flex => "SecondaryMap",
            MapType.Local_Private or MapType.Global_Private => "UserMap",
            MapType.Supervisor or MapType.TDA or MapType.REST_NTZ_DAIW => "PRDArea",
            MapType.Filled => "Infill",
            MapType.Ground_RWY => "GroundRunway",
            MapType.Ground_TWY => "GroundTaxiway",
            MapType.Ground_APR => "GroundApron",
            MapType.Ground_BLD => "GroundBuilding",
            MapType.Ground_INF => "GroundOther",
            _ => "PrimaryMap",
        };
        return FindColour(id);
    }

    /// <summary>Looks up a colour by its identifier, such as <c>ASDBackground</c>.</summary>
    public DatasetColour? FindColour(string id) =>
        Colours.FirstOrDefault(c => c.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Identity and version of a dataset.</summary>
/// <param name="Name">Short name, for example <c>Australia</c>.</param>
/// <param name="FullName">Descriptive name.</param>
/// <param name="Airac">AIRAC cycle the data was built from, for example <c>2611</c>.</param>
/// <param name="Revision">Revision within the cycle.</param>
/// <param name="PublishDate">Publish date as written in the dataset.</param>
/// <param name="UpdateUrl">Where the publisher serves updates from.</param>
/// <param name="Servers">Named service endpoints the dataset declares.</param>
/// <param name="Directory">Folder the dataset was read from.</param>
public sealed record DatasetInfo(
    string Name,
    string FullName,
    string? Airac,
    string? Revision,
    string? PublishDate,
    string? UpdateUrl,
    IReadOnlyList<DatasetServer> Servers,
    string Directory);

public sealed record DatasetServer(string Name, string Url, int? Port);

/// <summary>A named colour. Custom colours share the id <c>Custom</c> and are told apart by name.</summary>
public sealed record DatasetColour(string Id, string Name, string Use, byte R, byte G, byte B);

public enum DiagnosticSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>Something the reader noticed in a dataset that the publisher may want to fix.</summary>
public sealed record DatasetDiagnostic(DiagnosticSeverity Severity, string File, string Message)
{
    public override string ToString() => $"{Severity}: {File}: {Message}";
}

/// <summary>A loaded dataset together with everything the reader had to skip or guess.</summary>
public sealed record DatasetLoadResult(Dataset Dataset, IReadOnlyList<DatasetDiagnostic> Diagnostics)
{
    public int WarningCount => Diagnostics.Count(d => d.Severity >= DiagnosticSeverity.Warning);
}

/// <summary>The dataset could not be read at all.</summary>
public sealed class DatasetLoadException(string message, Exception? inner = null) : Exception(message, inner);
