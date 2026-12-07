using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using vCMATS.Client.Controls;
using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Datasets.VatSys;
using vCMATS.Client.Core.Geo;
using vCMATS.Client.Core.Hmi;
using vCMATS.Client.Core.Platform;
using vCMATS.Client.Core.Traffic;
using vCMATS.Client.Tests.Datasets;
using vCMATS.Client.ViewModels;
using vCMATS.Client.Views;

namespace vCMATS.Client.Tests.Views;

public class MainWindowTests
{
    private static MainViewModel NewViewModel() => new(AppPaths.ForCurrentUser());

    [AvaloniaFact]
    public void Main_window_opens_on_this_platform()
    {
        var window = new MainWindow { DataContext = NewViewModel() };

        window.Show();

        Assert.True(window.IsVisible);
        Assert.Equal("vCMATS", window.Title);
    }

    [AvaloniaFact]
    public async Task Loading_a_profile_opens_its_first_situation_display()
    {
        var viewModel = NewViewModel();
        var window = new MainWindow { DataContext = viewModel };
        window.Show();

        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);

        Assert.Equal("vCMATS — Testland (YTST)", window.Title);
        Assert.Equal(4, viewModel.Maps.Count);
        Assert.Equal(2, viewModel.Positions.Count);

        // The ground position comes first in the file, but an air situation
        // display is preferred, and only the maps it lists are switched on.
        Assert.Equal("Enroute — Testland Centre", viewModel.SelectedPosition!.Label);
        Assert.Equal(["COAST", "Town/GROUND"], viewModel.VisibleMaps.Select(m => m.Id).Order());

        Assert.Equal(400, window.MapView.Range);
        Assert.Equal(-10, window.MapView.Centre.Latitude, precision: 6);
        Assert.Equal(122, window.MapView.Centre.Longitude, precision: 6);
    }

    [AvaloniaFact]
    public async Task Ticking_a_map_shows_it()
    {
        var viewModel = NewViewModel();
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);

        viewModel.Maps.Single(m => m.Id == "NO_CENTRE").IsVisible = true;
        Assert.Contains(viewModel.VisibleMaps, m => m.Id == "NO_CENTRE");

        viewModel.Maps.Single(m => m.Id == "COAST").IsVisible = false;
        Assert.DoesNotContain(viewModel.VisibleMaps, m => m.Id == "COAST");
    }

    [AvaloniaFact]
    public async Task A_folder_that_is_not_a_profile_is_reported_not_thrown()
    {
        var viewModel = NewViewModel();

        await viewModel.LoadProfileAsync(Path.Combine(VatSysProfileLoaderTests.FixturePath, "Maps"));

        Assert.Null(viewModel.Dataset);
        Assert.Contains("not a vatSys profile", viewModel.Status);
        Assert.False(viewModel.IsLoading);
    }

    [AvaloniaFact]
    public async Task The_maps_are_painted()
    {
        var viewModel = NewViewModel();
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        var empty = DistinctColours(Capture(window));

        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);
        var painted = Capture(window);

        // Lines, a fill, symbols and text bring colours that a blank display lacks.
        Assert.True(DistinctColours(painted) > empty, "Loading a profile did not change what was drawn.");
        SaveIfRequested(painted, "testland.png");
    }

    [AvaloniaFact]
    public void Dashes_stay_aligned_as_an_off_screen_boundary_is_panned_across_the_dateline()
    {
        var dataset = VatSysProfileLoader.Load(VatSysProfileLoaderTests.FixturePath).Dataset;
        var boundary = new MapDefinition(
            "Boundary", "", "Boundary", MapType.System, 0, null, null,
            [new MapLine(null, LinePattern.Dashed, 2, [new Coordinate(0, 174), new Coordinate(0, -174)])],
            [], [], [], [], "Boundary.xml");
        var map = new MapCanvas { Dataset = dataset, VisibleMaps = [boundary] };
        var window = new Window { Width = 640, Height = 480, Content = map };

        map.ShowView(new Coordinate(0, 160), 60);
        window.Show();
        using var empty = Capture(window);
        var withoutBoundary = DistinctColours(empty);

        // At the equator, range 60 spans one degree of longitude. Move by a
        // whole number of pixels so the same dashes can be compared after panning.
        const int shift = 37;
        var halfShiftDegrees = shift / map.Bounds.Width / 2;
        map.ShowView(new Coordinate(0, 180 - halfShiftDegrees), 60);
        using var west = Capture(window);
        Assert.True(DistinctColours(west) > withoutBoundary);

        map.ShowView(new Coordinate(0, -180 + halfShiftDegrees), 60);
        using var east = Capture(window);
        Assert.True(DistinctColours(east) > withoutBoundary);
        var centre = map.TranslatePoint(new Point(map.Bounds.Width / 2, map.Bounds.Height / 2), window)!.Value;
        var westPixels = ReadPixelRow(west, (int)centre.Y);
        var eastPixels = ReadPixelRow(east, (int)centre.Y);
        const int sampleWidth = 160;
        var start = (int)centre.X - sampleWidth / 2;
        Assert.True(westPixels.Skip(start + shift).Take(sampleWidth).Distinct().Count() > 1);
        var matching = Enumerable.Range(start, sampleWidth).Count(x => westPixels[x + shift] == eastPixels[x]);
        Assert.True(matching >= sampleWidth * 0.95, "The dash phase changed after panning.");

        map.ShowView(new Coordinate(0, -160), 60);
        using var away = Capture(window);
        Assert.Equal(withoutBoundary, DistinctColours(away));
    }

    [AvaloniaFact]
    public async Task A_published_profile_can_be_painted()
    {
        var path = Environment.GetEnvironmentVariable("VCMATS_VATSYS_PROFILE");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(path), "Set VCMATS_VATSYS_PROFILE to a vatSys profile folder to run this test.");

        var viewModel = NewViewModel();
        var window = new MainWindow { DataContext = viewModel };
        window.Show();

        await viewModel.LoadProfileAsync(path!);
        Assert.NotNull(viewModel.Dataset);
        SaveIfRequested(Capture(window), "published-first-position.png");

        // Every position's default view must paint without error.
        foreach (var position in viewModel.Positions)
        {
            viewModel.SelectedPosition = position;
            Capture(window);
        }

        var ground = viewModel.Positions.FirstOrDefault(p => p.Position.Type == Core.Datasets.PositionType.ASMGCS);
        if (ground is not null)
        {
            viewModel.SelectedPosition = ground;
            SaveIfRequested(Capture(window), "published-ground-position.png");
        }
    }

    // Three aircraft around the invented profile: one in the centre's airspace,
    // one beneath it, one well outside.
    private static readonly PilotReport[] Traffic =
    [
        Report("INSIDE", -10, 122, 35000),
        Report("BELOW", -10.6, 123, 5000),
        Report("FARAWAY", -30, 140, 35000),
    ];

    private static PilotReport Report(string callsign, double latitude, double longitude, int altitude) => new(
        callsign,
        new Coordinate(latitude, longitude),
        altitude,
        450,
        90,
        "3412",
        new FlightPlan("I", "B738", "YTST", "YNOE", null, 35000, null),
        new DateTimeOffset(2026, 1, 1, 3, 0, 0, TimeSpan.Zero));

    private sealed class FakeTraffic(params PilotReport[] reports) : ITrafficSource
    {
        public Exception? Failure { get; set; }

        public string Name => "Test traffic";

        public Task<IReadOnlyList<PilotReport>> FetchAsync(CancellationToken cancellationToken) =>
            Failure is null
                ? Task.FromResult<IReadOnlyList<PilotReport>>(reports)
                : Task.FromException<IReadOnlyList<PilotReport>>(Failure);
    }

    private static TrackState StateOf(MainViewModel viewModel, string callsign) =>
        viewModel.Tracks.Single(t => t.Track.Callsign == callsign).State;

    [AvaloniaFact]
    public async Task Traffic_is_sorted_by_whether_it_is_in_the_positions_airspace()
    {
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic(Traffic);
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);

        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TrackState.Concerned, StateOf(viewModel, "INSIDE"));
        Assert.Equal(TrackState.Unconcerned, StateOf(viewModel, "BELOW"));
        Assert.Equal(TrackState.Unconcerned, StateOf(viewModel, "FARAWAY"));
        Assert.StartsWith("1 in your airspace · 0 assumed · 3 on the network", viewModel.TrafficStatus);

        // The ground position owns no sectors, so nothing is in its airspace.
        viewModel.SelectedPosition = viewModel.Positions.Single(p => p.Position.Name == "YTST");
        Assert.All(viewModel.Tracks, t => Assert.Equal(TrackState.Unconcerned, t.State));
    }

    [AvaloniaFact]
    public async Task Aircraft_on_the_ground_are_left_off_an_air_situation_display()
    {
        var parked = Report("PARKED", -10.25, 122, 120) with { GroundSpeed = 0 };
        var taxiing = Report("TAXI", -10.25, 122.001, 120) with { GroundSpeed = 18 };
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic([.. Traffic, parked, taxiing]);
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);

        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["BELOW", "FARAWAY", "INSIDE"], viewModel.Tracks.Select(t => t.Track.Callsign).Order());
        Assert.Contains("5 on the network", viewModel.TrafficStatus);

        // A ground display is where they belong.
        viewModel.SelectedPosition = viewModel.Positions.Single(p => p.Position.Name == "YTST");
        Assert.Equal(5, viewModel.Tracks.Count);

        // A flight you have assumed is never hidden from you.
        viewModel.SelectedPosition = viewModel.Positions.Single(p => p.Position.Name == "Testland Centre");
        viewModel.SetAssumed("TAXI", true);
        Assert.Contains(viewModel.Tracks, t => t.Track.Callsign == "TAXI");
    }

    [AvaloniaFact]
    public async Task A_flight_can_be_assumed_and_given_up()
    {
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic(Traffic);
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        viewModel.SetAssumed("FARAWAY", true);
        Assert.Equal(TrackState.Assumed, StateOf(viewModel, "FARAWAY"));
        Assert.True(viewModel.IsAssumed("faraway"));

        // Assumption survives new positions arriving.
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TrackState.Assumed, StateOf(viewModel, "FARAWAY"));

        viewModel.SetAssumed("FARAWAY", false);
        Assert.Equal(TrackState.Unconcerned, StateOf(viewModel, "FARAWAY"));
    }

    [AvaloniaFact]
    public async Task A_failing_traffic_source_keeps_the_last_picture()
    {
        var source = new FakeTraffic(Traffic);
        var viewModel = NewViewModel();
        viewModel.TrafficSource = source;
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        source.Failure = new HttpRequestException("no route to host");
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, viewModel.Tracks.Count);
        Assert.Equal("Test traffic unavailable: no route to host", viewModel.TrafficStatus);
    }

    [AvaloniaFact]
    public void Switching_traffic_off_clears_the_display()
    {
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic(Traffic);
        viewModel.TrafficInterval = TimeSpan.FromHours(1);

        viewModel.LiveTraffic = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(3, viewModel.Tracks.Count);

        viewModel.LiveTraffic = false;
        Assert.Empty(viewModel.Tracks);
        Assert.Equal("Traffic off", viewModel.TrafficStatus);
    }

    [AvaloniaFact]
    public async Task Tracks_are_painted_and_respond_to_the_pointer()
    {
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic(Traffic);
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);
        var withoutTraffic = DistinctColours(Capture(window));

        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);
        var painted = Capture(window);
        Assert.True(DistinctColours(painted) > withoutTraffic, "Tracks did not change what was drawn.");
        SaveIfRequested(painted, "testland-traffic.png");

        // INSIDE sits exactly at the middle of the view the position opens on.
        var map = window.MapView;
        var middle = map.TranslatePoint(new Point(map.Bounds.Width / 2, map.Bounds.Height / 2), window)!.Value;

        Assert.Null(map.HoveredCallsign);
        window.MouseMove(middle);
        Assert.Equal("INSIDE", map.HoveredCallsign);
        SaveIfRequested(Capture(window), "testland-traffic-detailed.png");

        DisplayTrack? clicked = null;
        map.TrackClicked += (track, _) => clicked = track;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Assert.Equal("INSIDE", clicked?.Track.Callsign);
    }

    [AvaloniaFact]
    public async Task The_traffic_roster_and_scope_share_selection_and_flight_details()
    {
        var below = Traffic[1] with { FlightPlan = Traffic[1].FlightPlan! with { Route = "VIA DCT TEST" } };
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic(Traffic[0], below);
        viewModel.ShowAllTraffic = true;
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);
        using var frame = Capture(window);

        var list = Assert.IsType<ListBox>(window.FindControl<ListBox>("TrafficList"));
        var belowRow = viewModel.TrafficRows.Single(row => row.Callsign == "BELOW");
        var item = Assert.IsType<ListBoxItem>(list.ContainerFromItem(belowRow));
        Click(item);

        Assert.Equal("BELOW", window.MapView.SelectedCallsign);
        var details = Assert.IsType<FlightDetailsViewModel>(viewModel.SelectedFlight);
        Assert.Equal("5,000 ft", details.Altitude);
        Assert.Equal("35,000 ft", details.FiledAltitude);
        Assert.Equal("YTST", details.From);
        Assert.Equal("YNOE", details.To);
        Assert.Equal("VIA DCT TEST", details.Route);
        Assert.Equal("03:00:00Z", details.LastReport);

        // The INSIDE track is at the fixture position's default radar centre.
        Click(window.MapView);

        Assert.Equal("INSIDE", window.MapView.SelectedCallsign);
        Assert.Equal("INSIDE", Assert.IsType<TrafficRowViewModel>(list.SelectedItem).Callsign);
        Assert.Equal("INSIDE", viewModel.SelectedFlight?.Callsign);
        window.Close();

        void Click(Control control)
        {
            var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }
    }

    [AvaloniaFact]
    public async Task Selection_refreshes_with_the_report_and_clears_when_the_track_leaves()
    {
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic(Traffic);
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);
        viewModel.SelectTrack("INSIDE");

        var update = Traffic[0] with { Altitude = 34000, LastUpdated = Traffic[0].LastUpdated.AddSeconds(15) };
        viewModel.TrafficSource = new FakeTraffic(update, Traffic[1], Traffic[2]);
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        var list = Assert.IsType<ListBox>(window.FindControl<ListBox>("TrafficList"));
        Assert.Equal("INSIDE", window.MapView.SelectedCallsign);
        Assert.Equal("INSIDE", Assert.IsType<TrafficRowViewModel>(list.SelectedItem).Callsign);
        var details = Assert.IsType<FlightDetailsViewModel>(viewModel.SelectedFlight);
        Assert.Equal("34,000 ft", details.Altitude);
        Assert.Equal("35,000 ft", details.FiledAltitude);
        Assert.Equal("03:00:15Z", details.LastReport);

        viewModel.TrafficSource = new FakeTraffic(Traffic[1], Traffic[2]);
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        Assert.Null(window.MapView.SelectedCallsign);
        Assert.Null(list.SelectedItem);
        Assert.Null(viewModel.SelectedFlight);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Workspace_search_finds_outside_traffic_and_keeps_active_layers()
    {
        var outside = Traffic[2] with { FlightPlan = Traffic[2].FlightPlan! with { Arrival = "YBCS" } };
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic(Traffic[0], Traffic[1], outside);
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        Assert.Equal("INSIDE", Assert.Single(viewModel.TrafficRows).Callsign);
        viewModel.TrafficQuery = " ybCS ";
        Assert.Equal("FARAWAY", Assert.Single(viewModel.TrafficRows).Callsign);
        viewModel.TrafficQuery = "far";
        Assert.Equal("FARAWAY", Assert.Single(viewModel.TrafficRows).Callsign);

        var visible = viewModel.VisibleMaps.Select(map => map.Id).ToArray();
        viewModel.MapQuery = "no_centre";
        var match = Assert.Single(viewModel.FilteredMaps);
        Assert.Equal("NO_CENTRE", match.Id);
        Assert.False(match.IsVisible);
        Assert.Equal(visible, viewModel.VisibleMaps.Select(map => map.Id));

        viewModel.MapQuery = "";
        Assert.Equal(viewModel.Maps.Count, viewModel.FilteredMaps.Count);
        Assert.Equal(visible, viewModel.VisibleMaps.Select(map => map.Id));
    }

    [AvaloniaFact]
    public async Task Bearing_and_range_uses_track_position_and_escape_restores_track_clicks()
    {
        var viewModel = NewViewModel();
        viewModel.TrafficSource = new FakeTraffic(Traffic[0]);
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.LoadProfileAsync(VatSysProfileLoaderTests.FixturePath);
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);
        using var before = Capture(window);

        var map = window.MapView;
        var centre = map.TranslatePoint(new Point(map.Bounds.Width / 2, map.Bounds.Height / 2), window)!.Value;
        var end = centre + new Point(180, 0);
        var midpointX = (int)centre.X + 90;
        var sampleY = (int)centre.Y;
        var tool = window.FindControl<ToggleButton>("MeasureTool")!;
        var buttonCentre = tool.TranslatePoint(new Point(tool.Bounds.Width / 2, tool.Bounds.Height / 2), window)!.Value;
        DisplayTrack? menuTrack = null;
        map.TrackClicked += (track, _) => menuTrack = track;

        Click(buttonCentre);
        Assert.True(map.IsMeasuring);
        Click(centre);
        Click(end);
        Assert.Null(menuTrack);
        using var measured = Capture(window);
        SaveIfRequested(measured, "bearing-and-range.png");
        Assert.DoesNotContain(Enumerable.Range(sampleY - 2, 5), y => HasMeasurementInk(before, y));
        Assert.Contains(Enumerable.Range(sampleY - 2, 5), y => HasMeasurementInk(measured, y));

        var moved = Traffic[0] with
        {
            Position = new Coordinate(-9.5, 122),
            LastUpdated = Traffic[0].LastUpdated.AddSeconds(15),
        };
        viewModel.TrafficSource = new FakeTraffic(moved);
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);
        using var followed = Capture(window);
        Assert.DoesNotContain(Enumerable.Range(sampleY - 2, 5), y => HasMeasurementInk(followed, y));
        Assert.Contains(Enumerable.Range(sampleY - 80, 77), y => HasMeasurementInk(followed, y));

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(map.IsMeasuring);
        Assert.False(tool.IsChecked);
        viewModel.TrafficSource = new FakeTraffic(Traffic[0] with { LastUpdated = moved.LastUpdated.AddSeconds(15) });
        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);
        using var cancelled = Capture(window);
        Assert.DoesNotContain(Enumerable.Range(sampleY - 2, 5), y => HasMeasurementInk(cancelled, y));
        Click(centre);
        Assert.Equal("INSIDE", menuTrack?.Track.Callsign);
        window.Close();

        void Click(Point at)
        {
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
        }

        bool HasMeasurementInk(WriteableBitmap frame, int y)
        {
            var pixel = ReadPixelRow(frame, y)[midpointX];
            // Skia can return red and blue in either order, depending on the platform.
            var first = (pixel >> 16) & 0xff;
            var last = pixel & 0xff;
            return Math.Min(first, last) > 130 && Math.Abs(first - last) >= 15;
        }
    }

    [AvaloniaFact]
    public async Task Live_traffic_can_be_painted_over_a_published_profile()
    {
        var path = Environment.GetEnvironmentVariable("VCMATS_VATSYS_PROFILE");
        var live = Environment.GetEnvironmentVariable("VCMATS_LIVE_FEED");
        Assert.SkipWhen(
            string.IsNullOrWhiteSpace(path) || live != "1",
            "Set VCMATS_VATSYS_PROFILE and VCMATS_LIVE_FEED=1 to run this test. It contacts VATSIM's public data feed.");

        using var feed = new VatsimDataFeedSource();
        var viewModel = NewViewModel();
        viewModel.TrafficSource = feed;
        var window = new MainWindow { DataContext = viewModel };
        window.Show();
        await viewModel.LoadProfileAsync(path!);

        await viewModel.RefreshTrafficAsync(TestContext.Current.CancellationToken);

        Assert.NotEmpty(viewModel.Tracks);
        SaveIfRequested(Capture(window), "published-live-traffic.png");

        // Sydney's terminal area is where Australian traffic is densest.
        var busy = viewModel.Positions.FirstOrDefault(p => p.Position.Name.Contains("Sydney", StringComparison.OrdinalIgnoreCase)
                                                           && p.Position.Type == Core.Datasets.PositionType.ASD);
        if (busy is not null)
        {
            viewModel.SelectedPosition = busy;
            SaveIfRequested(Capture(window), "published-live-traffic-sydney.png");
        }
    }

    private static WriteableBitmap Capture(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        return window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Nothing was rendered.");
    }

    private static int DistinctColours(WriteableBitmap frame)
    {
        using var buffer = frame.Lock();
        var pixels = new int[buffer.Size.Width];
        var colours = new HashSet<int>();
        for (var y = 0; y < buffer.Size.Height; y++)
        {
            Marshal.Copy(buffer.Address + y * buffer.RowBytes, pixels, 0, pixels.Length);
            colours.UnionWith(pixels);
        }

        return colours.Count;
    }

    private static int[] ReadPixelRow(WriteableBitmap frame, int y)
    {
        using var buffer = frame.Lock();
        var pixels = new int[buffer.Size.Width];
        Marshal.Copy(buffer.Address + y * buffer.RowBytes, pixels, 0, pixels.Length);
        return pixels;
    }

    /// <summary>Set VCMATS_SCREENSHOT_DIR to keep what the tests painted, for a look by eye.</summary>
    private static void SaveIfRequested(WriteableBitmap frame, string name)
    {
        var directory = Environment.GetEnvironmentVariable("VCMATS_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;

        Directory.CreateDirectory(directory);
        frame.Save(Path.Combine(directory, name), PngBitmapEncoderOptions.Default);
    }
}
