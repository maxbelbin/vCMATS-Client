using System.Text.Json;
using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Datasets.VatSys;
using vCMATS.Client.Core.Geo;
using vCMATS.Client.Core.Hmi;
using vCMATS.Client.Core.Traffic;
using vCMATS.Client.Tests.Datasets;

namespace vCMATS.Client.Tests.Traffic;

public class VatsimDataFeedTests
{
    // The shape of version 3 of the feed, cut down to two invented pilots.
    private const string Feed = """
        {
          "general": { "version": 3, "update_timestamp": "2026-01-01T03:00:15.1234567Z", "connected_clients": 2 },
          "pilots": [
            {
              "cid": 1000001, "name": "Not Read", "callsign": "TST123", "server": "TEST",
              "latitude": -10.0, "longitude": 122.0, "altitude": 34980, "groundspeed": 452,
              "transponder": "3412", "heading": 271, "qnh_mb": 1013,
              "flight_plan": {
                "flight_rules": "I", "aircraft": "B738/M-SDE2FGHIRWXY/LB1", "aircraft_faa": "B738/L",
                "aircraft_short": "B738", "departure": "YTST", "arrival": "YNOE", "alternate": "",
                "altitude": "FL350", "route": "ALPHA Z1 DELTA", "assigned_transponder": "3412"
              },
              "logon_time": "2026-01-01T01:00:00.0000000Z", "last_updated": "2026-01-01T03:00:10.0000000Z"
            },
            {
              "cid": 1000002, "name": "Not Read", "callsign": "VFR1",
              "latitude": -10.25, "longitude": 122.01, "altitude": 1500, "groundspeed": 95,
              "transponder": "1200", "heading": 90, "flight_plan": null,
              "last_updated": "2026-01-01T03:00:12.0000000Z"
            },
            { "callsign": "NOPOS" },
            { "latitude": 1.0, "longitude": 2.0 }
          ],
          "controllers": [], "atis": [], "prefiles": [ { "callsign": "PRE1" } ]
        }
        """;

    [Fact]
    public void Reads_pilots_and_their_flight_plans()
    {
        var pilots = VatsimDataFeed.ParsePilots(Feed);

        // The entries with no callsign or no position are skipped; prefiles are not aircraft.
        Assert.Equal(["TST123", "VFR1"], pilots.Select(p => p.Callsign));

        var jet = pilots[0];
        Assert.Equal(new Coordinate(-10, 122), jet.Position);
        Assert.Equal(34980, jet.Altitude);
        Assert.Equal(452, jet.GroundSpeed);
        Assert.Equal(271, jet.Heading);
        Assert.Equal("3412", jet.Squawk);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 3, 0, 10, TimeSpan.Zero), jet.LastUpdated);
        Assert.Equal(
            new FlightPlan("I", "B738", "YTST", "YNOE", "ALPHA Z1 DELTA", 35000, "3412"),
            jet.FlightPlan);

        Assert.Null(pilots[1].FlightPlan);
    }

    [Theory]
    [InlineData("35000", 35000)]
    [InlineData("FL350", 35000)]
    [InlineData("F350", 35000)]
    [InlineData("350", 35000)]
    [InlineData("A045", 4500)]
    [InlineData("4500", 4500)]
    [InlineData(" fl090 ", 9000)]
    public void Reads_a_cruising_level_however_it_was_filed(string filed, int feet)
    {
        Assert.Equal(feet, VatsimDataFeed.ParseCruiseAltitude(filed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("VFR")]
    [InlineData("0")]
    public void A_level_that_is_not_a_number_is_no_level(string? filed)
    {
        Assert.Null(VatsimDataFeed.ParseCruiseAltitude(filed));
    }

    [Fact]
    public void Anything_that_is_not_a_feed_is_refused()
    {
        Assert.ThrowsAny<JsonException>(() => VatsimDataFeed.ParsePilots("<html>busy</html>"));
        Assert.Throws<JsonException>(() => VatsimDataFeed.ParsePilots("""{ "general": {} }"""));
        Assert.Throws<JsonException>(() => VatsimDataFeed.ParsePilots("[]"));
    }

    [Fact]
    public void Finds_the_feed_address_in_the_status_document()
    {
        const string status = """{ "data": { "v3": ["https://data.example.invalid/v3/data.json"], "transceivers": [] } }""";

        Assert.Equal("https://data.example.invalid/v3/data.json", VatsimDataFeed.ParseFeedUrl(status));
        Assert.Null(VatsimDataFeed.ParseFeedUrl("""{ "data": { "v3": [] } }"""));
        Assert.Null(VatsimDataFeed.ParseFeedUrl("{}"));
    }

    [Fact]
    public async Task Fetches_the_feed_from_the_address_the_status_document_gives()
    {
        var handler = new StubHandler(url => url switch
        {
            "https://status.example.invalid/status.json" =>
                """{ "data": { "v3": ["https://data.example.invalid/feed.json"] } }""",
            "https://data.example.invalid/feed.json" => Feed,
            _ => null,
        });
        using var source = new VatsimDataFeedSource("https://status.example.invalid/", handler);

        var first = await source.FetchAsync(TestContext.Current.CancellationToken);
        var second = await source.FetchAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, first.Count);
        Assert.Equal(2, second.Count);

        // The status document is asked for once, then remembered.
        Assert.Equal(
            [
                "https://status.example.invalid/status.json",
                "https://data.example.invalid/feed.json",
                "https://data.example.invalid/feed.json",
            ],
            handler.Requests);
        Assert.All(handler.UserAgents, agent => Assert.StartsWith("vCMATS/", agent));
    }

    private sealed class StubHandler(Func<string, string?> respond) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];

        public List<string> UserAgents { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            Requests.Add(url);
            UserAgents.Add(request.Headers.UserAgent.ToString());

            var body = respond(url);
            return Task.FromResult(body is null
                ? new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}

public class TrackStoreTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 3, 0, 0, TimeSpan.Zero);

    private static PilotReport Report(string callsign, double longitude, int altitude, int seconds) =>
        new(callsign, new Coordinate(-10, longitude), altitude, 450, 90, "3412", null, Start.AddSeconds(seconds));

    [Fact]
    public void A_first_report_has_no_history_and_is_level()
    {
        var track = Assert.Single(new TrackStore().Update([Report("TST1", 120, 30000, 0)]));

        Assert.Empty(track.History);
        Assert.Equal(0, track.VerticalRate);
        Assert.Equal(VerticalTendency.Level, track.Tendency);
    }

    [Fact]
    public void Later_reports_build_a_trail_newest_first_and_a_vertical_rate()
    {
        var store = new TrackStore();
        store.Update([Report("TST1", 120.0, 30000, 0)]);
        store.Update([Report("TST1", 120.1, 30500, 15)]);
        var track = Assert.Single(store.Update([Report("TST1", 120.2, 31000, 30)]));

        Assert.Equal([120.1, 120.0], track.History.Select(p => p.Longitude));
        Assert.Equal(120.2, track.Position.Longitude);

        // 500 feet in 15 seconds.
        Assert.Equal(2000, track.VerticalRate);
        Assert.Equal(VerticalTendency.Climbing, track.Tendency);
    }

    [Theory]
    [InlineData(-500, VerticalTendency.Descending)]
    [InlineData(-49, VerticalTendency.Level)]
    [InlineData(0, VerticalTendency.Level)]
    [InlineData(49, VerticalTendency.Level)]
    [InlineData(50, VerticalTendency.Climbing)]
    public void Small_changes_in_altitude_count_as_level(int change, VerticalTendency expected)
    {
        var store = new TrackStore();
        store.Update([Report("TST1", 120.0, 30000, 0)]);
        var track = Assert.Single(store.Update([Report("TST1", 120.1, 30000 + change, 15)]));

        Assert.Equal(expected, track.Tendency);
    }

    [Fact]
    public void A_repeated_report_changes_nothing()
    {
        var store = new TrackStore();
        store.Update([Report("TST1", 120.0, 30000, 0)]);
        store.Update([Report("TST1", 120.1, 30500, 15)]);
        var track = Assert.Single(store.Update([Report("TST1", 120.1, 30500, 15)]));

        Assert.Single(track.History);
        Assert.Equal(2000, track.VerticalRate);
    }

    [Fact]
    public void The_trail_is_capped_and_departed_aircraft_are_dropped()
    {
        var store = new TrackStore { HistoryLength = 3 };
        for (var i = 0; i < 6; i++)
        {
            store.Update([Report("TST1", 120 + i * 0.1, 30000, i * 15), Report("GONE", 121, 10000, i * 15)]);
        }

        var tracks = store.Update([Report("TST1", 120.6, 30000, 90)]);

        var track = Assert.Single(tracks);
        Assert.Equal("TST1", track.Callsign);
        Assert.Equal(3, track.History.Count);

        // Coming back later starts a fresh trail.
        var back = store.Update([Report("GONE", 121, 10000, 200)]);
        Assert.Empty(back.Single().History);
    }
}

public class JurisdictionAreaTests
{
    private static readonly Dataset Dataset = VatSysProfileLoader.Load(VatSysProfileLoaderTests.FixturePath).Dataset;

    [Fact]
    public void An_aircraft_is_inside_when_within_both_the_outline_and_the_levels()
    {
        // Sector TST is volume TST: 9S to 11S, 119E to 125E, 8,500 to 60,000 feet.
        var area = JurisdictionArea.For(Dataset, ["TST"]);

        Assert.False(area.IsEmpty);
        Assert.True(area.Contains(new Coordinate(-10, 122), 35000));
        Assert.True(area.Contains(new Coordinate(-9.01, 119.01), 8500));

        Assert.False(area.Contains(new Coordinate(-10, 122), 8000));
        Assert.False(area.Contains(new Coordinate(-10, 122), 60001));
        Assert.False(area.Contains(new Coordinate(-8.9, 122), 35000));
        Assert.False(area.Contains(new Coordinate(-10, 125.1), 35000));
    }

    [Fact]
    public void Several_sectors_add_up()
    {
        // TWR adds the small control zone below the centre's airspace.
        var centre = JurisdictionArea.For(Dataset, ["TST"]);
        var both = JurisdictionArea.For(Dataset, ["tst", "TWR"]);
        var low = new Coordinate(-10.25, 122);

        Assert.False(centre.Contains(low, 1500));
        Assert.True(both.Contains(low, 1500));
        Assert.True(both.Contains(new Coordinate(-10, 122), 35000));

        // Between the top of the zone and the base of the centre's airspace is nobody's.
        Assert.False(both.Contains(low, 5000));
    }

    [Fact]
    public void Unknown_sectors_and_missing_boundaries_cover_nothing()
    {
        Assert.True(JurisdictionArea.For(Dataset, ["NOPE"]).IsEmpty);
        Assert.True(JurisdictionArea.For(Dataset, []).IsEmpty);
        Assert.False(JurisdictionArea.Empty.Contains(new Coordinate(-10, 122), 35000));
    }
}

public class TrackTagTests
{
    private static Track Track(
        int altitude = 34980,
        VerticalTendency tendency = VerticalTendency.Level,
        int rate = 0,
        bool withPlan = true,
        int? cruise = 35000) =>
        new(
            "TST123",
            new Coordinate(-10, 122),
            altitude,
            452,
            271.4,
            "3412",
            withPlan ? new FlightPlan("I", "B738", "YTST", "YNOE", "ALPHA Z1 DELTA", cruise, "3412") : null,
            rate,
            tendency,
            [],
            DateTimeOffset.UnixEpoch);

    [Fact]
    public void A_flight_of_no_concern_gets_a_short_tag()
    {
        Assert.Equal(["TST123", "350"], TrackTag.Lines(Track(), TrackState.Unconcerned, detailed: false));
    }

    [Theory]
    [InlineData(TrackState.Concerned)]
    [InlineData(TrackState.Assumed)]
    public void A_flight_that_matters_gets_speed_type_levels_and_destination(TrackState state)
    {
        Assert.Equal(["45 B738", "TST123", "350", "YNOE"], TrackTag.Lines(Track(), state, detailed: false));
    }

    [Fact]
    public void A_climbing_flight_shows_an_arrow_and_the_level_it_filed()
    {
        var climbing = Track(altitude: 24300, tendency: VerticalTendency.Climbing, rate: 1800);

        Assert.Equal(
            ["45 B738", "TST123", "243↑ 350", "YNOE"],
            TrackTag.Lines(climbing, TrackState.Assumed, detailed: false));

        var descending = Track(altitude: 12000, tendency: VerticalTendency.Descending, rate: -1500);
        Assert.Equal("120↓ 350", TrackTag.Lines(descending, TrackState.Assumed, detailed: false)[2]);
    }

    [Fact]
    public void Pointing_at_any_tag_expands_it()
    {
        var climbing = Track(altitude: 24300, tendency: VerticalTendency.Climbing, rate: 1840);

        Assert.Equal(
            ["45 B738", "TST123", "243↑ 350", "YNOE", "YTST YNOE I", "A3412 H271 +18"],
            TrackTag.Lines(climbing, TrackState.Unconcerned, detailed: true));

        // Level flight has no rate to show.
        Assert.Equal("A3412 H271", TrackTag.Lines(Track(), TrackState.Concerned, detailed: true)[^1]);
    }

    [Fact]
    public void A_flight_with_no_flight_plan_is_marked_and_shows_what_is_known()
    {
        var unknown = Track(altitude: 1500, withPlan: false);

        Assert.Equal(["@TST123", "015"], TrackTag.Lines(unknown, TrackState.Unconcerned, detailed: false));
        Assert.Equal(["45", "@TST123", "015"], TrackTag.Lines(unknown, TrackState.Concerned, detailed: false));
        Assert.Equal(["45", "@TST123", "015", "A3412 H271"], TrackTag.Lines(unknown, TrackState.Concerned, detailed: true));
    }

    [Theory]
    [InlineData(34980, "350")]
    [InlineData(35049, "350")]
    [InlineData(4500, "045")]
    [InlineData(0, "000")]
    [InlineData(-200, "000")]
    public void Levels_are_three_digits_of_hundreds_of_feet(int altitude, string expected)
    {
        Assert.Equal(expected, TrackTag.FlightLevel(altitude));
    }
}
