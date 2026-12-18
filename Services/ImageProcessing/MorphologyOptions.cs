using GoruntuIsleme.Models;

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
    Auto,

    DarkObjects,

    LightObjects,
}

public enum ObjectClass
{
    Walnut,
    Hazelnut,
    Lira1,
    Kurus50,
    Kurus25,

    Unknown,
}

public abstract record ObjectClassifier;

public sealed record NutClassifier(int SplitArea) : ObjectClassifier;

public sealed record CoinDiameterClassifier(double Kurus50From, double Lira1From) : ObjectClassifier;

public sealed record CoinRatioClassifier(ObjectClass Largest) : ObjectClassifier;

public sealed record ObjectCountOptions(
    ObjectPolarity Polarity,
    int? Threshold,
    StructuringElement? Opening,
    bool FillHoles,
    int MinArea,
    bool BlackBackground,
    ObjectClassifier Classifier)
{
    public bool DetectFaces { get; init; }

    public bool SwapFaces { get; init; }
}

public enum CoinFace
{
    Tails,

    Heads,
}

public sealed record DetectedObject(int Number, int Area, int X1, int Y1, int X2, int Y2, double Circularity, ObjectClass Class)
{
    public CoinFace? Face { get; init; }

    public int Width => X2 - X1 + 1;
    public int Height => Y2 - Y1 + 1;

    public double Diameter => (Width + Height) / 2.0;
}

public sealed record ObjectCountResult(
    ImageData Image,
    IReadOnlyList<DetectedObject> Objects,
    int? Threshold,
    int NoiseCount,
    (double Kurus50From, double Lira1From)? CoinLimits)
{
    public int Count(ObjectClass type) => Objects.Count(o => o.Class == type);

    public int? SuggestSplitArea()
    {
        double[] areas = Objects.Select(o => (double)o.Area).Order().ToArray();
        double total = areas.Sum(), lowSum = 0, best = 0;
        int? split = null;
        for (int k = 1; k < areas.Length; k++)
        {
            lowSum += areas[k - 1];
            double low = lowSum / k, high = (total - lowSum) / (areas.Length - k);
            double variance = k * (double)(areas.Length - k) * (high - low) * (high - low);
            if (variance > best)
            {
                best = variance;
                split = high >= 1.5 * low ? (int)Math.Round((areas[k - 1] + areas[k]) / 2) : null;
            }
        }
        return split;
    }
}

public sealed record BackgroundKey(byte R, byte G, byte B, int Tolerance);

public enum CompositeFit
{
    BackgroundToForeground,

    ForegroundToBackground,
}
