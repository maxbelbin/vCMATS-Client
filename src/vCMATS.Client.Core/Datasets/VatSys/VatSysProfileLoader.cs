using System.Xml;
using System.Xml.Linq;
using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Datasets.VatSys;

/// <summary>
/// Reads a vatSys profile folder, exactly as a division publishes it, into a
/// <see cref="Dataset"/>. Nothing in the folder is changed.
/// </summary>
/// <remarks>
/// Only a missing or unreadable <c>Profile.xml</c> stops the load. Every other
/// problem (a missing file, a malformed coordinate, a reference to a map that
/// does not exist) is recorded as a diagnostic and skipped, because real
/// profiles contain a few of each and vatSys itself carries on.
/// </remarks>
public sealed partial class VatSysProfileLoader
{
    private readonly string _directory;
    private readonly List<DatasetDiagnostic> _diagnostics = [];

    private VatSysProfileLoader(string directory)
    {
        _directory = directory;
    }

    /// <summary>True when the folder contains a <c>Profile.xml</c>.</summary>
    public static bool IsProfileDirectory(string directory) =>
        Directory.Exists(directory) && FindFile(directory, "Profile.xml") is not null;

    /// <summary>Loads the profile in the given folder.</summary>
    /// <exception cref="DatasetLoadException">The folder is not a readable vatSys profile.</exception>
    public static DatasetLoadResult Load(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        directory = Path.GetFullPath(directory);
        if (!Directory.Exists(directory))
        {
            throw new DatasetLoadException($"The folder '{directory}' does not exist.");
        }

        return new VatSysProfileLoader(directory).Load();
    }

    private DatasetLoadResult Load()
    {
        var info = ReadProfile();
        var airspace = ReadAirspace();
        var resolver = new PointResolver(airspace);

        var (boundaries, volumes) = ReadVolumes();
        var dataset = new Dataset
        {
            Info = info,
            Airspace = airspace,
            Colours = ReadColours(),
            Maps = ReadMaps(resolver),
            Boundaries = boundaries,
            Volumes = volumes,
            Sectors = ReadSectors(),
            Positions = ReadPositions(),
            RestrictedAreas = ReadRestrictedAreas(),
            Radars = ReadRadars(),
        };

        CheckReferences(dataset);
        return new DatasetLoadResult(dataset, _diagnostics);
    }

    private DatasetInfo ReadProfile()
    {
        var path = FindFile(_directory, "Profile.xml")
            ?? throw new DatasetLoadException($"'{_directory}' is not a vatSys profile: it has no Profile.xml.");

        XElement root;
        try
        {
            root = LoadXml(path);
        }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
        {
            throw new DatasetLoadException($"Profile.xml could not be read: {e.Message}", e);
        }

        var version = root.Child("Version");
        var servers = new List<DatasetServer>();
        foreach (var server in root.Child("Servers")?.Elements() ?? [])
        {
            if (server.Attr("url") is { } url)
            {
                servers.Add(new DatasetServer(server.Name.LocalName, url, server.IntAttr("port")));
            }
        }

        var name = root.Attr("Name") ?? Path.GetFileName(_directory);
        return new DatasetInfo(
            Name: name,
            FullName: root.Attr("FullName") ?? name,
            Airac: version?.Attr("AIRAC"),
            Revision: version?.Attr("Revision"),
            PublishDate: version?.Attr("PublishDate"),
            UpdateUrl: version?.Attr("UpdateURL"),
            Servers: servers,
            Directory: _directory);
    }

    private Airspace ReadAirspace()
    {
        const string file = "Airspace.xml";
        var root = LoadOptional(file);
        if (root is null) return Airspace.Empty;

        var fixes = new List<Fix>();
        foreach (var point in root.Child("Intersections")?.Children("Point") ?? [])
        {
            var name = point.Attr("Name");
            if (name is null) continue;
            if (!VatSysCoordinate.TryParse(point.Value, out var position))
            {
                Warn(file, $"Point '{name}' has an unreadable position '{point.Value.Trim()}'.");
                continue;
            }

            var kind = point.EnumAttr<FixKind>("Type") ?? FixKind.Fix;
            fixes.Add(new Fix(name, kind, point.Attr("NavaidType"), point.Attr("Frequency"), position));
        }

        var airports = new List<Airport>();
        foreach (var airport in root.Child("Airports")?.Children("Airport") ?? [])
        {
            var icao = airport.Attr("ICAO");
            if (icao is null) continue;
            if (!VatSysCoordinate.TryParse(airport.Attr("Position"), out var position))
            {
                Warn(file, $"Airport '{icao}' has an unreadable position '{airport.Attr("Position")}'.");
                continue;
            }

            var runways = new List<AirportRunway>();
            foreach (var runway in airport.Children("Runway"))
            {
                if (runway.Attr("Name") is { } runwayName
                    && VatSysCoordinate.TryParse(runway.Attr("Position"), out var threshold))
                {
                    runways.Add(new AirportRunway(runwayName, threshold));
                }
            }

            airports.Add(new Airport(
                icao, airport.Attr("FullName") ?? icao, position, airport.IntAttr("Elevation"), runways));
        }

        var airways = new List<Airway>();
        foreach (var airway in root.Child("Airways")?.Children("Airway") ?? [])
        {
            if (airway.Attr("Name") is { } name)
            {
                airways.Add(new Airway(name, ProfileXml.PointTokens(airway.Value).ToList()));
            }
        }

        return new Airspace(fixes, airports, airways);
    }

    private List<DatasetColour> ReadColours()
    {
        const string file = "Colours.xml";
        var colours = new List<DatasetColour>();
        foreach (var colour in LoadOptional(file)?.Children("Colour") ?? [])
        {
            var id = colour.Attr("id");
            if (id is null) continue;

            var r = ProfileXml.ParseDouble(colour.Child("R")?.Value.Trim());
            var g = ProfileXml.ParseDouble(colour.Child("G")?.Value.Trim());
            var b = ProfileXml.ParseDouble(colour.Child("B")?.Value.Trim());
            if (r is null || g is null || b is null)
            {
                Warn(file, $"Colour '{id}' is missing a red, green or blue value.");
                continue;
            }

            colours.Add(new DatasetColour(
                id,
                colour.Child("Name")?.Value.Trim() ?? id,
                colour.Child("Use")?.Value.Trim() ?? string.Empty,
                ToByte(r.Value),
                ToByte(g.Value),
                ToByte(b.Value)));
        }

        return colours;

        static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
    }

    private (List<Boundary> Boundaries, List<Volume> Volumes) ReadVolumes()
    {
        const string file = "Volumes.xml";
        var boundaries = new List<Boundary>();
        var volumes = new List<Volume>();
        var root = LoadOptional(file);
        if (root is null) return (boundaries, volumes);

        foreach (var boundary in root.Children("Boundary"))
        {
            if (boundary.Attr("Name") is { } name)
            {
                boundaries.Add(new Boundary(name, ReadCoordinates(boundary.Value, file, $"boundary '{name}'")));
            }
        }

        foreach (var volume in root.Children("Volume"))
        {
            if (volume.Attr("Name") is { } name)
            {
                volumes.Add(new Volume(
                    name,
                    volume.IntAttr("LowerLimit") ?? 0,
                    volume.IntAttr("UpperLimit") ?? 0,
                    ProfileXml.NameList(volume.Child("Boundaries")?.Value)));
            }
        }

        return (boundaries, volumes);
    }

    private List<Sector> ReadSectors()
    {
        var sectors = new List<Sector>();
        foreach (var sector in LoadOptional("Sectors.xml")?.Children("Sector") ?? [])
        {
            if (sector.Attr("Name") is not { } name) continue;
            sectors.Add(new Sector(
                name,
                sector.Attr("FullName") ?? name,
                sector.Attr("Callsign") ?? string.Empty,
                sector.Attr("Frequency") ?? string.Empty,
                ProfileXml.NameList(sector.Child("Volumes")?.Value),
                ProfileXml.NameList(sector.Child("ResponsibleSectors")?.Value),
                sector.BoolAttr("DisplayInSectorsWindow", fallback: true),
                sector.BoolAttr("DisplayInHandoffWindow", fallback: true)));
        }

        return sectors;
    }

    private List<Position> ReadPositions()
    {
        const string file = "Positions.xml";
        var positions = new List<Position>();
        var root = LoadOptional(file);
        if (root is null) return positions;

        foreach (var position in root.Children("Position")) Add(position, group: null);
        foreach (var group in root.Children("Group"))
        {
            foreach (var position in group.Children("Position")) Add(position, group.Attr("Name"));
        }

        return positions;

        void Add(XElement element, string? group)
        {
            if (element.Attr("Name") is not { } name) return;

            Coordinate? centre = null;
            if (element.Attr("DefaultCenter", "DefaultCentre") is { } centreText)
            {
                if (VatSysCoordinate.TryParse(centreText, out var parsed)) centre = parsed;
                else Warn(file, $"Position '{name}' has an unreadable centre '{centreText}'.");
            }

            positions.Add(new Position(
                name,
                group,
                element.EnumAttr<PositionType>("Type") ?? PositionType.ASD,
                element.Attr("ASMGCSAirport"),
                centre,
                element.DoubleAttr("DefaultRange"),
                element.DoubleAttr("MagneticVariation"),
                element.DoubleAttr("Rotation"),
                Names(element.Child("Maps"), "Map"),
                Names(element.Child("Sectors"), "Sector")));
        }

        static List<string> Names(XElement? parent, string child) =>
            parent?.Children(child).Select(e => e.Attr("Name")).OfType<string>().ToList() ?? [];
    }

    private List<RestrictedArea> ReadRestrictedAreas()
    {
        const string file = "RestrictedAreas.xml";
        var areas = new List<RestrictedArea>();
        var root = LoadOptional(file);
        if (root is null) return areas;

        // Areas are grouped under one or more <Areas> elements, which may be nested.
        foreach (var area in root.Descendants().Where(e => e.Name.LocalName.Equals("RestrictedArea", StringComparison.OrdinalIgnoreCase)))
        {
            if (area.Attr("Name") is not { } name) continue;

            var activations = new List<AreaActivation>();
            foreach (var activation in area.Child("Activations")?.Children("Activation") ?? [])
            {
                activations.Add(new AreaActivation(
                    activation.BoolAttr("H24", fallback: false), activation.Attr("Start"), activation.Attr("End")));
            }

            areas.Add(new RestrictedArea(
                name,
                area.Attr("Type") ?? "Restricted",
                area.IntAttr("AltitudeFloor") ?? 0,
                area.IntAttr("AltitudeCeiling") ?? 0,
                area.BoolAttr("DAIWEnabled", fallback: false),
                area.EnumAttr<LinePattern>("LinePattern") ?? LinePattern.Solid,
                ReadCoordinates(area.Child("Area")?.Value, file, $"area '{name}'"),
                activations));
        }

        return areas;
    }

    private List<Radar> ReadRadars()
    {
        const string file = "Radars.xml";
        var radars = new List<Radar>();
        foreach (var radar in LoadOptional(file)?.Children("Radar") ?? [])
        {
            if (radar.Attr("Name") is not { } name) continue;

            var latitude = ProfileXml.ParseDouble(radar.Child("Lat")?.Value.Trim());
            var longitude = ProfileXml.ParseDouble(radar.Child("Long")?.Value.Trim());
            if (latitude is null || longitude is null)
            {
                Warn(file, $"Radar '{name}' has no readable position.");
                continue;
            }

            radars.Add(new Radar(
                name,
                radar.Attr("Type") ?? string.Empty,
                radar.DoubleAttr("Elevation") ?? 0,
                radar.DoubleAttr("MaxRange") ?? 0,
                new Coordinate(latitude.Value, longitude.Value)));
        }

        return radars;
    }

    private void CheckReferences(Dataset dataset)
    {
        var boundaryNames = dataset.Boundaries.Select(b => b.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var volumeNames = dataset.Volumes.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sectorNames = dataset.Sectors.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var volume in dataset.Volumes)
        {
            foreach (var missing in volume.BoundaryNames.Where(n => !boundaryNames.Contains(n)))
            {
                Warn("Volumes.xml", $"Volume '{volume.Name}' uses boundary '{missing}', which is not defined.");
            }
        }

        foreach (var sector in dataset.Sectors)
        {
            foreach (var missing in sector.VolumeNames.Where(n => !volumeNames.Contains(n)))
            {
                Warn("Sectors.xml", $"Sector '{sector.Name}' uses volume '{missing}', which is not defined.");
            }

            foreach (var missing in sector.ResponsibleSectorNames.Where(n => !sectorNames.Contains(n)))
            {
                Warn("Sectors.xml", $"Sector '{sector.Name}' covers sector '{missing}', which is not defined.");
            }
        }

        foreach (var position in dataset.Positions)
        {
            foreach (var missing in position.SectorNames.Where(n => !sectorNames.Contains(n)))
            {
                Warn("Positions.xml", $"Position '{position.Name}' uses sector '{missing}', which is not defined.");
            }

            foreach (var missing in position.MapReferences.Where(r => dataset.FindMap(r) is null).Distinct())
            {
                Warn("Positions.xml", $"Position '{position.Name}' uses map '{missing}', which was not found.");
            }
        }
    }

    /// <summary>Reads a slash-separated list that may only contain coordinates.</summary>
    private List<Coordinate> ReadCoordinates(string? text, string file, string owner)
    {
        var points = new List<Coordinate>();
        foreach (var token in ProfileXml.PointTokens(text))
        {
            if (VatSysCoordinate.TryParse(token, out var coordinate)) points.Add(coordinate);
            else Warn(file, $"Skipped unreadable coordinate '{token}' in {owner}.");
        }

        return points;
    }

    private XElement? LoadOptional(string fileName)
    {
        var path = FindFile(_directory, fileName);
        if (path is null)
        {
            _diagnostics.Add(new DatasetDiagnostic(
                DiagnosticSeverity.Info, fileName, "The profile does not contain this file."));
            return null;
        }

        try
        {
            return LoadXml(path);
        }
        catch (Exception e) when (e is XmlException or IOException or UnauthorizedAccessException)
        {
            _diagnostics.Add(new DatasetDiagnostic(
                DiagnosticSeverity.Error, fileName, $"The file could not be read and was skipped: {e.Message}"));
            return null;
        }
    }

    private void Warn(string file, string message) =>
        _diagnostics.Add(new DatasetDiagnostic(DiagnosticSeverity.Warning, file, message));

    private static XElement LoadXml(string path)
    {
        // DTDs are never needed by a profile, so refuse them outright.
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = File.OpenRead(path);
        using var reader = XmlReader.Create(stream, settings);
        return XDocument.Load(reader).Root ?? throw new XmlException("The document is empty.");
    }

    /// <summary>
    /// Finds a file by name without regard to letter case. Windows and macOS do
    /// that anyway; Linux does not, and a profile that says <c>airspace.xml</c>
    /// where vatSys expects <c>Airspace.xml</c> should still load there.
    /// </summary>
    private static string? FindFile(string directory, string fileName)
    {
        var exact = Path.Combine(directory, fileName);
        if (File.Exists(exact)) return exact;

        return Directory.EnumerateFiles(directory)
            .FirstOrDefault(f => Path.GetFileName(f).Equals(fileName, StringComparison.OrdinalIgnoreCase));
    }
}
