using GoruntuIsleme.Models;

namespace GoruntuIsleme.ViewModels;

public sealed record CanvasOverlayScene(IReadOnlyList<OverlayShape> Shapes)
{
    public static readonly CanvasOverlayScene Empty = new([]);
}

public abstract record OverlayShape;

public enum OverlayTone
{
    Accent,
    Secondary,
}

public sealed record OverlayMarker(PointD Position, string? Label = null, OverlayTone Tone = OverlayTone.Accent) : OverlayShape;

public sealed record OverlaySwatch(PointD Position, byte R, byte G, byte B) : OverlayShape;

public sealed record OverlayCross(PointD Position, bool Faint = false) : OverlayShape;

public enum OverlayLineStyle
{
    Dashed,

    Faint,

    Arrow,
}

public sealed record OverlaySegment(PointD A, PointD B, OverlayLineStyle Style = OverlayLineStyle.Dashed, OverlayTone Tone = OverlayTone.Accent)
    : OverlayShape;

public sealed record OverlayInfiniteLine(PointD A, PointD B, bool Faint = false) : OverlayShape;

public sealed record OverlayRect(PointD A, PointD B) : OverlayShape;

public sealed record OverlayPolygon(IReadOnlyList<PointD> Points, OverlayTone Tone = OverlayTone.Accent) : OverlayShape;

public sealed record OverlayBrush(PointD Center, double Radius, double InnerRadius, bool Square) : OverlayShape;

public sealed record OverlayLabel(PointD Position, string Text) : OverlayShape;
