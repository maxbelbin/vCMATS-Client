using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Datasets;

/// <summary>
/// The airspace a set of sectors covers: every volume of every sector, each a
/// boundary between two levels. Answers whether an aircraft is inside it.
/// </summary>
public sealed class JurisdictionArea
{
    private sealed record Block(IReadOnlyList<Coordinate> Outline, int Lower, int Upper, double MinLat, double MaxLat, double MinLon, double MaxLon);

    private readonly List<Block> _blocks;

    private JurisdictionArea(List<Block> blocks)
    {
        _blocks = blocks;
    }

    public static JurisdictionArea Empty { get; } = new([]);

    /// <summary>True when the sectors named no usable airspace.</summary>
    public bool IsEmpty => _blocks.Count == 0;

    /// <summary>Builds the airspace of the named sectors from a dataset. Unknown names are ignored.</summary>
    public static JurisdictionArea For(Dataset dataset, IEnumerable<string> sectorNames)
    {
        var sectors = dataset.Sectors.ToLookup(s => s.Name, StringComparer.OrdinalIgnoreCase);
        var volumes = dataset.Volumes.ToLookup(v => v.Name, StringComparer.OrdinalIgnoreCase);
        var boundaries = dataset.Boundaries.ToLookup(b => b.Name, StringComparer.OrdinalIgnoreCase);

        var blocks = new List<Block>();
        var volumeNames = sectorNames
            .SelectMany(name => sectors[name])
            .SelectMany(sector => sector.VolumeNames)
            .Distinct(StringComparer.OrdinalIgnoreCase);

        foreach (var volume in volumeNames.SelectMany(name => volumes[name]))
        {
            foreach (var boundary in volume.BoundaryNames.SelectMany(name => boundaries[name]))
            {
                if (boundary.Points.Count < 3) continue;
                blocks.Add(new Block(
                    boundary.Points,
                    volume.LowerLimit,
                    volume.UpperLimit,
                    boundary.Points.Min(p => p.Latitude),
                    boundary.Points.Max(p => p.Latitude),
                    boundary.Points.Min(p => p.Longitude),
                    boundary.Points.Max(p => p.Longitude)));
            }
        }

        return new JurisdictionArea(blocks);
    }

    /// <summary>Whether a position at an altitude, in feet, is inside any of the volumes.</summary>
    public bool Contains(Coordinate position, int altitude)
    {
        foreach (var block in _blocks)
        {
            if (altitude < block.Lower || altitude > block.Upper) continue;
            if (position.Latitude < block.MinLat || position.Latitude > block.MaxLat) continue;
            if (position.Longitude < block.MinLon || position.Longitude > block.MaxLon) continue;
            if (IsInside(block.Outline, position)) return true;
        }

        return false;
    }

    /// <summary>
    /// Ray casting on latitude and longitude. Good for boundaries that do not
    /// cross the 180° meridian or a pole, which covers continental airspace.
    /// </summary>
    private static bool IsInside(IReadOnlyList<Coordinate> outline, Coordinate point)
    {
        var inside = false;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
        {
            var a = outline[i];
            var b = outline[j];
            if ((a.Latitude > point.Latitude) == (b.Latitude > point.Latitude)) continue;

            var crossing = a.Longitude
                + (point.Latitude - a.Latitude) / (b.Latitude - a.Latitude) * (b.Longitude - a.Longitude);
            if (point.Longitude < crossing) inside = !inside;
        }

        return inside;
    }
}
