using System.Globalization;
using vCMATS.Client.Controls;
using vCMATS.Client.Core.Geo;
using vCMATS.Client.Core.Hmi;
using vCMATS.Client.Core.Traffic;

namespace vCMATS.Client.ViewModels;

public sealed class TrafficRowViewModel(DisplayTrack display)
{
    public DisplayTrack Display { get; } = display;
    public string Callsign => Display.Track.Callsign;
    public string Altitude => Display.Track.Altitude.ToString("N0", CultureInfo.InvariantCulture);
    public string State => Display.State switch
    {
        TrackState.Assumed => "Assumed",
        TrackState.Concerned => "In sector",
        _ => "Other",
    };
}

public sealed class FlightDetailsViewModel(DisplayTrack display)
{
    public string Callsign => display.Track.Callsign;
    public Coordinate Position => display.Track.Position;
    public string From => Value(display.Track.FlightPlan?.Departure);
    public string To => Value(display.Track.FlightPlan?.Arrival);
    public string AircraftType => Value(display.Track.FlightPlan?.AircraftType);
    public string FlightRules => display.Track.FlightPlan?.FlightRules switch
    {
        "I" => "IFR",
        "V" => "VFR",
        "Y" or "Z" => "Mixed",
        string rules => rules,
        _ => "—",
    };

    public string Altitude => Feet(display.Track.Altitude);
    public string FiledAltitude => display.Track.FlightPlan?.CruiseAltitude is { } altitude ? Feet(altitude) : "—";
    public string Speed => FormattableString.Invariant($"{display.Track.GroundSpeed} kt");
    public string Heading => FormattableString.Invariant($"{Math.Round(display.Track.Heading) % 360:000}°T");
    public string Squawk => Value(display.Track.Squawk);
    public string LastReport => FormattableString.Invariant($"{display.Track.LastUpdated.UtcDateTime:HH:mm:ss}Z");
    public string Route => Value(display.Track.FlightPlan?.Route);
    public bool HasRoute => !string.IsNullOrWhiteSpace(display.Track.FlightPlan?.Route);

    private static string Feet(int altitude) => FormattableString.Invariant($"{altitude:N0} ft");
    private static string Value(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
}
