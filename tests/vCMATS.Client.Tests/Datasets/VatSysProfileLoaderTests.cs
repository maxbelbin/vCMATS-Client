using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Datasets.VatSys;
using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Tests.Datasets;

/// <summary>
/// Loads the made-up profile under Fixtures/TestProfile. It is written in the
/// vatSys format and includes the irregularities found in published profiles.
/// </summary>
public class VatSysProfileLoaderTests
{
    internal static string FixturePath { get; } =
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "TestProfile");

    private static readonly Lazy<DatasetLoadResult> Loaded = new(() => VatSysProfileLoader.Load(FixturePath));

    private static Dataset Dataset => Loaded.Value.Dataset;

    private static IReadOnlyList<DatasetDiagnostic> Diagnostics => Loaded.Value.Diagnostics;

    private static MapDefinition Map(string reference) =>
        Dataset.FindMap(reference) ?? throw new InvalidOperationException($"Map '{reference}' was not loaded.");

    private static void AssertAt(double latitude, double longitude, Coordinate actual, int precision = 6)
    {
        Assert.Equal(latitude, actual.Latitude, precision);
        Assert.Equal(longitude, actual.Longitude, precision);
    }

    private static void AssertWarned(string fragment) =>
        Assert.Contains(Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Message.Contains(fragment));

    [Fact]
    public void Reads_the_profile_identity()
    {
        var info = Dataset.Info;

        Assert.Equal("Testland", info.Name);
        Assert.Equal("Testland (YTST)", info.FullName);
        Assert.Equal("2601", info.Airac);
        Assert.Equal("a", info.Revision);
        Assert.Equal("20260101", info.PublishDate);
        Assert.Equal("https://example.invalid/data/Testland", info.UpdateUrl);
        Assert.Contains(info.Servers, s => s is { Name: "G2G", Url: "voice.example.invalid", Port: 64738 });
        Assert.Contains(info.Servers, s => s is { Name: "VATSIMStatus", Port: null });
    }

    [Fact]
    public void Reads_fixes_navaids_airports_and_airways()
    {
        var airspace = Dataset.Airspace;

        // BROKE has no readable position and is dropped.
        Assert.Equal(8, airspace.Fixes.Count);
        AssertWarned("'BROKE'");

        var vor = Assert.Single(airspace.Fixes, f => f is { Name: "TWN", NavaidType: "VOR" });
        Assert.Equal(FixKind.Navaid, vor.Kind);
        Assert.Equal("112.100", vor.Frequency);
        AssertAt(-10, 122, vor.Position);

        var airport = Assert.Single(airspace.Airports, a => a.Icao == "YTST");
        Assert.Equal("Testville", airport.FullName);
        Assert.Equal(120, airport.Elevation);
        Assert.Equal(["09", "27"], airport.Runways.Select(r => r.Name));
        Assert.Null(Assert.Single(airspace.Airports, a => a.Icao == "YNOE").Elevation);

        var airway = Assert.Single(airspace.Airways);
        Assert.Equal(["ALPHA", "BRAVO", "TWN VOR", "CHARL", "DELTA"], airway.Points);
    }

    [Fact]
    public void Reads_colours_and_skips_incomplete_ones()
    {
        Assert.Equal(5, Dataset.Colours.Count);
        Assert.Equal(new DatasetColour("PrimaryMap", "DarkGrey", "System Maps", 90, 90, 90), Dataset.FindColour("primarymap"));
        AssertWarned("Colour 'Broken'");
    }

    [Fact]
    public void Finds_files_whatever_their_letter_case()
    {
        // The fixture has sectors.xml where vatSys expects Sectors.xml, and a
        // map file ending in .XML. Both must load on Linux as well as Windows.
        Assert.Equal(2, Dataset.Sectors.Count);
        Assert.NotNull(Dataset.FindMap("Town/GROUND"));
    }

    [Fact]
    public void Identifies_maps_by_folder_and_name()
    {
        Assert.Equal(["COAST", "NO_CENTRE", "Town/GROUND", "Town/UNKNOWN_TYPE"], Dataset.Maps.Select(m => m.Id).Order());

        var ground = Map("Town/GROUND");
        Assert.Equal("Town", ground.Folder);
        Assert.Equal("GROUND", ground.Name);
        Assert.Equal("Maps/Town/GROUND.XML", ground.SourceFile);

        Assert.Same(ground, Dataset.FindMap("town/ground"));
        Assert.Same(ground, Dataset.FindMap(@"Town\GROUND"));
        Assert.Same(ground, Dataset.FindMap("GROUND"));
        Assert.Null(Dataset.FindMap("Elsewhere/GROUND"));

        AssertWarned("'Town/GROUND' is defined more than once");
    }

    [Fact]
    public void Reads_map_attributes_and_defaults()
    {
        var coast = Map("COAST");
        Assert.Equal(MapType.System, coast.Type);
        Assert.Equal(2, coast.Priority);
        AssertAt(-10, 122, coast.Centre!.Value);

        // No priority means the lowest; no centre is allowed.
        var noCentre = Map("NO_CENTRE");
        Assert.Equal(99, noCentre.Priority);
        Assert.Null(noCentre.Centre);

        // The British spelling of the attribute is accepted too.
        AssertAt(-10.25, 122, Map("Town/GROUND").Centre!.Value);

        Assert.Equal(MapType.System, Map("Town/UNKNOWN_TYPE").Type);
        AssertWarned("unknown type 'Mystery'");
    }

    [Fact]
    public void Reads_a_line_written_in_all_three_coordinate_precisions()
    {
        var line = Assert.Single(Map("COAST").Lines, l => l.Name == "FORMATS");

        Assert.Equal(LinePattern.Dashed, line.Pattern);
        Assert.Equal(1.5, line.Width);
        Assert.Equal(3, line.Points.Count);
        AssertAt(-10, 120, line.Points[0]);
        AssertAt(-10, 121, line.Points[1]);
        AssertAt(-10, 122, line.Points[2]);
    }

    [Fact]
    public void Reads_points_from_child_elements_by_name()
    {
        var line = Map("COAST").Lines[1];

        Assert.Null(line.Name);
        Assert.Equal(LinePattern.Solid, line.Pattern);
        Assert.Equal(1.0, line.Width);
        Assert.Equal(3, line.Points.Count);
        AssertAt(-10, 120, line.Points[0]);
        AssertAt(-10, 121, line.Points[1]);
        AssertAt(-10.5, 121.5, line.Points[2]);
    }

    [Fact]
    public void Expands_a_stretch_of_an_airway_in_the_direction_written()
    {
        var line = Assert.Single(Map("COAST").Lines, l => l.Name == "AIRWAY");

        // CHARL back to ALPHA along Z1 (through the TWN VOR, not the NDB), then on to DELTA.
        Assert.Equal([123.0, 122.0, 121.0, 120.0, 124.0], line.Points.Select(p => Math.Round(p.Longitude, 6)));
        Assert.All(line.Points, p => Assert.Equal(-10, p.Latitude, precision: 6));
    }

    [Fact]
    public void Skips_damaged_points_and_keeps_the_rest_of_the_line()
    {
        var line = Assert.Single(Map("COAST").Lines, l => l.Name == "DAMAGED");

        Assert.Equal(2, line.Points.Count);
        AssertWarned("unreadable coordinate '--100000.00+1210000.00'");
        AssertWarned("skipped 'NOWHERE'");
        Assert.DoesNotContain(Map("COAST").Lines, l => l.Name == "TOO_SHORT");
    }

    [Fact]
    public void Lines_inherit_the_pattern_set_on_their_map()
    {
        var line = Assert.Single(Map("Town/GROUND").Lines);
        Assert.Equal(LinePattern.Dotted, line.Pattern);
    }

    [Fact]
    public void Tells_navaids_with_the_same_name_apart_by_type()
    {
        var symbols = Assert.Single(Map("COAST").Symbols);

        Assert.Equal(SymbolType.HollowTriangle, symbols.Type);
        Assert.Equal(3, symbols.Points.Count);
        AssertAt(-10, 120, symbols.Points[0]);
        AssertAt(-10, 122, symbols.Points[1]);
        AssertAt(-10.5, 122, symbols.Points[2]);
        AssertWarned("unknown type 'NotASymbol'");
    }

    [Fact]
    public void Reads_labels_with_their_text_and_placement()
    {
        var labels = Map("COAST").Labels;
        Assert.Equal(2, labels.Count);

        Assert.False(labels[0].HasLeader);
        Assert.Equal(LabelOrientation.NW, labels[0].Orientation);
        Assert.Equal(["Alpha point", "BRAVO"], labels[0].Items.Select(i => i.Text));

        // A leader line is drawn unless the profile says otherwise.
        Assert.True(labels[1].HasLeader);
        Assert.Null(labels[1].Orientation);
    }

    [Fact]
    public void Resolves_points_given_as_a_bearing_and_distance()
    {
        var items = Map("COAST").Labels[1].Items.ToDictionary(i => i.Text, i => i.Position);

        // 10 NM due east of the VOR at 10S 122E.
        var east = items["EAST GATE"];
        Assert.Equal(10, new Coordinate(-10, 122).DistanceTo(east), precision: 3);
        Assert.True(east.Longitude > 122);
        Assert.Equal(-10, east.Latitude, precision: 2);

        // 60 NM due north is one degree of latitude.
        AssertAt(-9, 122, items["NORTH GATE"], precision: 2);
    }

    [Fact]
    public void Picks_the_nearest_of_several_points_with_one_name()
    {
        // COAST is centred near the first DUPE, so that one is used.
        var nearest = Map("COAST").Labels[1].Items.Single(i => i.Text == "NEAREST");
        AssertAt(-11, 122, nearest.Position);

        // With no centre to measure from, the first definition wins.
        AssertAt(-11, 122, Map("NO_CENTRE").Lines[0].Points[0]);
    }

    [Fact]
    public void Resolves_airports_by_their_code()
    {
        var field = Map("COAST").Labels[1].Items.Single(i => i.Text == "FIELD");
        AssertAt(-10.25, 122, field.Position);
    }

    [Fact]
    public void Reads_runways_and_infills()
    {
        var ground = Map("Town/GROUND");

        var runway = Assert.Single(ground.Runways);
        Assert.Equal("09/27", runway.Name);
        Assert.Equal(2, runway.Thresholds.Count);
        Assert.Equal(270.0, runway.Thresholds[0].CentrelineTrack);
        Assert.Equal(10, runway.Thresholds[0].CentrelineLength);
        Assert.Equal(1, runway.Thresholds[0].CentrelineTickInterval);
        Assert.Null(runway.Thresholds[1].CentrelineTrack);

        var infill = Assert.Single(ground.Infills);
        Assert.Equal("apron", infill.Name);
        Assert.Equal(4, infill.Points.Count);
    }

    [Fact]
    public void Chooses_map_colours_the_way_vatSys_does()
    {
        Assert.Equal("PrimaryMap", Dataset.ColourFor(Map("COAST"))!.Id);
        Assert.Equal("SecondaryMap", Dataset.ColourFor(Map("NO_CENTRE"))!.Id);

        // A custom colour name overrides the colour implied by the map type.
        Assert.Equal(new DatasetColour("Custom", "Hot", "Runway Crossing", 255, 0, 0), Dataset.ColourFor(Map("Town/GROUND")));
    }

    [Fact]
    public void Reads_boundaries_volumes_and_sectors()
    {
        Assert.Equal(5, Dataset.Boundaries.Single(b => b.Name == "TEST_CTA").Points.Count);
        Assert.Equal(5, Dataset.Boundaries.Single(b => b.Name == "TEST_CTR").Points.Count);

        var volume = Dataset.Volumes.Single(v => v.Name == "TST");
        Assert.Equal(8500, volume.LowerLimit);
        Assert.Equal(60000, volume.UpperLimit);
        Assert.Equal(["TEST_CTA"], volume.BoundaryNames);

        var centre = Dataset.Sectors.Single(s => s.Name == "TST");
        Assert.Equal("Testland Centre", centre.FullName);
        Assert.Equal("TL-TST_CTR", centre.Callsign);
        Assert.Equal("128.850", centre.Frequency);
        Assert.Equal(["TST"], centre.VolumeNames);
        Assert.Equal(["TWR", "GHOST"], centre.ResponsibleSectorNames);
        Assert.True(centre.DisplayInSectorsWindow);

        // "False" and "false" both mean false.
        var tower = Dataset.Sectors.Single(s => s.Name == "TWR");
        Assert.False(tower.DisplayInSectorsWindow);
        Assert.False(tower.DisplayInHandoffWindow);
    }

    [Fact]
    public void Reads_positions_inside_and_outside_groups()
    {
        Assert.Equal(2, Dataset.Positions.Count);

        var ground = Dataset.Positions.Single(p => p.Name == "YTST");
        Assert.Null(ground.Group);
        Assert.Equal(PositionType.ASMGCS, ground.Type);
        Assert.Equal("YTST", ground.AsmgcsAirport);
        Assert.Equal(2, ground.DefaultRange);
        Assert.Equal(-8, ground.MagneticVariation);
        Assert.Equal(-90, ground.Rotation);
        AssertAt(-10.25, 122, ground.DefaultCentre!.Value);

        var centre = Dataset.Positions.Single(p => p.Name == "Testland Centre");
        Assert.Equal("Enroute", centre.Group);
        Assert.Equal(PositionType.ASD, centre.Type);
        Assert.Equal(400, centre.DefaultRange);
        AssertAt(-10, 122, centre.DefaultCentre!.Value);
        Assert.Equal(["TST", "TWR"], centre.SectorNames);
        Assert.Equal(["COAST", "town/ground", "NOT_A_MAP"], centre.MapReferences);
    }

    [Fact]
    public void Reads_restricted_areas_including_nested_groups()
    {
        Assert.Equal(2, Dataset.RestrictedAreas.Count);

        var restricted = Dataset.RestrictedAreas.Single(a => a.Name == "R101 TESTVILLE");
        Assert.Equal("Restricted", restricted.Type);
        Assert.Equal(0, restricted.AltitudeFloor);
        Assert.Equal(3000, restricted.AltitudeCeiling);
        Assert.True(restricted.DaiwEnabled);
        Assert.Equal(LinePattern.Dotted, restricted.LinePattern);
        Assert.Equal(5, restricted.Points.Count);
        Assert.Equal(new AreaActivation(false, "2230", "1030"), Assert.Single(restricted.Activations));

        var danger = Dataset.RestrictedAreas.Single(a => a.Name == "D202 NESTED");
        Assert.True(Assert.Single(danger.Activations).H24);
    }

    [Fact]
    public void Reads_radars_and_skips_those_with_no_position()
    {
        var radar = Assert.Single(Dataset.Radars);
        Assert.Equal(new Radar("Testville TAR", "PRI", 108, 80, new Coordinate(-10.25, 122.0)), radar);
        AssertWarned("Radar 'No Position'");
    }

    [Fact]
    public void Reports_references_to_things_that_do_not_exist()
    {
        AssertWarned("uses boundary 'NO_SUCH_BOUNDARY'");
        AssertWarned("covers sector 'GHOST'");
        AssertWarned("uses map 'NOT_A_MAP'");
    }

    [Fact]
    public void A_folder_without_a_profile_is_refused()
    {
        var empty = Directory.CreateTempSubdirectory("vcmats-test-").FullName;
        try
        {
            Assert.False(VatSysProfileLoader.IsProfileDirectory(empty));
            Assert.Throws<DatasetLoadException>(() => VatSysProfileLoader.Load(empty));
            Assert.Throws<DatasetLoadException>(() => VatSysProfileLoader.Load(Path.Combine(empty, "missing")));
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
        }
    }

    [Fact]
    public void A_profile_with_only_its_identity_still_loads()
    {
        var folder = Directory.CreateTempSubdirectory("vcmats-test-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "profile.xml"), """<Profile Name="Bare" />""");
            File.WriteAllText(Path.Combine(folder, "Airspace.xml"), "<Airspace><not closed");

            Assert.True(VatSysProfileLoader.IsProfileDirectory(folder));
            var result = VatSysProfileLoader.Load(folder);

            Assert.Equal("Bare", result.Dataset.Info.Name);
            Assert.Empty(result.Dataset.Maps);
            Assert.Empty(result.Dataset.Airspace.Fixes);
            Assert.Contains(result.Diagnostics, d => d is { Severity: DiagnosticSeverity.Error, File: "Airspace.xml" });
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Finds_profiles_under_a_search_root()
    {
        var root = Path.GetDirectoryName(FixturePath)!;

        var found = VatSysProfileLocator.FindProfiles([root, Path.Combine(root, "does-not-exist")]);

        Assert.Equal([FixturePath], found);
    }
}
