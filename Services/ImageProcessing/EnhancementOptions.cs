using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public sealed record NightVisionOptions(int Strength, bool Local = true, bool Denoise = true, bool GreenTint = false);

public sealed record ColorHint(PointD Position, byte R, byte G, byte B);

public sealed record HoughOptions(int Threshold, int Sensitivity, int MaxCount)
{
    public bool ExtendLines { get; init; }

    public int MinRadius { get; init; } = 15;

    public int MaxRadius { get; init; } = 120;
}

public sealed record HoughLine(double Rho, double AngleDegrees, int Votes);

public sealed record HoughCircle(double CenterX, double CenterY, double Radius);

public sealed record HoughLineResult(ImageData Image, IReadOnlyList<HoughLine> Lines);

public sealed record HoughCircleResult(ImageData Image, IReadOnlyList<HoughCircle> Circles);

public enum ArithmeticOperation
{
    Subtract,
    AbsoluteDifference,
    Multiply,
    Divide,
}

public enum OverflowMode
{
    Clamp,

    Wrap,

    Normalize,
}

public sealed record ReflectionOptions(int Threshold, int Feather, PolygonRegion? Window = null);
