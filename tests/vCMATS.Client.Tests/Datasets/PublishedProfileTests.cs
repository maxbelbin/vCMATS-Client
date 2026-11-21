using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Datasets.VatSys;

namespace vCMATS.Client.Tests.Datasets;

/// <summary>
/// Checks the reader against a real, published vatSys profile. Published
/// profiles are not ours to copy into this repository, so the test only runs
/// when <c>VCMATS_VATSYS_PROFILE</c> points at one, for example a clone of
/// https://github.com/vatSys/australia-dataset.
/// </summary>
public class PublishedProfileTests
{
    private const string Variable = "VCMATS_VATSYS_PROFILE";

    [Fact]
    public void A_published_profile_loads_almost_cleanly()
    {
        var path = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(path), $"Set {Variable} to a vatSys profile folder to run this test.");

        var result = VatSysProfileLoader.Load(path!);
        var dataset = result.Dataset;

        Assert.False(string.IsNullOrWhiteSpace(dataset.Info.Name));
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);

        Assert.NotEmpty(dataset.Airspace.Fixes);
        Assert.NotEmpty(dataset.Airspace.Airports);
        Assert.NotEmpty(dataset.Colours);
        Assert.NotEmpty(dataset.Maps);
        Assert.NotEmpty(dataset.Sectors);
        Assert.NotEmpty(dataset.Volumes);
        Assert.NotEmpty(dataset.Positions);

        // Every map gets a colour, and every sector's airspace can be drawn.
        Assert.All(dataset.Maps, map => Assert.NotNull(dataset.ColourFor(map)));
        var boundaries = dataset.Boundaries.ToDictionary(b => b.Name, StringComparer.OrdinalIgnoreCase);
        Assert.All(dataset.Volumes, v => Assert.All(v.BoundaryNames, name => Assert.True(boundaries[name].Points.Count > 2)));

        // A hand-maintained profile always has a few loose ends, and vatSys
        // skips them quietly. More than a handful means the reader has
        // drifted from the format rather than the data being wrong.
        var points = dataset.Maps.Sum(m => m.Lines.Sum(l => l.Points.Count) + m.Symbols.Sum(s => s.Points.Count));
        Assert.True(
            result.WarningCount <= Math.Max(25, points / 2000),
            $"{result.WarningCount} warnings for {points} map points:\n" + string.Join('\n', result.Diagnostics.Take(40)));

        var references = dataset.Positions.SelectMany(p => p.MapReferences).ToList();
        var resolved = references.Count(r => dataset.FindMap(r) is not null);
        Assert.True(resolved >= references.Count * 0.98, $"Only {resolved} of {references.Count} position maps were found.");
    }
}
