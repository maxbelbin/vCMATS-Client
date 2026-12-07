using Avalonia;
using Avalonia.Media;
using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Controls;

public sealed partial class MapCanvas
{
    public static readonly StyledProperty<bool> IsMeasuringProperty =
        AvaloniaProperty.Register<MapCanvas, bool>(nameof(IsMeasuring));

    public static readonly StyledProperty<Position?> RadarPositionProperty =
        AvaloniaProperty.Register<MapCanvas, Position?>(nameof(RadarPosition));

    private static readonly IBrush MeasureInk = new SolidColorBrush(Color.FromRgb(224, 238, 255)).ToImmutable();
    private static readonly IBrush MeasureBackdrop = new SolidColorBrush(Color.FromRgb(29, 44, 63)).ToImmutable();
    private static readonly Pen MeasureLine = new(MeasureInk, 1.5);
    private static readonly Pen MeasureOutline = new(MeasureBackdrop, 3.5);

    private MeasurementPoint? _measureStart;
    private MeasurementPoint? _measureEnd;
    private Point? _measurePointer;

    public bool IsMeasuring
    {
        get => GetValue(IsMeasuringProperty);
        set => SetValue(IsMeasuringProperty, value);
    }

    public Position? RadarPosition
    {
        get => GetValue(RadarPositionProperty);
        set => SetValue(RadarPositionProperty, value);
    }

    private void AddMeasurementPoint(Point pointer)
    {
        var track = TrackAt(pointer)?.Track;
        var point = track is null
            ? new MeasurementPoint(CoordinateAt(pointer, Scale), null)
            : new MeasurementPoint(track.Position, track.Callsign);

        if (_measureStart is null || _measureEnd is not null)
        {
            _measureStart = point;
            _measureEnd = null;
        }
        else
        {
            _measureEnd = point;
        }

        _measurePointer = null;
        _traffic.InvalidateVisual();
    }

    private void UpdateMeasurementPointer(Point? pointer)
    {
        if (!IsMeasuring || _measureStart is null || _measureEnd is not null) return;
        _measurePointer = pointer;
        _traffic.InvalidateVisual();
    }

    private void ClearMeasurement()
    {
        _measureStart = _measureEnd = null;
        _measurePointer = null;
        _traffic.InvalidateVisual();
    }

    private void CheckMeasurementAnchors()
    {
        if ((_measureStart is { } start && Resolve(start) is null)
            || (_measureEnd is { } end && Resolve(end) is null))
        {
            ClearMeasurement();
        }
    }

    private Coordinate? Resolve(MeasurementPoint point) => point.Callsign is null
        ? point.Coordinate
        : Tracks?.FirstOrDefault(t => t.Track.Callsign.Equals(point.Callsign, StringComparison.OrdinalIgnoreCase))
            ?.Track.Position;

    private Coordinate CoordinateAt(Point pointer, double scale) => Projection.ToCoordinate(new Point(
        _centre.X + (pointer.X - Bounds.Width / 2) / scale,
        _centre.Y + (pointer.Y - Bounds.Height / 2) / scale));

    private void DrawMeasurement(DrawingContext context, double scale, Rect view)
    {
        if (!IsMeasuring) return;

        var hint = _measureStart is null ? "Select start point"
            : _measureEnd is null ? "Select end point" : "Click to start a new line";
        DrawMeasurementText(context, new Point(9, 9), hint + "  ·  Esc to close");

        if (_measureStart is not { } start || Resolve(start) is not { } from) return;
        var a = ToScreen(from, scale);
        context.DrawEllipse(MeasureBackdrop, MeasureLine, a, 3, 3);

        var destination = _measureEnd is { } end ? Resolve(end)
            : _measurePointer is { } pointer ? CoordinateAt(pointer, scale) : (Coordinate?)null;
        if (destination is not { } to) return;

        var b = ToScreen(to, scale);
        var wrapWidth = 360 * scale;
        b = new Point(b.X + Math.Round((a.X - b.X) / wrapWidth) * wrapWidth, b.Y);
        context.DrawLine(MeasureOutline, a, b);
        context.DrawLine(MeasureLine, a, b);
        context.DrawEllipse(MeasureBackdrop, MeasureLine, b, 3, 3);

        if (!view.Contains(a) && !view.Contains(b)) return;
        var labelAt = view.Contains(b) ? b : a;
        DrawMeasurementText(context, labelAt + new Point(8, -20), MeasurementLabel(from, to));
    }

    private string MeasurementLabel(Coordinate from, Coordinate to)
    {
        var distance = from.DistanceTo(to);
        var range = RadarPosition?.Type == PositionType.ASMGCS
            ? FormattableString.Invariant($"{distance * 1852:0} m")
            : FormattableString.Invariant($"{distance:0.0} NM");
        if (from.InitialBearingTo(to) is not { } bearing) return range;

        var variation = RadarPosition?.MagneticVariation;
        var angle = (Math.Round(bearing - (variation ?? 0)) % 360 + 360) % 360;
        var reference = variation.HasValue ? 'M' : 'T';
        return FormattableString.Invariant($"{angle:000}°{reference}  {range}");
    }

    private void DrawMeasurementText(DrawingContext context, Point at, string value)
    {
        var label = Text(value, MeasureInk);
        var x = Math.Clamp(at.X, 5, Math.Max(5, Bounds.Width - label.Width - 5));
        var y = Math.Clamp(at.Y, 4, Math.Max(4, Bounds.Height - label.Height - 4));
        var box = new Rect(x, y, label.Width, label.Height);
        context.FillRectangle(MeasureBackdrop, box.Inflate(new Thickness(4, 2)));
        context.DrawText(label, box.TopLeft);
    }

    private sealed record MeasurementPoint(Coordinate Coordinate, string? Callsign);
}
