using System.Runtime.InteropServices;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using vCMATS.Client.Core.Platform;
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

    private static WriteableBitmap Capture(MainWindow window)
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

    /// <summary>Set VCMATS_SCREENSHOT_DIR to keep what the tests painted, for a look by eye.</summary>
    private static void SaveIfRequested(WriteableBitmap frame, string name)
    {
        var directory = Environment.GetEnvironmentVariable("VCMATS_SCREENSHOT_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;

        Directory.CreateDirectory(directory);
        frame.Save(Path.Combine(directory, name), PngBitmapEncoderOptions.Default);
    }
}
