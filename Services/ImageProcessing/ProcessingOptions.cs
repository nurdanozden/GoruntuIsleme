namespace GoruntuIsleme.Services.ImageProcessing;

public enum ColorChannel
{
    Red,
    Green,
    Blue,
}

public enum ChannelOrder
{
    GRB,
    RBG,
    GBR,
    BRG,
    BGR,
}

public enum SamplingOutput
{
    OriginalSize,

    Reduced,
}

public enum BitDepthMode
{
    Grayscale,
    Rgb,
}

public enum ThresholdMode
{
    Grayscale,

    PerChannel,
}

public enum ContrastMode
{
    Grayscale,

    RgbCommon,

    PerChannel,
}

public readonly record struct ChannelBounds(int Low, int High)
{
    public (int Low, int High) Normalized()
    {
        int low = Math.Clamp(Math.Min(Low, High), 0, 255);
        int high = Math.Clamp(Math.Max(Low, High), 0, 255);
        return (low, high);
    }

    public override string ToString() => $"[{Low}, {High}]";
}

public sealed record RegionAdjustment(int Brightness, double Contrast, int RedShift, int GreenShift, int BlueShift);
