using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Tests.Geo;

public class CoordinateTests
{
    [Fact]
    public void One_degree_of_latitude_is_sixty_nautical_miles()
    {
        Assert.Equal(60, new Coordinate(-10, 122).DistanceTo(new Coordinate(-11, 122)), precision: 1);
    }

    [Fact]
    public void Offset_moves_the_stated_distance_on_the_stated_bearing()
    {
        var origin = new Coordinate(-33.95, 151.18);

        var north = origin.Offset(bearing: 0, distance: 60);
        Assert.Equal(-32.95, north.Latitude, precision: 2);
        Assert.Equal(151.18, north.Longitude, precision: 6);

        var west = origin.Offset(bearing: 270, distance: 25);
        Assert.Equal(25, origin.DistanceTo(west), precision: 6);
        Assert.True(west.Longitude < origin.Longitude);
    }

    [Fact]
    public void Offset_wraps_across_the_antimeridian()
    {
        var east = new Coordinate(0, 179.5).Offset(bearing: 90, distance: 60);
        Assert.Equal(-179.5, east.Longitude, precision: 2);
    }

    [Fact]
    public void Initial_bearing_recovers_the_offset_direction_across_the_antimeridian()
    {
        var origin = new Coordinate(-10, 179);
        var destination = origin.Offset(bearing: 72, distance: 300);

        Assert.True(destination.Longitude < -175);
        Assert.Equal(72, origin.InitialBearingTo(destination)!.Value, precision: 6);
        Assert.Equal(252, new Coordinate(0, 0).InitialBearingTo(
            new Coordinate(0, 0).Offset(252, 60))!.Value, precision: 6);
        Assert.Null(origin.InitialBearingTo(origin));
    }

    [Fact]
    public void Intermediate_points_lie_on_the_great_circle()
    {
        var from = new Coordinate(-33.95, 151.18);
        var to = new Coordinate(-31.94, 115.97);

        var middle = from.Intermediate(to, 0.5);

        Assert.Equal(from.DistanceTo(to) / 2, from.DistanceTo(middle), precision: 6);
        Assert.Equal(from.DistanceTo(to) / 2, middle.DistanceTo(to), precision: 6);

        // Further south than either end: the great circle bows towards the pole.
        Assert.True(middle.Latitude < from.Latitude);
        Assert.Equal(from, from.Intermediate(to, 0));
    }

    [Fact]
    public void Densify_adds_points_only_to_long_legs()
    {
        var a = new Coordinate(-10, 120);
        var b = new Coordinate(-10, 121);
        var c = new Coordinate(-10, 131);

        var result = GreatCircle.Densify([a, b, c]);

        // The first leg is about 59 NM and is left alone; the second is about
        // 590 NM and gets a point roughly every 100 NM.
        Assert.Equal(a, result[0]);
        Assert.Equal(b, result[1]);
        Assert.Equal(c, result[^1]);
        Assert.Equal(8, result.Count);
        Assert.All(result.Zip(result.Skip(1)), pair => Assert.True(pair.First.DistanceTo(pair.Second) < 150));
    }

    [Fact]
    public void Densify_handles_empty_and_single_point_lines()
    {
        Assert.Empty(GreatCircle.Densify([]));
        Assert.Single(GreatCircle.Densify([new Coordinate(1, 2)]));
    }
}
