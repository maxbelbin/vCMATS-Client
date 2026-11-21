using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Datasets;

/// <summary>Named points and routes that maps and flight plans refer to.</summary>
public sealed record Airspace(
    IReadOnlyList<Fix> Fixes,
    IReadOnlyList<Airport> Airports,
    IReadOnlyList<Airway> Airways)
{
    public static Airspace Empty { get; } = new([], [], []);
}

public enum FixKind
{
    Fix,
    Navaid,
}

/// <summary>A waypoint or navaid. Navaid names are not unique: a VOR and an NDB may share one.</summary>
/// <param name="NavaidType">For navaids, the type as written in the dataset, such as VOR, NDB or TAC.</param>
/// <param name="Frequency">For navaids, the frequency as written in the dataset.</param>
public sealed record Fix(string Name, FixKind Kind, string? NavaidType, string? Frequency, Coordinate Position);

public sealed record Airport(
    string Icao,
    string FullName,
    Coordinate Position,
    int? Elevation,
    IReadOnlyList<AirportRunway> Runways);

/// <summary>One end of a runway.</summary>
public sealed record AirportRunway(string Name, Coordinate Position);

/// <summary>An airway as an ordered list of point names. Navaids carry their type, as in <c>CS VOR</c>.</summary>
public sealed record Airway(string Name, IReadOnlyList<string> Points);
