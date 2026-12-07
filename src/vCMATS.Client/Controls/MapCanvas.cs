using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Controls;

/// <summary>
/// Draws dataset maps and traffic on a pannable, zoomable Mercator view.
/// </summary>
public sealed partial class MapCanvas : Grid
{
    public static readonly StyledProperty<Dataset?> DatasetProperty =
        AvaloniaProperty.Register<MapCanvas, Dataset?>(nameof(Dataset));

    public static readonly StyledProperty<IReadOnlyList<MapDefinition>?> VisibleMapsProperty =
        AvaloniaProperty.Register<MapCanvas, IReadOnlyList<MapDefinition>?>(nameof(VisibleMaps));

    private const double MinRange = 0.25;
    private const double MaxRange = 6000;
    private const double SymbolSize = 4;
    private const double LabelSize = 11;
    private const int MaxLabelsPerFrame = 2500;

    private static readonly IBrush FallbackBackground = new SolidColorBrush(Color.FromRgb(127, 127, 127));
    private static readonly IBrush FallbackMapBrush = new SolidColorBrush(Color.FromRgb(90, 90, 90));
    private static readonly Typeface LabelTypeface = new(FontFamily.Default);

    private readonly Dictionary<MapDefinition, MapGeometry> _geometry = [];
    private readonly Dictionary<(string Text, IBrush Brush, double Size), FormattedText> _text = [];
    private readonly BackgroundLayer _background;
    private readonly TrafficLayer _traffic;
    private readonly BitmapCache _backgroundCache = new() { SnapsToDevicePixels = true };
    private readonly DispatcherTimer _viewSettled = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private StreamGeometry? _triangleSymbol;

    // The view: the world position at the middle of the control, and how many
    // nautical miles its width spans.
    private Point _centre = Projection.ToWorld(new Coordinate(-25, 134));
    private double _range = 2600;
    private Point? _dragFrom;
    private Point? _pressedAt;

    static MapCanvas()
    {
        ClipToBoundsProperty.OverrideDefaultValue<MapCanvas>(true);
    }

    public MapCanvas()
    {
        _background = new BackgroundLayer(this)
        {
            CacheMode = _backgroundCache,
            IsHitTestVisible = false,
        };
        _traffic = new TrafficLayer(this) { IsHitTestVisible = false };
        _viewSettled.Tick += (_, _) => RestoreBackgroundCache();
        Background = Brushes.Transparent;
        Children.Add(_background);
        Children.Add(_traffic);
    }

    public Dataset? Dataset
    {
        get => GetValue(DatasetProperty);
        set => SetValue(DatasetProperty, value);
    }

    public IReadOnlyList<MapDefinition>? VisibleMaps
    {
        get => GetValue(VisibleMapsProperty);
        set => SetValue(VisibleMapsProperty, value);
    }

    /// <summary>Width of the view in nautical miles.</summary>
    public double Range => _range;

    /// <summary>Position at the middle of the view.</summary>
    public Coordinate Centre => Projection.ToCoordinate(_centre);

    /// <summary>Moves the view to a position and range, as when a controller opens a position.</summary>
    public void ShowView(Coordinate centre, double range)
    {
        _centre = Projection.ToWorld(centre);
        _range = Math.Clamp(range, MinRange, MaxRange);
        InvalidateView();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == DatasetProperty)
        {
            _geometry.Clear();
            _text.Clear();
            InvalidateView();
        }
        else if (change.Property == VisibleMapsProperty)
        {
            _background.InvalidateVisual();
        }
        else if (change.Property == TracksProperty || change.Property == VectorMinutesProperty
            || change.Property == HistoryDotsProperty || change.Property == SelectedCallsignProperty)
        {
            if (change.Property == TracksProperty) CheckMeasurementAnchors();
            _traffic.InvalidateVisual();
        }
        else if (change.Property == IsMeasuringProperty || change.Property == RadarPositionProperty)
        {
            ClearMeasurement();
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        InvalidateView();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        RestoreBackgroundCache();
        base.OnDetachedFromVisualTree(e);
    }

    private void InvalidateView()
    {
        if (this.IsAttachedToVisualTree())
        {
            // Rebuilding a bitmap on every pan or zoom frame adds a full render pass.
            _background.CacheMode = null;
            _viewSettled.Stop();
            _viewSettled.Start();
        }

        _background.InvalidateVisual();
        _traffic.InvalidateVisual();
    }

    private void RestoreBackgroundCache()
    {
        _viewSettled.Stop();
        _background.CacheMode = _backgroundCache;
    }

    /// <summary>Pixels per world unit (a degree of longitude) at the current view.</summary>
    private double Scale
    {
        get
        {
            var width = Math.Max(Bounds.Width, 1);
            var cosLatitude = Math.Cos(double.DegreesToRadians(Centre.Latitude));
            return width * 60 * Math.Max(cosLatitude, 0.01) / _range;
        }
    }

    private Point ToScreen(Coordinate coordinate, double scale)
    {
        var world = Projection.ToWorld(coordinate);
        return new Point(
            (world.X + WholeTurnsTowardsCentre(world.X) - _centre.X) * scale + Bounds.Width / 2,
            (world.Y - _centre.Y) * scale + Bounds.Height / 2);
    }

    /// <summary>
    /// How far to shift a longitude, in whole turns, so that it is drawn on
    /// the side of the 180° meridian nearest the middle of the view.
    /// </summary>
    private double WholeTurnsTowardsCentre(double longitude) =>
        Math.Round((_centre.X - longitude) / 360) * 360;

    private void DrawMaps(DrawingContext context)
    {
        var dataset = Dataset;
        var view = new Rect(Bounds.Size);
        context.FillRectangle(BrushFor(dataset?.FindColour("ASDBackground")) ?? FallbackBackground, view);

        if (dataset is null || VisibleMaps is not { } maps) return;

        var scale = Scale;
        var labelBudget = MaxLabelsPerFrame;
        var visible = view.Inflate(40);
        var worldWidth = view.Width / scale;
        var worldHeight = view.Height / scale;

        foreach (var map in dataset.InDrawOrder(maps))
        {
            var brush = BrushFor(dataset.ColourFor(map)) ?? FallbackMapBrush;
            var geometry = GetGeometry(map);

            // Shapes are stored relative to the map's own origin and placed
            // with a transform, so panning and zooming never rebuild them.
            var originX = geometry.Origin.X + WholeTurnsTowardsCentre(geometry.Origin.X);
            var offsetX = originX - _centre.X;
            var offsetY = geometry.Origin.Y - _centre.Y;
            var localView = new Rect(-offsetX - worldWidth / 2, -offsetY - worldHeight / 2, worldWidth, worldHeight);
            var transform = Matrix.CreateTranslation(offsetX, offsetY)
                          * Matrix.CreateScale(scale, scale)
                          * Matrix.CreateTranslation(view.Width / 2, view.Height / 2);

            using (context.PushTransform(transform))
            {
                if (geometry.Infill is not null) context.DrawGeometry(brush, null, geometry.Infill);

                foreach (var group in geometry.Lines)
                {
                    if (group.Width <= 0) continue;

                    // Dividing by the scale keeps strokes a constant width on screen.
                    var pen = new Pen(brush, group.Width / scale, group.DashStyle);
                    // Include the stroke and its joins when testing the path bounds.
                    var strokeView = localView.Inflate(pen.Thickness * pen.MiterLimit + 1 / scale);
                    foreach (var path in group.Paths)
                    {
                        if (!strokeView.Intersects(path.Bounds)) continue;

                        if (path.Vertices is { } vertices && !strokeView.Contains(path.Bounds))
                        {
                            DrawClippedLine(context, pen, vertices, strokeView);
                        }
                        else
                        {
                            context.DrawGeometry(null, pen, path.Geometry);
                        }
                    }
                }
            }

            DrawRunways(context, map, brush, scale);
            DrawSymbols(context, map, brush, scale, visible);
            DrawLabels(context, map, brush, scale, visible, ref labelBudget);
        }
    }

    private sealed class BackgroundLayer(MapCanvas owner) : Control
    {
        public override void Render(DrawingContext context) => owner.DrawMaps(context);
    }

    private void DrawRunways(DrawingContext context, MapDefinition map, IBrush brush, double scale)
    {
        if (map.Runways.Count == 0) return;

        var runwayPen = new Pen(brush, 2);
        var centrelinePen = new Pen(brush, 1, DashStyle.Dash);
        foreach (var runway in map.Runways)
        {
            if (runway.Thresholds.Count == 2)
            {
                context.DrawLine(
                    runwayPen,
                    ToScreen(runway.Thresholds[0].Position, scale),
                    ToScreen(runway.Thresholds[1].Position, scale));
            }

            foreach (var threshold in runway.Thresholds)
            {
                if (threshold is { CentrelineTrack: { } track, CentrelineLength: > 0 and var length })
                {
                    context.DrawLine(
                        centrelinePen,
                        ToScreen(threshold.Position, scale),
                        ToScreen(threshold.Position.Offset(track, length), scale));
                }
            }
        }
    }

    private void DrawSymbols(DrawingContext context, MapDefinition map, IBrush brush, double scale, Rect visible)
    {
        if (map.Symbols.Count == 0) return;

        var outline = new Pen(brush, 1);
        foreach (var symbols in map.Symbols)
        {
            foreach (var point in symbols.Points)
            {
                var at = ToScreen(point, scale);
                if (visible.Contains(at)) DrawSymbol(context, symbols.Type, at, brush, outline);
            }
        }
    }

    private void DrawSymbol(DrawingContext context, SymbolType type, Point at, IBrush brush, Pen outline)
    {
        const double s = SymbolSize;
        switch (type)
        {
            case SymbolType.SolidSquare:
                context.FillRectangle(brush, new Rect(at.X - s, at.Y - s, s * 2, s * 2));
                break;

            case SymbolType.HollowSquare:
                context.DrawRectangle(null, outline, new Rect(at.X - s, at.Y - s, s * 2, s * 2));
                break;

            case SymbolType.SolidTriangle or SymbolType.SolidTriangleWithBorder:
            case SymbolType.HollowTriangle or SymbolType.HollowTriangleWithBorder:
            {
                var solid = type is SymbolType.SolidTriangle or SymbolType.SolidTriangleWithBorder;
                var triangle = _triangleSymbol ??= CreateTriangleSymbol();
                using (context.PushTransform(Matrix.CreateTranslation(at.X, at.Y)))
                {
                    context.DrawGeometry(solid ? brush : null, outline, triangle);
                }

                break;
            }

            case SymbolType.Reticle or SymbolType.MalteseCross:
                context.DrawLine(outline, new Point(at.X - s, at.Y), new Point(at.X + s, at.Y));
                context.DrawLine(outline, new Point(at.X, at.Y - s), new Point(at.X, at.Y + s));
                break;

            case SymbolType.SolidStar:
                context.DrawEllipse(brush, null, at, s, s);
                break;

            // Stars, hexagons and the patterned circles are drawn as plain
            // circles until the symbol set is finished.
            default:
                context.DrawEllipse(null, outline, at, s, s);
                break;
        }
    }

    private static StreamGeometry CreateTriangleSymbol()
    {
        var triangle = new StreamGeometry();
        using var sink = triangle.Open();
        sink.BeginFigure(new Point(0, -SymbolSize), isFilled: true);
        sink.LineTo(new Point(SymbolSize, SymbolSize));
        sink.LineTo(new Point(-SymbolSize, SymbolSize));
        sink.EndFigure(isClosed: true);
        return triangle;
    }

    private void DrawLabels(
        DrawingContext context, MapDefinition map, IBrush brush, double scale, Rect visible, ref int budget)
    {
        foreach (var labels in map.Labels)
        {
            var orientation = labels.Orientation ?? LabelOrientation.NE;
            foreach (var label in labels.Items)
            {
                if (budget <= 0) return;

                var at = ToScreen(label.Position, scale);
                if (!visible.Contains(at)) continue;

                budget--;
                var text = Text(label.Text, brush);
                context.DrawText(text, PlaceLabel(at, text, orientation));
            }
        }
    }

    /// <summary>Puts a label on the stated side of its point. Westerly sides right-align; southerly sides hang below.</summary>
    private static Point PlaceLabel(Point at, FormattedText text, LabelOrientation orientation)
    {
        const double gap = 6;
        var x = orientation switch
        {
            LabelOrientation.NW or LabelOrientation.W or LabelOrientation.SW => at.X - gap - text.Width,
            LabelOrientation.N or LabelOrientation.S => at.X - text.Width / 2,
            _ => at.X + gap,
        };
        var y = orientation switch
        {
            LabelOrientation.SE or LabelOrientation.S or LabelOrientation.SW => at.Y + gap,
            LabelOrientation.E or LabelOrientation.W => at.Y - text.Height / 2,
            _ => at.Y - gap - text.Height,
        };
        return new Point(x, y);
    }

    private FormattedText Text(string value, IBrush brush, double size = LabelSize)
    {
        if (!_text.TryGetValue((value, brush, size), out var text))
        {
            text = new FormattedText(
                value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelTypeface, size, brush);
            if (_text.Count > 60000) _text.Clear();
            _text[(value, brush, size)] = text;
        }

        return text;
    }

    private readonly Dictionary<DatasetColour, IBrush> _brushes = [];

    private IBrush? BrushFor(DatasetColour? colour)
    {
        if (colour is null) return null;
        if (!_brushes.TryGetValue(colour, out var brush))
        {
            _brushes[colour] = brush = new SolidColorBrush(Color.FromRgb(colour.R, colour.G, colour.B)).ToImmutable();
        }

        return brush;
    }

    private static IDashStyle? DashFor(LinePattern pattern) => pattern switch
    {
        LinePattern.Dashed => DashStyle.Dash,
        LinePattern.Dotted => DashStyle.Dot,
        LinePattern.Broken => new DashStyle([8, 4], 0),
        LinePattern.Hash => new DashStyle([1, 4], 0),
        _ => null,
    };

    private MapGeometry GetGeometry(MapDefinition map)
    {
        if (!_geometry.TryGetValue(map, out var geometry))
        {
            _geometry[map] = geometry = MapGeometry.Build(map);
        }

        return geometry;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragFrom = _pressedAt = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragFrom is not { } from)
        {
            var pointer = e.GetPosition(this);
            UpdateHover(pointer);
            UpdateMeasurementPointer(pointer);
            return;
        }

        var to = e.GetPosition(this);
        var scale = Scale;
        _centre = new Point(_centre.X - (to.X - from.X) / scale, _centre.Y - (to.Y - from.Y) / scale);
        _dragFrom = to;
        InvalidateView();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var releasedAt = e.GetPosition(this);
        var pressedAt = _pressedAt;
        _dragFrom = _pressedAt = null;
        e.Pointer.Capture(null);

        // A press and release in one spot is a click; anything more was a drag of the map.
        if (pressedAt is { } start
            && Math.Abs(releasedAt.X - start.X) < 4
            && Math.Abs(releasedAt.Y - start.Y) < 4)
        {
            if (IsMeasuring)
            {
                if (e.InitialPressMouseButton == MouseButton.Left) AddMeasurementPoint(releasedAt);
            }
            else if (TrackAt(releasedAt) is { } track)
            {
                TrackClicked?.Invoke(track, releasedAt);
            }
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        UpdateHover(new Point(-1, -1));
        UpdateMeasurementPointer(null);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        // Zoom about the pointer: the place under it stays under it.
        var pointer = e.GetPosition(this);
        var offset = new Point(pointer.X - Bounds.Width / 2, pointer.Y - Bounds.Height / 2);
        var before = Scale;
        var anchor = new Point(_centre.X + offset.X / before, _centre.Y + offset.Y / before);

        _range = Math.Clamp(_range * Math.Pow(0.85, e.Delta.Y), MinRange, MaxRange);

        var after = Scale;
        _centre = new Point(anchor.X - offset.X / after, anchor.Y - offset.Y / after);
        InvalidateView();
        e.Handled = true;
    }

    /// <summary>Web Mercator in degrees: X is longitude, Y grows southwards so it matches the screen.</summary>
    private static class Projection
    {
        private const double MaxLatitude = 85;

        public static Point ToWorld(Coordinate coordinate)
        {
            var latitude = double.DegreesToRadians(Math.Clamp(coordinate.Latitude, -MaxLatitude, MaxLatitude));
            return new Point(
                coordinate.Longitude,
                -double.RadiansToDegrees(Math.Log(Math.Tan(Math.PI / 4 + latitude / 2))));
        }

        public static Coordinate ToCoordinate(Point world) => new(
            double.RadiansToDegrees(2 * Math.Atan(Math.Exp(double.DegreesToRadians(-world.Y))) - Math.PI / 2),
            world.X);
    }

    /// <summary>A map's lines and fills, projected once and kept.</summary>
    private sealed record MapGeometry(Point Origin, IReadOnlyList<LineGroup> Lines, Geometry? Infill)
    {
        public static MapGeometry Build(MapDefinition map)
        {
            // Coordinates are stored relative to the map's first point.
            // Rendering works in single precision, and absolute degrees do
            // not leave enough digits for airport-scale detail.
            var first = map.Lines.SelectMany(l => l.Points)
                .Concat(map.Infills.SelectMany(i => i.Points))
                .Cast<Coordinate?>()
                .FirstOrDefault();
            var origin = first is { } point ? Projection.ToWorld(point) : default;

            var groups = new List<LineGroup>();
            foreach (var group in map.Lines
                         .Where(l => l.Pattern != LinePattern.None)
                         .GroupBy(l => (l.Pattern, l.Width)))
            {
                // Keep solid lines batched. Track patterned lines individually
                // so their off-screen portions don't generate strokes and gaps.
                var dashStyle = DashFor(group.Key.Pattern);
                var paths = dashStyle is null
                    ? [BuildSolidPath(group, origin)]
                    : group.Where(line => line.Points.Count >= 2)
                        .Select(line => BuildPatternedPath(line, origin)).ToArray();
                groups.Add(new LineGroup(group.Key.Width, dashStyle, paths));
            }

            StreamGeometry? infill = null;
            if (map.Infills.Count > 0)
            {
                infill = new StreamGeometry();
                using var sink = infill.Open();
                foreach (var area in map.Infills) AddFigure(sink, ProjectFigure(area.Points, origin), closed: true);
            }

            return new MapGeometry(origin, groups, infill);
        }

        private static LinePath BuildSolidPath(IEnumerable<MapLine> lines, Point origin)
        {
            var geometry = new StreamGeometry();
            using (var sink = geometry.Open())
            {
                foreach (var line in lines) AddFigure(sink, ProjectFigure(line.Points, origin), closed: false);
            }

            return new LinePath(geometry.Bounds, geometry, null);
        }

        private static LinePath BuildPatternedPath(MapLine line, Point origin)
        {
            var points = ProjectFigure(line.Points, origin);
            var vertices = new LineVertex[points.Length];
            vertices[0] = new LineVertex(points[0], 0);
            for (var i = 1; i < points.Length; i++)
            {
                var leg = points[i] - points[i - 1];
                var distance = vertices[i - 1].Distance + double.Hypot(leg.X, leg.Y);
                vertices[i] = new LineVertex(points[i], distance);
            }

            var geometry = new StreamGeometry();
            using (var sink = geometry.Open())
            {
                AddFigure(sink, points, closed: false);
            }

            return new LinePath(geometry.Bounds, geometry, vertices);
        }

        private static Point[] ProjectFigure(IReadOnlyList<Coordinate> points, Point origin)
        {
            // A leg that crosses the 180° meridian jumps from +180 to -180.
            // Carrying the longitude on past 180 keeps the line in one piece
            // instead of drawing it the long way round the world.
            var dense = GreatCircle.Densify(points);
            var projected = new Point[dense.Count];
            double nearX = 0;
            for (var i = 0; i < dense.Count; i++)
            {
                var world = Projection.ToWorld(dense[i]);
                var x = world.X - origin.X;
                x += Math.Round((nearX - x) / 360) * 360;
                projected[i] = new Point(x, world.Y - origin.Y);
                nearX = x;
            }

            return projected;
        }
    }

    private static void AddFigure(StreamGeometryContext sink, IReadOnlyList<Point> points, bool closed)
    {
        if (points.Count < 2) return;

        sink.BeginFigure(points[0], isFilled: closed);
        for (var i = 1; i < points.Count; i++) sink.LineTo(points[i]);
        sink.EndFigure(isClosed: closed);
    }

    private sealed record LineGroup(double Width, IDashStyle? DashStyle, IReadOnlyList<LinePath> Paths);
    private readonly record struct LinePath(Rect Bounds, Geometry Geometry, LineVertex[]? Vertices);
    private readonly record struct LineVertex(Point Position, double Distance);
}
