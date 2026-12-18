using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public enum AdditionMode
{
    Weighted,

    BrightnessBalanced,

    Normalized,
}

public sealed record AdditionOptions(AdditionMode Mode, double Alpha = 1, double Beta = 1);

public sealed record AdditionResult(
    ImageData Image,
    double Alpha,
    double Beta,
    double Average1,
    double Average2,
    double Minimum,
    double Maximum,
    double ClippedRatio);

public enum MotionView
{
    Marked,

    Difference,

    Mask,
}

public sealed record MotionOptions(
    int Threshold,
    int MinArea,
    StructuringElement? Opening,
    MotionView View = MotionView.Marked,
    bool DrawDeviation = true)
{
    public bool IgnoreScattered { get; init; }
}

public sealed record MotionTarget(
    int Number, int Area, int X1, int Y1, int X2, int Y2,
    double CenterX, double CenterY, double DeltaX, double DeltaY)
{
    public int Width => X2 - X1 + 1;
    public int Height => Y2 - Y1 + 1;
}

public sealed record MotionResult(
    ImageData Image,
    IReadOnlyList<MotionTarget> Targets,
    int NoiseCount,
    double ChangedRatio);

public enum ShadowOutput
{
    Color,
    Grayscale,
    BlackWhite,
}

public sealed record ShadowRemovalOptions(
    int WindowSize,
    ShadowOutput Output,
    bool StrengthenText = false,
    int? Threshold = null)
{
    public const int MinWindow = 3, MaxWindow = 201;
}

public enum WatermarkLayout
{
    Centered,
    Tiled,
}

public sealed record WatermarkOptions(
    string Text,
    double FontSize,
    double AngleDegrees,
    double Opacity,
    (byte R, byte G, byte B) Color,
    WatermarkLayout Layout,
    double TileGap = 1.5)
{
    public const int MaxTextLength = 200;
}
