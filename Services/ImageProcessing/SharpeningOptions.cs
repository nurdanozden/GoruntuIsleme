using System.Globalization;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public enum SharpenMethod
{
    Laplacian4,

    Laplacian8,

    UnsharpMean,

    UnsharpMedian,

    UnsharpGauss,
}

public enum RangeMode
{
    Clamp,

    MinMaxNormalize,
}

public enum RegionOperation
{
    None,
    Blur,
    Sharpen,
}

public sealed record SharpeningOptions(SharpenMethod Method, int KernelSize, double Amount, RangeMode Range = RangeMode.Clamp)
{
    public string MethodName => Method switch
    {
        SharpenMethod.Laplacian4 => "Laplacian 4-komşu",
        SharpenMethod.Laplacian8 => "Laplacian 8-komşu",
        SharpenMethod.UnsharpMean => "Unsharp (Mean)",
        SharpenMethod.UnsharpMedian => "Unsharp (Median)",
        _ => "Unsharp (Gauss)",
    };

    public bool IsUnsharp => Method is SharpenMethod.UnsharpMean or SharpenMethod.UnsharpMedian or SharpenMethod.UnsharpGauss;

    public override string ToString() =>
        $"{MethodName} {KernelSize}×{KernelSize} · k {Amount.ToString("0.0#", CultureInfo.CurrentCulture)}" +
        (Range == RangeMode.MinMaxNormalize ? " · min-max" : "");
}

public static class SharpeningKernels
{
    public static double[,] SharpenMatrix(SharpenMethod method, int size, double k)
    {
        int c = size / 2;
        var m = new double[size, size];
        if (method == SharpenMethod.Laplacian4)
        {
            double arm = -4.0 * k / (2 * (size - 1));
            for (int i = 0; i < size; i++)
            {
                m[c, i] = arm;
                m[i, c] = arm;
            }
            m[c, c] = 1 + 4 * k;
        }
        else
        {
            double neighbor = -8.0 * k / (size * size - 1);
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                    m[j, i] = neighbor;
            m[c, c] = 1 + 8 * k;
        }
        return m;
    }

    public static double BlurSigma(int size) => 0.3 * ((size - 1) * 0.5 - 1) + 0.8;
}

public abstract record LocalFilter
{
    public abstract string Name { get; }

    internal abstract uint[] Apply(ImageData source, PixelRect rect);
}

public sealed record SmoothFilter(SmoothingOptions Options) : LocalFilter
{
    public override string Name => Options.ToString();

    internal override uint[] Apply(ImageData source, PixelRect rect) => ImageProcessorService.FilterRect(source, Options, rect);
}

public sealed record SharpenFilter(SharpeningOptions Options) : LocalFilter
{
    public override string Name => Options.ToString();

    internal override uint[] Apply(ImageData source, PixelRect rect) => ImageProcessorService.SharpenRect(source, Options, rect);
}
