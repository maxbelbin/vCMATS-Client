using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Traffic;

/// <summary>
/// Turns a stream of position reports into tracks, remembering enough about
/// each aircraft to give it a history trail and a climb or descent indication.
/// </summary>
public sealed class TrackStore
{
    /// <summary>A rate below this, in feet per minute, counts as level flight.</summary>
    public const int LevelRate = 200;

    private sealed class Entry
    {
        public required PilotReport Latest { get; set; }
        public List<Coordinate> History { get; } = [];
        public int VerticalRate { get; set; }
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How many earlier positions are kept for each aircraft.</summary>
    public int HistoryLength { get; init; } = 10;

    /// <summary>
    /// Takes the latest report for every aircraft and returns the tracks.
    /// An aircraft missing from the reports has gone and is dropped.
    /// </summary>
    public IReadOnlyList<Track> Update(IEnumerable<PilotReport> reports)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tracks = new List<Track>();

        foreach (var report in reports)
        {
            if (!seen.Add(report.Callsign)) continue;

            if (!_entries.TryGetValue(report.Callsign, out var entry))
            {
                _entries[report.Callsign] = entry = new Entry { Latest = report };
            }
            else if (report.LastUpdated > entry.Latest.LastUpdated)
            {
                var previous = entry.Latest;
                var minutes = (report.LastUpdated - previous.LastUpdated).TotalMinutes;
                entry.VerticalRate = (int)Math.Round((report.Altitude - previous.Altitude) / minutes);

                entry.History.Insert(0, previous.Position);
                if (entry.History.Count > HistoryLength) entry.History.RemoveAt(entry.History.Count - 1);
                entry.Latest = report;
            }

            // A report no newer than the last one changes nothing: sources
            // repeat themselves between an aircraft's own updates.
            tracks.Add(ToTrack(entry));
        }

        foreach (var gone in _entries.Keys.Where(k => !seen.Contains(k)).ToList()) _entries.Remove(gone);
        return tracks;
    }

    private static Track ToTrack(Entry entry)
    {
        var report = entry.Latest;
        var tendency = entry.VerticalRate switch
        {
            >= LevelRate => VerticalTendency.Climbing,
            <= -LevelRate => VerticalTendency.Descending,
            _ => VerticalTendency.Level,
        };

        return new Track(
            report.Callsign,
            report.Position,
            report.Altitude,
            report.GroundSpeed,
            report.Heading,
            report.Squawk,
            report.FlightPlan,
            entry.VerticalRate,
            tendency,
            entry.History.ToArray(),
            report.LastUpdated);
    }
}
