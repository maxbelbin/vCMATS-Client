using System.Globalization;
using System.Text.Json;
using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Traffic;

/// <summary>
/// Reads VATSIM's public data feed, the JSON document that lists everyone
/// connected to the network. It is read-only and needs no account, which
/// makes it a way to show real traffic before the client can connect to the
/// network itself. It cannot be used to control: it carries no ownership or
/// clearances, and positions arrive about every 15 seconds.
/// </summary>
public static class VatsimDataFeed
{
    /// <summary>Parses version 3 of the feed and returns the pilots in it.</summary>
    /// <exception cref="JsonException">The text is not a data feed document.</exception>
    public static IReadOnlyList<PilotReport> ParsePilots(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object
            || !document.RootElement.TryGetProperty("pilots", out var pilots)
            || pilots.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The document has no list of pilots.");
        }

        var reports = new List<PilotReport>(pilots.GetArrayLength());
        foreach (var pilot in pilots.EnumerateArray())
        {
            // Names and member numbers are in the feed too. They are never read:
            // the display has no use for them.
            var callsign = Text(pilot, "callsign");
            if (callsign is null
                || Number(pilot, "latitude") is not { } latitude
                || Number(pilot, "longitude") is not { } longitude)
            {
                continue;
            }

            var updated = DateTimeOffset.TryParse(
                Text(pilot, "last_updated"),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed)
                ? parsed
                : DateTimeOffset.MinValue;

            reports.Add(new PilotReport(
                callsign,
                new Coordinate(latitude, longitude),
                (int)Math.Round(Number(pilot, "altitude") ?? 0),
                (int)Math.Round(Number(pilot, "groundspeed") ?? 0),
                Number(pilot, "heading") ?? 0,
                Text(pilot, "transponder"),
                ReadFlightPlan(pilot),
                updated));
        }

        return reports;
    }

    /// <summary>Finds the address of the data feed in VATSIM's status document.</summary>
    public static string? ParseFeedUrl(string statusJson)
    {
        using var document = JsonDocument.Parse(statusJson);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("v3", out var v3)
            && v3.ValueKind == JsonValueKind.Array
            && v3.GetArrayLength() > 0
            ? v3[0].GetString()
            : null;
    }

    /// <summary>
    /// Reads a filed cruising level. Pilots write it as feet (<c>35000</c>), as a
    /// flight level (<c>FL350</c>, <c>F350</c>) or as hundreds of feet (<c>350</c>).
    /// </summary>
    public static int? ParseCruiseAltitude(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;

        var digits = text.Trim().TrimStart('F', 'f', 'L', 'l', 'A', 'a').Trim();
        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value <= 0)
        {
            return null;
        }

        return value < 1000 ? value * 100 : value;
    }

    private static FlightPlan? ReadFlightPlan(JsonElement pilot)
    {
        if (!pilot.TryGetProperty("flight_plan", out var plan) || plan.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return new FlightPlan(
            Text(plan, "flight_rules"),
            Text(plan, "aircraft_short") ?? Text(plan, "aircraft_faa") ?? Text(plan, "aircraft"),
            Text(plan, "departure"),
            Text(plan, "arrival"),
            Text(plan, "route"),
            ParseCruiseAltitude(Text(plan, "altitude")),
            Text(plan, "assigned_transponder"));
    }

    private static string? Text(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString()?.Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static double? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;
}

/// <summary>Fetches the public data feed over HTTPS.</summary>
public sealed class VatsimDataFeedSource : ITrafficSource, IDisposable
{
    /// <summary>VATSIM asks clients not to fetch the feed more often than it is rebuilt.</summary>
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(15);

    private const string DefaultStatusUrl = "https://status.vatsim.net/status.json";
    private const string DefaultFeedUrl = "https://data.vatsim.net/v3/vatsim-data.json";

    private readonly HttpClient _http;
    private readonly string _statusUrl;
    private string? _feedUrl;

    /// <param name="statusUrl">
    /// The network's status address, as a dataset declares it. The feed's own
    /// address is looked up from there, as VATSIM asks clients to do.
    /// </param>
    public VatsimDataFeedSource(string? statusUrl = null, HttpMessageHandler? handler = null)
    {
        _statusUrl = ToStatusDocument(statusUrl);
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(20);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("vCMATS/0.1");
    }

    public string Name => "VATSIM data feed";

    public async Task<IReadOnlyList<PilotReport>> FetchAsync(CancellationToken cancellationToken)
    {
        _feedUrl ??= await ResolveFeedUrlAsync(cancellationToken).ConfigureAwait(false);
        var json = await _http.GetStringAsync(_feedUrl, cancellationToken).ConfigureAwait(false);
        return VatsimDataFeed.ParsePilots(json);
    }

    public void Dispose() => _http.Dispose();

    private async Task<string> ResolveFeedUrlAsync(CancellationToken cancellationToken)
    {
        try
        {
            var status = await _http.GetStringAsync(_statusUrl, cancellationToken).ConfigureAwait(false);
            if (VatsimDataFeed.ParseFeedUrl(status) is { } url
                && Uri.TryCreate(url, UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps)
            {
                return url;
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return DefaultFeedUrl;
    }

    private static string ToStatusDocument(string? statusUrl)
    {
        if (string.IsNullOrWhiteSpace(statusUrl)
            || !Uri.TryCreate(statusUrl, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps)
        {
            return DefaultStatusUrl;
        }

        return uri.AbsolutePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? uri.ToString()
            : new Uri(uri, "status.json").ToString();
    }
}
