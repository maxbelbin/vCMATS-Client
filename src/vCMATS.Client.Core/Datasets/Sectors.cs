using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Datasets;

/// <summary>A named horizontal outline that volumes are built from.</summary>
public sealed record Boundary(string Name, IReadOnlyList<Coordinate> Points);

/// <summary>A block of airspace: one or more boundaries between two levels, in feet.</summary>
public sealed record Volume(string Name, int LowerLimit, int UpperLimit, IReadOnlyList<string> BoundaryNames);

/// <summary>A sector a controller can own.</summary>
/// <param name="Name">Short identifier, for example <c>ASP</c>.</param>
/// <param name="Callsign">Network callsign of the controller working it.</param>
/// <param name="Frequency">Frequency as written in the dataset.</param>
/// <param name="VolumeNames">Volumes that make up the sector.</param>
/// <param name="ResponsibleSectorNames">Sectors this one covers when they are not staffed.</param>
public sealed record Sector(
    string Name,
    string FullName,
    string Callsign,
    string Frequency,
    IReadOnlyList<string> VolumeNames,
    IReadOnlyList<string> ResponsibleSectorNames,
    bool DisplayInSectorsWindow,
    bool DisplayInHandoffWindow);

public enum PositionType
{
    /// <summary>Air situation display.</summary>
    ASD,

    /// <summary>Ground surveillance display for one airport.</summary>
    ASMGCS,
}

/// <summary>A working position: where the display opens and which maps and sectors it starts with.</summary>
/// <param name="Group">Menu group the position is listed under, if any.</param>
/// <param name="AsmgcsAirport">For ground displays, the airport shown.</param>
/// <param name="DefaultRange">Initial display range in nautical miles.</param>
/// <param name="MagneticVariation">Degrees, east positive.</param>
/// <param name="Rotation">Display rotation in degrees, for ground displays.</param>
/// <param name="MapReferences">Maps shown by default; resolve with <see cref="Dataset.FindMap"/>.</param>
public sealed record Position(
    string Name,
    string? Group,
    PositionType Type,
    string? AsmgcsAirport,
    Coordinate? DefaultCentre,
    double? DefaultRange,
    double? MagneticVariation,
    double? Rotation,
    IReadOnlyList<string> MapReferences,
    IReadOnlyList<string> SectorNames);

/// <summary>A restricted or danger area.</summary>
/// <param name="Type">Category as written in the dataset, such as Restricted or Danger.</param>
/// <param name="DaiwEnabled">Whether infringement alerting applies.</param>
public sealed record RestrictedArea(
    string Name,
    string Type,
    int AltitudeFloor,
    int AltitudeCeiling,
    bool DaiwEnabled,
    LinePattern LinePattern,
    IReadOnlyList<Coordinate> Points,
    IReadOnlyList<AreaActivation> Activations);

/// <summary>When an area is active. Times are UTC, as HHmm.</summary>
public sealed record AreaActivation(bool H24, string? Start, string? End);

/// <summary>A surveillance sensor.</summary>
/// <param name="Type">Sensor type as written in the dataset, such as PRI, SSR_ModeC or ADSB.</param>
/// <param name="Elevation">Feet.</param>
/// <param name="MaxRange">Nautical miles.</param>
public sealed record Radar(string Name, string Type, double Elevation, double MaxRange, Coordinate Position);
