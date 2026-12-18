using System.Globalization;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public enum EdgeMethod
{
    Sobel,
    Prewitt,

    Roberts,
    Canny,

    BlurDifference,

    SharpenDifference,

    ErosionDifference,
}

public enum EdgeColor
{
    WhiteOnBlack,
    YellowOnBlack,
}

public enum CompassSet
{
    Kirsch,
    Robinson,
    Sobel,
    Prewitt,
}

public enum AngleSource
{
    Sobel,

    Compass,
}

public enum BlurBase
{
    Mean,
    Gauss,
}

public sealed record EdgeOptions(EdgeMethod Method, int Threshold, EdgeColor Color = EdgeColor.WhiteOnBlack, bool KeepStrength = false)
{
    public double CannySigma { get; init; } = 1.4;
    public int CannyLow { get; init; } = 20;
    public int CannyHigh { get; init; } = 50;
    public BlurBase BlurBase { get; init; } = BlurBase.Gauss;
    public int BlurKernel { get; init; } = 5;

    public string MethodName => Method switch
    {
        EdgeMethod.Sobel => "Sobel",
        EdgeMethod.Prewitt => "Prewitt",
        EdgeMethod.Roberts => "Roberts Cross",
        EdgeMethod.Canny => "Canny",
        EdgeMethod.SharpenDifference => "Netleştirme farkı",
        EdgeMethod.ErosionDifference => "Aşındırma farkı",
        _ => $"Bulanık farkı ({(BlurBase == BlurBase.Mean ? "Ortalama" : "Gauss")} {BlurKernel}×{BlurKernel})",
    };

    public override string ToString() => Method == EdgeMethod.Canny
        ? $"Canny · σ {CannySigma.ToString("0.0#", CultureInfo.CurrentCulture)} · eşik {CannyLow}/{CannyHigh}"
        : $"{MethodName} · eşik {Threshold}";
}

public sealed record CompassOptions(CompassSet Set, int Threshold, EdgeColor Color = EdgeColor.WhiteOnBlack, bool KeepStrength = false);

public sealed record AngleMapOptions(AngleSource Source, CompassSet Set, int Threshold, bool AppendLegend = true);

public sealed record LineAngleResult(
    double SobelAngle,
    double SobelCoherence,
    int SobelPixels,
    double CompassAngle,
    double CompassCoherence,
    int CompassPixels,
    IReadOnlyList<double> CompassShares);

public sealed record SolidColorFilter(byte R, byte G, byte B) : LocalFilter
{
    public override string Name => $"RGB({R}, {G}, {B})";

    internal override uint[] Apply(ImageData source, PixelRect rect)
    {
        var pixels = new uint[rect.Width * rect.Height];
        Array.Fill(pixels, (uint)(B | (G << 8) | (R << 16) | (255 << 24)));
        return pixels;
    }
}

public static class EdgeKernels
{
    public static readonly int[] SobelX = [-1, 0, 1, -2, 0, 2, -1, 0, 1];
    public static readonly int[] SobelY = [1, 2, 1, 0, 0, 0, -1, -2, -1];
    public static readonly int[] PrewittX = [-1, 0, 1, -1, 0, 1, -1, 0, 1];
    public static readonly int[] PrewittY = [1, 1, 1, 0, 0, 0, -1, -1, -1];

    public const float SobelNorm = 4f, PrewittNorm = 3f;

    public static readonly string[] DirectionNames = ["D", "KD", "K", "KB", "B", "GB", "G", "GD"];

    private static readonly int[] Ring = [5, 2, 1, 0, 3, 6, 7, 8];

    public static int[][] Compass(CompassSet set)
    {
        int[] east = set switch
        {
            CompassSet.Kirsch => [-3, -3, 5, -3, 0, 5, -3, -3, 5],
            CompassSet.Robinson => [-1, 0, 1, -1, 0, 1, -1, 0, 1],
            CompassSet.Sobel => [-1, 0, 1, -2, 0, 2, -1, 0, 1],
            _ => [-1, 1, 1, -1, -2, 1, -1, 1, 1],
        };

        var kernels = new int[8][];
        for (int k = 0; k < 8; k++)
        {
            var m = new int[9];
            m[4] = east[4];
            for (int i = 0; i < 8; i++)
            {
                m[Ring[(i + k) % 8]] = east[Ring[i]];
            }
            kernels[k] = m;
        }
        return kernels;
    }

    public static float CompassNorm(CompassSet set) => set switch
    {
        CompassSet.Kirsch => 15f,
        CompassSet.Sobel => 4f,
        _ => 3f,
    };

    public static string CompassName(CompassSet set) => set switch
    {
        CompassSet.Kirsch => "Kirsch",
        CompassSet.Robinson => "Robinson",
        CompassSet.Sobel => "Sobel compass",
        _ => "Prewitt compass",
    };

    public static (byte R, byte G, byte B) AngleColor(int bin) => HsvToRgb(bin * 10.0, 1, 1);

    public static (byte R, byte G, byte B) HsvToRgb(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        double c = value * saturation;
        double x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        double m = value - c;
        var (r, g, b) = (int)(hue / 60) switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return ((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static int CannyKernelSize(double sigma) => Math.Min(31, 2 * (int)Math.Ceiling(3 * sigma) + 1);
}
