using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Traffic;

/// <summary>What a flight filed, as far as the display needs it.</summary>
/// <param name="FlightRules">I, V, Y or Z.</param>
/// <param name="CruiseAltitude">Requested level, in feet.</param>
public sealed record FlightPlan(
    string? FlightRules,
    string? AircraftType,
    string? Departure,
    string? Arrival,
    string? Route,
    int? CruiseAltitude,
    string? AssignedSquawk);

/// <summary>One position report for one aircraft, as a traffic source delivers it.</summary>
/// <param name="Altitude">Feet.</param>
/// <param name="GroundSpeed">Knots.</param>
/// <param name="Heading">Degrees true.</param>
public sealed record PilotReport(
    string Callsign,
    Coordinate Position,
    int Altitude,
    int GroundSpeed,
    double Heading,
    string? Squawk,
    FlightPlan? FlightPlan,
    DateTimeOffset LastUpdated);

public enum VerticalTendency
{
    Level,
    Climbing,
    Descending,
}

/// <summary>An aircraft as the display tracks it: its latest report plus what was learned from earlier ones.</summary>
/// <param name="VerticalRate">Feet per minute, positive in a climb; 0 until two reports have been seen.</param>
/// <param name="History">Earlier positions, newest first.</param>
public sealed record Track(
    string Callsign,
    Coordinate Position,
    int Altitude,
    int GroundSpeed,
    double Heading,
    string? Squawk,
    FlightPlan? FlightPlan,
    int VerticalRate,
    VerticalTendency Tendency,
    IReadOnlyList<Coordinate> History,
    DateTimeOffset LastUpdated);

/// <summary>Somewhere position reports come from: the network, a public feed, a recording or a test.</summary>
public interface ITrafficSource
{
    /// <summary>A short name for the status line.</summary>
    string Name { get; }

    /// <summary>The latest report for every aircraft the source knows about.</summary>
    Task<IReadOnlyList<PilotReport>> FetchAsync(CancellationToken cancellationToken);
}
