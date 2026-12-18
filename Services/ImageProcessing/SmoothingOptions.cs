using System.Globalization;

namespace GoruntuIsleme.Services.ImageProcessing;

public enum SmoothingFilter
{
    Mean,

    Median,

    Gaussian,

    Conservative,

    Mode,

    Pyramid,
}

public enum ModeBasis
{
    PerChannel,

    Luminance,
}

public enum BrushShape
{
    Circle,
    Square,
}

public sealed record SmoothingOptions(
    SmoothingFilter Filter,
    int KernelSize,
    double Sigma = 1.0,
    ModeBasis ModeBasis = ModeBasis.PerChannel)
{
    public override string ToString()
    {
        string name = Filter switch
        {
            SmoothingFilter.Mean => "Ortalama",
            SmoothingFilter.Median => "Medyan",
            SmoothingFilter.Gaussian => "Gauss",
            SmoothingFilter.Conservative => "Konservatif",
            SmoothingFilter.Mode => "Mod",
            _ => "Piramit",
        };
        string extra = Filter switch
        {
            SmoothingFilter.Gaussian => $" · σ {Sigma.ToString("0.0", CultureInfo.CurrentCulture)}",
            SmoothingFilter.Mode => ModeBasis == ModeBasis.Luminance ? " · parlaklık" : " · kanal bazında",
            _ => "",
        };
        return $"{name} {KernelSize}×{KernelSize}{extra}";
    }
}

public sealed record BrushOptions(int Size, BrushShape Shape, int EdgePercent, LocalFilter Filter);

public static class SmoothingKernels
{
    public static double[] Gaussian1D(int size, double sigma)
    {
        int c = size / 2;
        var g = new double[size];
        double sum = 0;
        for (int i = 0; i < size; i++)
        {
            g[i] = Math.Exp(-((i - c) * (i - c)) / (2 * sigma * sigma));
            sum += g[i];
        }
        for (int i = 0; i < size; i++) g[i] /= sum;
        return g;
    }

    public static int[,] Pyramid(int size)
    {
        int c = size / 2;
        var k = new int[size, size];
        for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
                k[j, i] = c + 1 - Math.Max(Math.Abs(i - c), Math.Abs(j - c));
        return k;
    }
}
