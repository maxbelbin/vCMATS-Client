using Avalonia;
using Avalonia.Media;

namespace vCMATS.Client.Controls;

public sealed partial class MapCanvas
{
    private static void DrawClippedLine(DrawingContext context, Pen pen, LineVertex[] vertices, Rect viewport)
    {
        var dash = pen.DashStyle!;
        var dashes = dash.Dashes!;
        var cycle = dashes.Sum();
        if (dashes.Count % 2 != 0) cycle *= 2;

        var points = new List<Point>();
        double startDistance = 0;
        for (var i = 1; i < vertices.Length; i++)
        {
            var from = vertices[i - 1];
            var to = vertices[i];
            var direction = to.Position - from.Position;
            double enter = 0, exit = 1;
            if (ClipAxis(from.Position.X, direction.X, viewport.Left, viewport.Right, ref enter, ref exit)
                && ClipAxis(from.Position.Y, direction.Y, viewport.Top, viewport.Bottom, ref enter, ref exit))
            {
                if (points.Count == 0)
                {
                    points.Add(from.Position + direction * enter);
                    startDistance = from.Distance + (to.Distance - from.Distance) * enter;
                }

                points.Add(from.Position + direction * exit);
                if (exit == 1 && i < vertices.Length - 1) continue;
            }

            if (points.Count == 0) continue;

            var geometry = new StreamGeometry();
            using (var sink = geometry.Open())
            {
                AddFigure(sink, points, closed: false);
            }

            // Offsets are measured in stroke widths. Advance through the full
            // original path so the dashes don't move as the viewport clips it.
            var offset = (dash.Offset + startDistance / pen.Thickness) % cycle;
            var clippedPen = new Pen(pen.Brush, pen.Thickness, new DashStyle(dashes, offset));
            context.DrawGeometry(null, clippedPen, geometry);
            points.Clear();
        }
    }

    // Limit the visible part of a segment along one axis. Intersecting the
    // limits from both axes clips the segment to the rectangle.
    private static bool ClipAxis(double start, double direction, double min, double max, ref double enter, ref double exit)
    {
        if (direction == 0) return start >= min && start <= max;

        var first = (min - start) / direction;
        var last = (max - start) / direction;
        enter = Math.Max(enter, Math.Min(first, last));
        exit = Math.Min(exit, Math.Max(first, last));
        return enter <= exit;
    }
}
