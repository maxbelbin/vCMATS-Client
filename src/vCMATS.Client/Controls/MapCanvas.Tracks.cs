using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using vCMATS.Client.Core.Datasets;
using vCMATS.Client.Core.Hmi;
using vCMATS.Client.Core.Traffic;

namespace vCMATS.Client.Controls;

/// <summary>A track together with how it relates to the controller.</summary>
public sealed record DisplayTrack(Track Track, TrackState State);

// The traffic layer: track symbols, history dots, speed vectors and tags,
// drawn over the maps.
public sealed partial class MapCanvas
{
    public static readonly StyledProperty<IReadOnlyList<DisplayTrack>?> TracksProperty =
        AvaloniaProperty.Register<MapCanvas, IReadOnlyList<DisplayTrack>?>(nameof(Tracks));

    public static readonly StyledProperty<int> VectorMinutesProperty =
        AvaloniaProperty.Register<MapCanvas, int>(nameof(VectorMinutes), defaultValue: 1);

    public static readonly StyledProperty<int> HistoryDotsProperty =
        AvaloniaProperty.Register<MapCanvas, int>(nameof(HistoryDots), defaultValue: 5);

    public static readonly StyledProperty<string?> SelectedCallsignProperty =
        AvaloniaProperty.Register<MapCanvas, string?>(nameof(SelectedCallsign));

    private const double TrackSymbolSize = 4;
    private const double TagOffset = 22;
    private const double TagSize = 12;
    private const double TagLineSpacing = 1;

    private static readonly IBrush FallbackUnconcerned = new SolidColorBrush(Color.FromRgb(0, 0, 0)).ToImmutable();
    private static readonly IBrush FallbackConcerned = new SolidColorBrush(Color.FromRgb(0, 0, 188)).ToImmutable();
    private static readonly IBrush FallbackAssumed = new SolidColorBrush(Color.FromRgb(200, 255, 200)).ToImmutable();
    private static readonly IBrush DarkBackdrop = new SolidColorBrush(Color.FromArgb(215, 50, 50, 50)).ToImmutable();
    private static readonly IBrush LightBackdrop = new SolidColorBrush(Color.FromArgb(215, 205, 205, 205)).ToImmutable();
    private static readonly Pen SelectionOutline = new(new SolidColorBrush(Color.FromRgb(20, 39, 54)).ToImmutable(), 3);
    private static readonly Pen SelectionRing = new(new SolidColorBrush(Color.FromRgb(158, 232, 241)).ToImmutable(), 1.25);

    private readonly List<(Rect Area, DisplayTrack Track)> _hitAreas = [];
    private string? _hoverCallsign;

    /// <summary>Raised when the controller clicks a track or its tag. The point is in this control's coordinates.</summary>
    public event Action<DisplayTrack, Point>? TrackClicked;

    public IReadOnlyList<DisplayTrack>? Tracks
    {
        get => GetValue(TracksProperty);
        set => SetValue(TracksProperty, value);
    }

    /// <summary>Length of the speed vectors, in minutes of flight. 0 hides them.</summary>
    public int VectorMinutes
    {
        get => GetValue(VectorMinutesProperty);
        set => SetValue(VectorMinutesProperty, value);
    }

    /// <summary>How many earlier positions are shown behind each track.</summary>
    public int HistoryDots
    {
        get => GetValue(HistoryDotsProperty);
        set => SetValue(HistoryDotsProperty, value);
    }

    public string? SelectedCallsign
    {
        get => GetValue(SelectedCallsignProperty);
        set => SetValue(SelectedCallsignProperty, value);
    }

    /// <summary>The callsign of the track the pointer is over, if any.</summary>
    public string? HoveredCallsign => _hoverCallsign;

    private sealed class TrafficLayer(MapCanvas owner) : Control
    {
        public override void Render(DrawingContext context)
        {
            var view = new Rect(Bounds.Size);
            var scale = owner.Scale;
            owner.DrawTracks(context, owner.Dataset, scale, view.Inflate(40));
            owner.DrawMeasurement(context, scale, view);

            var readout = owner.Text($"RNG {owner.Range:0.#} NM", Brushes.White);
            context.DrawText(readout, new Point(8, view.Height - readout.Height - 6));
        }
    }

    private void DrawTracks(DrawingContext context, Dataset? dataset, double scale, Rect visible)
    {
        _hitAreas.Clear();
        var tracks = Tracks;
        if (tracks is null || tracks.Count == 0) return;

        // Drawn in order of importance, so a flight that matters is never
        // hidden under one that does not; the track pointed at goes last.
        DisplayTrack? hovered = null;
        foreach (var item in tracks.OrderBy(t => t.State))
        {
            if (!visible.Contains(ToScreen(item.Track.Position, scale))) continue;

            if (_hoverCallsign is not null
                && item.Track.Callsign.Equals(_hoverCallsign, StringComparison.OrdinalIgnoreCase))
            {
                hovered = item;
                continue;
            }

            DrawTrack(context, dataset, item, scale, detailed: false);
        }

        if (hovered is not null) DrawTrack(context, dataset, hovered, scale, detailed: true);
    }

    private void DrawTrack(DrawingContext context, Dataset? dataset, DisplayTrack item, double scale, bool detailed)
    {
        var track = item.Track;
        var brush = TrackBrush(dataset, item.State);
        var pen = new Pen(brush, 1);
        var at = ToScreen(track.Position, scale);

        // History: the newest dots are the largest, so the direction of travel reads at a glance.
        var dots = Math.Min(HistoryDots, track.History.Count);
        for (var i = 0; i < dots; i++)
        {
            var size = i < 2 ? 1.5 : 1;
            var dot = ToScreen(track.History[i], scale);
            context.FillRectangle(brush, new Rect(dot.X - size, dot.Y - size, size * 2, size * 2));
        }

        // Speed vector: where the aircraft will be in the chosen number of minutes.
        if (VectorMinutes > 0 && track.GroundSpeed >= 30)
        {
            var ahead = track.Position.Offset(track.Heading, track.GroundSpeed * VectorMinutes / 60.0);
            context.DrawLine(pen, at, ToScreen(ahead, scale));
        }

        var symbol = new Rect(at.X - TrackSymbolSize, at.Y - TrackSymbolSize, TrackSymbolSize * 2, TrackSymbolSize * 2);
        context.DrawRectangle(item.State == TrackState.Assumed ? brush : null, pen, symbol);
        if (track.Callsign.Equals(SelectedCallsign, StringComparison.OrdinalIgnoreCase))
        {
            context.DrawEllipse(null, SelectionOutline, at, 9, 9);
            context.DrawEllipse(null, SelectionRing, at, 9, 9);
        }

        // The tag sits up and to the right of the symbol, joined by a leader line.
        var lines = TrackTag.Lines(track, item.State, detailed).Select(l => Text(l, brush, TagSize)).ToList();
        var width = lines.Max(l => l.Width);
        var height = lines.Sum(l => l.Height + TagLineSpacing);
        var tag = new Rect(at.X + TagOffset, at.Y - TagOffset - height, width, height);

        context.DrawLine(pen, new Point(at.X + TrackSymbolSize, at.Y - TrackSymbolSize), tag.BottomLeft);
        if (detailed) context.FillRectangle(IsLight(brush) ? DarkBackdrop : LightBackdrop, tag.Inflate(3));

        var y = tag.Y;
        foreach (var line in lines)
        {
            context.DrawText(line, new Point(tag.X, y));
            y += line.Height + TagLineSpacing;
        }

        _hitAreas.Add((symbol.Inflate(3), item));
        _hitAreas.Add((tag.Inflate(3), item));
    }

    private IBrush TrackBrush(Dataset? dataset, TrackState state) => state switch
    {
        // The dataset's own colours for flights that are yours, coming to you, and neither.
        TrackState.Assumed => BrushFor(dataset?.FindColour("Jurisdiction")) ?? FallbackAssumed,
        TrackState.Concerned => BrushFor(dataset?.FindColour("Announced")) ?? FallbackConcerned,
        _ => BrushFor(dataset?.FindColour("NonJurisdiction")) ?? FallbackUnconcerned,
    };

    /// <summary>Whether a colour is light enough to need a dark backdrop behind text drawn in it.</summary>
    private static bool IsLight(IBrush brush) =>
        brush is ISolidColorBrush { Color: var c } && 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 140;

    /// <summary>The track under a point, preferring the one drawn last and so on top.</summary>
    private DisplayTrack? TrackAt(Point point)
    {
        for (var i = _hitAreas.Count - 1; i >= 0; i--)
        {
            if (_hitAreas[i].Area.Contains(point)) return _hitAreas[i].Track;
        }

        return null;
    }

    private void UpdateHover(Point point)
    {
        var callsign = TrackAt(point)?.Track.Callsign;
        if (string.Equals(callsign, _hoverCallsign, StringComparison.OrdinalIgnoreCase)) return;

        _hoverCallsign = callsign;
        _traffic.InvalidateVisual();
    }
}
