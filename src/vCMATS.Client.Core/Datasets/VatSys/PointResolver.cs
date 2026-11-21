using System.Globalization;
using System.Text.RegularExpressions;
using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Datasets.VatSys;

/// <summary>
/// Turns the point references found in maps into positions. A reference is one of:
/// <list type="bullet">
/// <item>a coordinate;</item>
/// <item>the name of a fix, navaid or airport (<c>MAKKA</c>);</item>
/// <item>a navaid with its type, to tell a VOR from an NDB of the same name (<c>CS VOR</c>);</item>
/// <item>a bearing and distance from a point: name, three digits of degrees true,
/// three digits of nautical miles (<c>PEA304015</c>, <c>ML VOR097015</c>);</item>
/// <item>a stretch of an airway (<c>VALRA.A339.ELBIS</c>).</item>
/// </list>
/// </summary>
internal sealed partial class PointResolver
{
    private readonly record struct Candidate(Coordinate Position, string? NavaidType);

    private readonly Dictionary<string, List<Candidate>> _fixes = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Coordinate> _airports = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Airway> _airways = new(StringComparer.OrdinalIgnoreCase);

    public PointResolver(Airspace airspace)
    {
        foreach (var fix in airspace.Fixes)
        {
            if (!_fixes.TryGetValue(fix.Name, out var list)) _fixes[fix.Name] = list = [];
            list.Add(new Candidate(fix.Position, fix.NavaidType));
        }

        foreach (var airport in airspace.Airports) _airports.TryAdd(airport.Icao, airport.Position);
        foreach (var airway in airspace.Airways) _airways.TryAdd(airway.Name, airway);
    }

    /// <summary>Appends the position or positions a reference stands for.</summary>
    /// <param name="near">Used to choose between points that share a name: the closest one wins.</param>
    /// <returns>False when the reference could not be resolved; nothing is appended.</returns>
    public bool TryAppend(string token, Coordinate? near, List<Coordinate> into)
    {
        if (TryResolve(token, near, out var position))
        {
            into.Add(position);
            return true;
        }

        return !VatSysCoordinate.LooksLikeCoordinate(token) && TryAppendAirwaySegment(token, near, into);
    }

    /// <summary>Resolves a reference that stands for exactly one position.</summary>
    public bool TryResolve(string token, Coordinate? near, out Coordinate position)
    {
        if (VatSysCoordinate.TryParse(token, out position)) return true;
        if (VatSysCoordinate.LooksLikeCoordinate(token)) return false;
        return TryResolveName(token.Trim(), near, out position);
    }

    private bool TryResolveName(string token, Coordinate? near, out Coordinate position)
    {
        // "CS VOR" or "ML VOR097015": a navaid qualified by its type, optionally
        // followed by a bearing and distance from it.
        var typed = TypedNavaid().Match(token);
        if (typed.Success)
        {
            if (!TryFind(typed.Groups["name"].Value, typed.Groups["type"].Value, near, out position)) return false;
            if (typed.Groups["bearing"].Success) position = Offset(position, typed);
            return true;
        }

        if (TryFind(token, navaidType: null, near, out position)) return true;

        // "PEA304015": only tried once the whole text has failed as a name,
        // because a fix can legitimately end in digits.
        var relative = BearingDistance().Match(token);
        if (relative.Success && TryFind(relative.Groups["name"].Value, navaidType: null, near, out position))
        {
            position = Offset(position, relative);
            return true;
        }

        return false;
    }

    private static Coordinate Offset(Coordinate origin, Match match) => origin.Offset(
        double.Parse(match.Groups["bearing"].Value, CultureInfo.InvariantCulture),
        double.Parse(match.Groups["distance"].Value, CultureInfo.InvariantCulture));

    private bool TryFind(string name, string? navaidType, Coordinate? near, out Coordinate position)
    {
        position = default;
        if (!_fixes.TryGetValue(name, out var candidates))
        {
            return navaidType is null && _airports.TryGetValue(name, out position);
        }

        var found = false;
        var bestDistance = double.MaxValue;
        foreach (var candidate in candidates)
        {
            if (navaidType is not null
                && !string.Equals(candidate.NavaidType, navaidType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // With nothing to measure from, the first definition wins.
            var distance = near is null ? 0 : candidate.Position.DistanceTo(near.Value);
            if (!found || distance < bestDistance)
            {
                found = true;
                bestDistance = distance;
                position = candidate.Position;
            }
        }

        return found;
    }

    private bool TryAppendAirwaySegment(string token, Coordinate? near, List<Coordinate> into)
    {
        var first = token.IndexOf('.');
        var last = token.LastIndexOf('.');
        if (first <= 0 || last <= first + 1 || last >= token.Length - 1) return false;

        var from = token[..first].Trim();
        var to = token[(last + 1)..].Trim();
        if (!_airways.TryGetValue(token[(first + 1)..last].Trim(), out var airway)) return false;

        var start = IndexOf(airway.Points, from);
        var end = IndexOf(airway.Points, to);
        if (start < 0 || end < 0) return false;

        var resolved = new List<Coordinate>();
        var step = start <= end ? 1 : -1;
        for (var i = start; i != end + step; i += step)
        {
            // Along an airway the best hint for a repeated name is the point before it.
            var hint = resolved.Count > 0 ? resolved[^1] : near;
            if (TryResolveName(airway.Points[i], hint, out var position)) resolved.Add(position);
        }

        if (resolved.Count == 0) return false;
        into.AddRange(resolved);
        return true;
    }

    private static int IndexOf(IReadOnlyList<string> points, string name)
    {
        for (var i = 0; i < points.Count; i++)
        {
            if (points[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return -1;
    }

    [GeneratedRegex(
        @"^(?<name>\w{1,5})\s+(?<type>VOR|NDB|TAC)((?<bearing>[0-2]\d\d|3[0-5]\d)(?<distance>\d{3}))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TypedNavaid();

    [GeneratedRegex(
        @"^(?<name>\w{2,5}?)(?<bearing>[0-2]\d\d|3[0-5]\d)(?<distance>\d{3})$",
        RegexOptions.CultureInvariant)]
    private static partial Regex BearingDistance();
}
