using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Datasets;

/// <summary>A selectable background layer for the situation display.</summary>
/// <param name="Id">Folder and name joined with a forward slash; this is how positions refer to the map.</param>
/// <param name="Folder">Folder under <c>Maps</c>, with forward slashes, or empty for the top level.</param>
/// <param name="Priority">Drawing order. 0 is drawn on top of everything else.</param>
/// <param name="Centre">Rough centre, used to pick between points that share a name.</param>
/// <param name="CustomColourName">Name of a custom colour that overrides the colour implied by the type.</param>
/// <param name="SourceFile">File the map came from, relative to the dataset folder.</param>
public sealed record MapDefinition(
    string Id,
    string Folder,
    string Name,
    MapType Type,
    int Priority,
    Coordinate? Centre,
    string? CustomColourName,
    IReadOnlyList<MapLine> Lines,
    IReadOnlyList<MapSymbols> Symbols,
    IReadOnlyList<MapLabels> Labels,
    IReadOnlyList<MapRunway> Runways,
    IReadOnlyList<MapInfill> Infills,
    string SourceFile);

/// <summary>Map categories. The names are the vatSys ones, so they parse straight from a profile.</summary>
public enum MapType
{
    System,
    System2,
    Flex,
    Filled,
    Local_Private,
    Global_Private,
    Supervisor,
    TDA,
    REST_NTZ_DAIW,
    Ground_RWY,
    Ground_TWY,
    Ground_APR,
    Ground_BLD,
    Ground_BAK,
    Ground_INF,
}

public enum LinePattern
{
    Solid,
    Broken,
    Hash,
    Dashed,
    Dotted,
    None,
}

/// <summary>A polyline. <paramref name="Width"/> is the stroke width in pixels.</summary>
public sealed record MapLine(string? Name, LinePattern Pattern, double Width, IReadOnlyList<Coordinate> Points);

public enum SymbolType
{
    SolidTriangle,
    HollowTriangle,
    HollowTriangleWithBorder,
    SolidTriangleWithBorder,
    SolidSquare,
    SolidStar,
    HollowStar,
    MalteseCross,
    HollowSquare,
    Circle,
    DashedCircle,
    DotFillCircle,
    Hexagon,
    Reticle,
}

/// <summary>One symbol drawn at each of a set of points.</summary>
public sealed record MapSymbols(SymbolType Type, IReadOnlyList<Coordinate> Points);

public enum LabelOrientation
{
    N,
    NE,
    E,
    SE,
    S,
    SW,
    W,
    NW,
}

public enum LabelAlignment
{
    Left,
    Center,
    Right,
}

public enum LabelVerticalAlignment
{
    Top,
    Middle,
    Bottom,
}

/// <summary>A group of text labels that share their placement settings.</summary>
/// <param name="HasLeader">Whether a line is drawn from each point to its text.</param>
public sealed record MapLabels(
    bool HasLeader,
    LabelOrientation? Orientation,
    LabelAlignment? Alignment,
    LabelVerticalAlignment? VerticalAlignment,
    IReadOnlyList<MapLabel> Items);

public sealed record MapLabel(string Text, Coordinate Position);

public sealed record MapRunway(string Name, IReadOnlyList<MapThreshold> Thresholds);

/// <summary>A runway end, optionally with an extended centreline drawn out from it.</summary>
/// <param name="CentrelineTrack">Direction the centreline extends, in degrees true.</param>
/// <param name="CentrelineLength">Length of the centreline in nautical miles.</param>
/// <param name="CentrelineTickInterval">Spacing of tick marks along it in nautical miles.</param>
public sealed record MapThreshold(
    string Name,
    Coordinate Position,
    double? CentrelineTrack,
    double? CentrelineLength,
    double? CentrelineTickInterval);

/// <summary>A filled polygon.</summary>
public sealed record MapInfill(string? Name, IReadOnlyList<Coordinate> Points);
