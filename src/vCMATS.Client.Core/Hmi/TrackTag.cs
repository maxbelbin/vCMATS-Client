using System.Globalization;
using vCMATS.Client.Core.Traffic;

namespace vCMATS.Client.Core.Hmi;

/// <summary>How a flight relates to the controller at this position.</summary>
public enum TrackState
{
    /// <summary>Not in this controller's airspace and not theirs.</summary>
    Unconcerned,

    /// <summary>In this controller's airspace but not assumed.</summary>
    Concerned,

    /// <summary>Assumed by this controller.</summary>
    Assumed,
}

/// <summary>
/// Builds the text of a track's tag. The arrangement follows the tags of
/// modern European en-route systems: speed and type above the callsign,
/// levels below it, destination last. A flight of no concern gets a short
/// tag; pointing at any tag expands it.
/// </summary>
public static class TrackTag
{
    public const string ClimbArrow = "↑";
    public const string DescentArrow = "↓";

    /// <summary>The marker placed before the callsign of a flight with no flight plan.</summary>
    public const string NoFlightPlanMarker = "@";

    /// <summary>The lines of a tag, top to bottom.</summary>
    /// <param name="detailed">True when the controller is pointing at the track.</param>
    public static IReadOnlyList<string> Lines(Track track, TrackState state, bool detailed)
    {
        var plan = track.FlightPlan;
        var callsign = plan is null ? NoFlightPlanMarker + track.Callsign : track.Callsign;
        var levels = Join(FlightLevel(track.Altitude) + TendencySymbol(track.Tendency), RequestedLevel(track));

        if (state == TrackState.Unconcerned && !detailed)
        {
            return [callsign, levels];
        }

        var lines = new List<string>
        {
            Join(Speed(track.GroundSpeed), plan?.AircraftType),
            callsign,
            levels,
        };

        if (plan?.Arrival is { } arrival) lines.Add(arrival);

        if (detailed)
        {
            lines.Add(Join(plan?.Departure, plan?.Arrival, plan?.FlightRules));
            lines.Add(Join(
                track.Squawk is null ? null : "A" + track.Squawk,
                "H" + ((int)Math.Round(track.Heading) % 360).ToString("D3", CultureInfo.InvariantCulture),
                VerticalRate(track.VerticalRate)));
        }

        return lines.Where(l => l.Length > 0).ToList();
    }

    /// <summary>An altitude in feet as three digits of hundreds of feet: 35,000 is <c>350</c>.</summary>
    public static string FlightLevel(int altitude) =>
        Math.Max(0, (int)Math.Round(altitude / 100.0)).ToString("D3", CultureInfo.InvariantCulture);

    /// <summary>Ground speed in tens of knots, the way tags show it: 452 knots is <c>45</c>.</summary>
    public static string Speed(int groundSpeed) =>
        Math.Max(0, (int)Math.Round(groundSpeed / 10.0)).ToString("D2", CultureInfo.InvariantCulture);

    public static string TendencySymbol(VerticalTendency tendency) => tendency switch
    {
        VerticalTendency.Climbing => ClimbArrow,
        VerticalTendency.Descending => DescentArrow,
        _ => string.Empty,
    };

    /// <summary>The filed level, left out once the aircraft is flying it.</summary>
    private static string? RequestedLevel(Track track)
    {
        if (track.FlightPlan?.CruiseAltitude is not { } cruise) return null;
        var requested = FlightLevel(cruise);
        return requested == FlightLevel(track.Altitude) ? null : requested;
    }

    /// <summary>Rate in hundreds of feet per minute with its sign, or nothing when level.</summary>
    private static string? VerticalRate(int rate)
    {
        var hundreds = (int)Math.Round(rate / 100.0);
        return hundreds == 0 ? null : hundreds.ToString("+00;-00", CultureInfo.InvariantCulture);
    }

    private static string Join(params string?[] parts) =>
        string.Join(' ', parts.Where(p => !string.IsNullOrEmpty(p)));
}
