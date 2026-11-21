namespace vCMATS.Client.Core.Geo;

public static class GreatCircle
{
    /// <summary>
    /// Adds points along any long leg of a line so that it follows the great
    /// circle when drawn, instead of a straight line across the projection.
    /// Datasets define long boundaries by their corners only and rely on this.
    /// </summary>
    /// <param name="spacing">Distance between added points, in nautical miles.</param>
    public static List<Coordinate> Densify(IReadOnlyList<Coordinate> points, double spacing = 100)
    {
        var result = new List<Coordinate>(points.Count);
        for (var i = 0; i < points.Count; i++)
        {
            if (i > 0)
            {
                var from = points[i - 1];
                var distance = from.DistanceTo(points[i]);
                if (distance > spacing * 1.5)
                {
                    var steps = (int)Math.Round(distance / spacing);
                    for (var step = 1; step < steps; step++)
                    {
                        result.Add(from.Intermediate(points[i], step * spacing / distance));
                    }
                }
            }

            result.Add(points[i]);
        }

        return result;
    }
}
