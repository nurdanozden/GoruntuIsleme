using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public enum Interpolation
{
    NearestNeighbor,

    Bilinear,
}

public enum RotationMethod
{
    ForwardMapping,

    InverseBilinear,

    ThreeShear,
}

public enum ScaleMode
{
    Percent,

    Separate,
}

public sealed record RotationOptions(
    double AngleDegrees,
    PointD? Center,
    RotationMethod Method,
    bool FitCanvas,
    bool FillHoles = true);

public enum PerspectiveMode
{
    EightPoint,

    FourPoint,
}

public enum PerspectiveMethod
{
    ForwardMapping,

    InverseBilinear,
}

public sealed record PerspectiveOptions(
    IReadOnlyList<PointD> Source,
    IReadOnlyList<PointD> Target,
    int OutputWidth,
    int OutputHeight,
    PerspectiveMethod Method,
    bool FillHoles = true);

public static class GeometryMath
{
    public static PointD RotateCcw(PointD p, PointD center, double degrees)
    {
        double t = degrees * Math.PI / 180.0;
        double c = Math.Cos(t);
        double s = Math.Sin(t);
        double dx = p.X - center.X;
        double dy = p.Y - center.Y;
        return new PointD(center.X + c * dx + s * dy, center.Y - s * dx + c * dy);
    }

    public static PointD[] RotatedFrame(int width, int height, PointD center, double degrees) =>
    [
        RotateCcw(new PointD(0, 0), center, degrees),
        RotateCcw(new PointD(width, 0), center, degrees),
        RotateCcw(new PointD(width, height), center, degrees),
        RotateCcw(new PointD(0, height), center, degrees),
    ];

    public static double ScreenAngle(PointD p, PointD center) =>
        Math.Atan2(-(p.Y - center.Y), p.X - center.X) * 180.0 / Math.PI;

    public static double NormalizeDelta(double degrees)
    {
        degrees %= 360.0;
        if (degrees > 180.0) degrees -= 360.0;
        if (degrees <= -180.0) degrees += 360.0;
        return degrees;
    }
}
