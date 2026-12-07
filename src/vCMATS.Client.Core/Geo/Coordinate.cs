namespace vCMATS.Client.Core.Geo;

/// <summary>A position on the earth in decimal degrees. North and east are positive.</summary>
public readonly record struct Coordinate(double Latitude, double Longitude)
{
    private const double EarthRadiusNauticalMiles = 3440.065;

    /// <summary>Great-circle distance to another position, in nautical miles.</summary>
    public double DistanceTo(Coordinate other) => AngularDistanceTo(other) * EarthRadiusNauticalMiles;

    /// <summary>Initial great-circle bearing in degrees true, or null when the direction is undefined.</summary>
    public double? InitialBearingTo(Coordinate other)
    {
        var lat1 = double.DegreesToRadians(Latitude);
        var lat2 = double.DegreesToRadians(other.Latitude);
        var longitudeDifference = double.DegreesToRadians(other.Longitude - Longitude);
        var east = Math.Sin(longitudeDifference) * Math.Cos(lat2);
        var north = Math.Cos(lat1) * Math.Sin(lat2) - Math.Sin(lat1) * Math.Cos(lat2) * Math.Cos(longitudeDifference);
        if (Math.Abs(east) < 1e-12 && Math.Abs(north) < 1e-12) return null;

        return (double.RadiansToDegrees(Math.Atan2(east, north)) + 360) % 360;
    }

    /// <summary>The position reached by travelling a distance along a true bearing.</summary>
    /// <param name="bearing">Degrees true.</param>
    /// <param name="distance">Nautical miles.</param>
    public Coordinate Offset(double bearing, double distance)
    {
        var lat1 = double.DegreesToRadians(Latitude);
        var lon1 = double.DegreesToRadians(Longitude);
        var track = double.DegreesToRadians(bearing);
        var angle = distance / EarthRadiusNauticalMiles;

        var lat2 = Math.Asin(Math.Sin(lat1) * Math.Cos(angle) + Math.Cos(lat1) * Math.Sin(angle) * Math.Cos(track));
        var lon2 = lon1 + Math.Atan2(
            Math.Sin(track) * Math.Sin(angle) * Math.Cos(lat1),
            Math.Cos(angle) - Math.Sin(lat1) * Math.Sin(lat2));

        return new Coordinate(double.RadiansToDegrees(lat2), NormaliseLongitude(double.RadiansToDegrees(lon2)));
    }

    /// <summary>The position a fraction of the way along the great circle to another position.</summary>
    /// <param name="fraction">0 is this position, 1 is <paramref name="other"/>.</param>
    public Coordinate Intermediate(Coordinate other, double fraction)
    {
        if (fraction <= 0) return this;
        if (fraction >= 1) return other;

        var angle = AngularDistanceTo(other);
        if (angle < 1e-12) return this;

        var lat1 = double.DegreesToRadians(Latitude);
        var lon1 = double.DegreesToRadians(Longitude);
        var lat2 = double.DegreesToRadians(other.Latitude);
        var lon2 = double.DegreesToRadians(other.Longitude);

        var a = Math.Sin((1 - fraction) * angle) / Math.Sin(angle);
        var b = Math.Sin(fraction * angle) / Math.Sin(angle);
        var x = a * Math.Cos(lat1) * Math.Cos(lon1) + b * Math.Cos(lat2) * Math.Cos(lon2);
        var y = a * Math.Cos(lat1) * Math.Sin(lon1) + b * Math.Cos(lat2) * Math.Sin(lon2);
        var z = a * Math.Sin(lat1) + b * Math.Sin(lat2);

        return new Coordinate(
            double.RadiansToDegrees(Math.Atan2(z, Math.Sqrt(x * x + y * y))),
            double.RadiansToDegrees(Math.Atan2(y, x)));
    }

    private double AngularDistanceTo(Coordinate other)
    {
        var lat1 = double.DegreesToRadians(Latitude);
        var lat2 = double.DegreesToRadians(other.Latitude);
        var dLat = lat2 - lat1;
        var dLon = double.DegreesToRadians(other.Longitude - Longitude);

        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    private static double NormaliseLongitude(double longitude) => ((longitude % 360) + 540) % 360 - 180;
}
