using System.Xml.Linq;
using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Datasets.VatSys;

public sealed partial class VatSysProfileLoader
{
    private List<MapDefinition> ReadMaps(PointResolver resolver)
    {
        var maps = new List<MapDefinition>();
        var mapsDirectory = Directory.EnumerateDirectories(_directory)
            .FirstOrDefault(d => Path.GetFileName(d).Equals("Maps", StringComparison.OrdinalIgnoreCase));
        if (mapsDirectory is null)
        {
            _diagnostics.Add(new DatasetDiagnostic(DiagnosticSeverity.Info, "Maps", "The profile has no Maps folder."));
            return maps;
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MatchCasing = MatchCasing.CaseInsensitive,
        };

        // Sorted so the result is the same on every file system.
        var files = Directory.EnumerateFiles(mapsDirectory, "*.xml", options)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in files)
        {
            var relative = Path.GetRelativePath(_directory, path).Replace('\\', '/');

            // A map's folder is the name of the directory its file sits in, and
            // nothing above that: vatSys identifies maps the same way.
            var parent = Path.GetDirectoryName(path)!;
            var folder = Path.GetFullPath(parent).Equals(Path.GetFullPath(mapsDirectory), StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : Path.GetFileName(parent);

            XElement root;
            try
            {
                root = LoadXml(path);
            }
            catch (Exception e) when (e is System.Xml.XmlException or IOException or UnauthorizedAccessException)
            {
                _diagnostics.Add(new DatasetDiagnostic(
                    DiagnosticSeverity.Error, relative, $"The file could not be read and was skipped: {e.Message}"));
                continue;
            }

            foreach (var element in root.Children("Map"))
            {
                var map = ReadMap(element, folder, relative, resolver);
                if (map is null) continue;

                if (!seen.Add(map.Id))
                {
                    Warn(relative, $"Map '{map.Id}' is defined more than once; the later definition was ignored.");
                    continue;
                }

                maps.Add(map);
            }
        }

        return maps;
    }

    private MapDefinition? ReadMap(XElement element, string folder, string file, PointResolver resolver)
    {
        var name = element.Attr("Name");
        if (name is null)
        {
            Warn(file, "Skipped a map with no name.");
            return null;
        }

        var type = element.EnumAttr<MapType>("Type");
        if (type is null)
        {
            Warn(file, $"Map '{name}' has an unknown type '{element.Attr("Type")}'; treated as System.");
        }

        Coordinate? centre = null;
        if (element.Attr("Center", "Centre") is { } centreText)
        {
            if (VatSysCoordinate.TryParse(centreText, out var parsed)) centre = parsed;
            else Warn(file, $"Map '{name}' has an unreadable centre '{centreText}'.");
        }

        // A pattern on the map is the default for its lines.
        var defaultPattern = element.EnumAttr<LinePattern>("Pattern") ?? LinePattern.Solid;

        var lines = new List<MapLine>();
        var symbols = new List<MapSymbols>();
        var labels = new List<MapLabels>();
        var runways = new List<MapRunway>();
        var infills = new List<MapInfill>();

        foreach (var child in element.Elements())
        {
            switch (child.Name.LocalName.ToLowerInvariant())
            {
                case "line":
                {
                    var points = ReadPoints(child, centre, resolver, file, name);
                    if (points.Count > 1)
                    {
                        lines.Add(new MapLine(
                            child.Attr("Name"),
                            child.EnumAttr<LinePattern>("Pattern") ?? defaultPattern,
                            child.DoubleAttr("Width") ?? 1.0,
                            points));
                    }

                    break;
                }

                case "infill":
                {
                    var points = ReadPoints(child, centre, resolver, file, name);
                    if (points.Count > 2) infills.Add(new MapInfill(child.Attr("Name"), points));
                    break;
                }

                case "symbol":
                {
                    var symbolType = child.EnumAttr<SymbolType>("Type");
                    if (symbolType is null)
                    {
                        Warn(file, $"Map '{name}' has a symbol of unknown type '{child.Attr("Type")}'; skipped.");
                        break;
                    }

                    var points = ReadPoints(child, centre, resolver, file, name);
                    if (points.Count > 0) symbols.Add(new MapSymbols(symbolType.Value, points));
                    break;
                }

                case "label":
                    labels.Add(ReadLabels(child, centre, resolver, file, name));
                    break;

                case "runway":
                    if (ReadRunway(child, file, name) is { } runway) runways.Add(runway);
                    break;
            }
        }

        return new MapDefinition(
            Id: folder.Length == 0 ? name : $"{folder}/{name}",
            Folder: folder,
            Name: name,
            Type: type ?? MapType.System,
            Priority: element.IntAttr("Priority") ?? 99,
            Centre: centre,
            CustomColourName: element.Attr("CustomColourName"),
            Lines: lines,
            Symbols: symbols,
            Labels: labels,
            Runways: runways,
            Infills: infills,
            SourceFile: file);
    }

    /// <summary>
    /// Collects every point of a line, infill or symbol set, in document order.
    /// Points appear as text directly inside the element, inside
    /// <c>&lt;Point&gt;</c> children, or both, and each piece of text may hold
    /// several references separated by slashes.
    /// </summary>
    private List<Coordinate> ReadPoints(
        XElement element, Coordinate? centre, PointResolver resolver, string file, string mapName)
    {
        var points = new List<Coordinate>();
        foreach (var node in element.Nodes())
        {
            var text = node switch
            {
                XText t => t.Value,
                XElement e when e.Name.LocalName.Equals("Point", StringComparison.OrdinalIgnoreCase) => e.Value,
                _ => null,
            };

            foreach (var token in ProfileXml.PointTokens(text))
            {
                if (!resolver.TryAppend(token, centre, points))
                {
                    Warn(file, UnresolvedMessage(token, mapName));
                }
            }
        }

        return points;
    }

    private MapLabels ReadLabels(
        XElement element, Coordinate? centre, PointResolver resolver, string file, string mapName)
    {
        var items = new List<MapLabel>();
        foreach (var point in element.Children("Point"))
        {
            var explicitText = point.Attr("Name");
            foreach (var token in ProfileXml.PointTokens(point.Value))
            {
                if (resolver.TryResolve(token, centre, out var position))
                {
                    // With no Name, the label shows the reference itself.
                    items.Add(new MapLabel(explicitText ?? token, position));
                }
                else
                {
                    Warn(file, UnresolvedMessage(token, mapName));
                }
            }
        }

        return new MapLabels(
            element.BoolAttr("HasLeader", fallback: true),
            element.EnumAttr<LabelOrientation>("LabelOrientation"),
            element.EnumAttr<LabelAlignment>("Alignment"),
            element.EnumAttr<LabelVerticalAlignment>("VerticalAlignment"),
            items);
    }

    private MapRunway? ReadRunway(XElement element, string file, string mapName)
    {
        var thresholds = new List<MapThreshold>();
        foreach (var threshold in element.Children("Threshold"))
        {
            if (!VatSysCoordinate.TryParse(threshold.Attr("Position"), out var position))
            {
                Warn(file, $"Map '{mapName}' has a runway threshold with an unreadable position '{threshold.Attr("Position")}'.");
                continue;
            }

            thresholds.Add(new MapThreshold(
                threshold.Attr("Name") ?? string.Empty,
                position,
                threshold.DoubleAttr("ExtendedCentrelineTrack"),
                threshold.DoubleAttr("ExtendedCentrelineLength"),
                threshold.DoubleAttr("ExtendedCentrelineTickInterval")));
        }

        return thresholds.Count == 0 ? null : new MapRunway(element.Attr("Name") ?? string.Empty, thresholds);
    }

    private static string UnresolvedMessage(string token, string mapName) =>
        VatSysCoordinate.LooksLikeCoordinate(token)
            ? $"Map '{mapName}': skipped unreadable coordinate '{token}'."
            : $"Map '{mapName}': skipped '{token}', which is not a known fix, navaid, airport or airway segment.";
}
