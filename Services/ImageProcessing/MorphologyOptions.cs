namespace GoruntuIsleme.Services.ImageProcessing;

public enum StructuringElement
{
    Square,

    Cross,
}

public enum MorphologyOperation
{
    Erosion,
    Dilation,

    Opening,

    Closing,

    ErosionEdge,
}

public sealed record ColorRange(ChannelBounds Red, ChannelBounds Green, ChannelBounds Blue)
{
    public override string ToString() => $"R{Red} G{Green} B{Blue}";
}

public sealed record MorphologyOptions(StructuringElement Element, MorphologyOperation Operation, ColorRange? Range = null);

public enum ObjectPolarity
{
    DarkObjects,

    LightObjects,
}

public sealed record BackgroundKey(byte R, byte G, byte B, int Tolerance);

public enum CompositeFit
{
    BackgroundToForeground,

    ForegroundToBackground,
}
