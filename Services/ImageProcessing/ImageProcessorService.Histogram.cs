using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public sealed partial class ImageProcessorService
{
    public HistogramData ComputeHistogram(ImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);

        const int Bins = HistogramData.Bins;
        var total = new int[4 * Bins];
        var sync = new object();
        byte[] src = source.Pixels;
        int stride = source.Stride;

        Parallel.For(0, source.Height,
            () => new int[4 * Bins],
            (y, _, local) =>
            {
                int end = (y + 1) * stride;
                for (int i = y * stride; i < end; i += ImageData.BytesPerPixel)
                {
                    byte b = src[i + PixelOps.OffsetB];
                    byte g = src[i + PixelOps.OffsetG];
                    byte r = src[i + PixelOps.OffsetR];
                    local[PixelOps.Luma(r, g, b)]++;
                    local[Bins + r]++;
                    local[2 * Bins + g]++;
                    local[3 * Bins + b]++;
                }
                return local;
            },
            local =>
            {
                lock (sync)
                {
                    for (int k = 0; k < local.Length; k++)
                    {
                        total[k] += local[k];
                    }
                }
            });

        return new HistogramData(total[..Bins], total[Bins..(2 * Bins)], total[(2 * Bins)..(3 * Bins)], total[(3 * Bins)..]);
    }

    public ImageData AdjustBrightnessGamma(ImageData source, int brightness, double gamma)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(brightness, -255);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(brightness, 255);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(gamma, 0);

        var lut = PixelOps.BuildLut(v =>
        {
            int shifted = Math.Clamp(v + brightness, 0, 255);
            return (int)Math.Round(255 * Math.Pow(shifted / 255.0, 1.0 / gamma));
        });
        return PixelOps.ApplyLut(source, lut, lut, lut);
    }

    public ImageData BandPassGray(ImageData source, ChannelBounds bounds)
    {
        ArgumentNullException.ThrowIfNull(source);
        return PixelOps.MapLuma(source, BandPassLut(bounds));
    }

    public ImageData BandPassRgb(ImageData source, ChannelBounds red, ChannelBounds green, ChannelBounds blue)
    {
        ArgumentNullException.ThrowIfNull(source);
        return PixelOps.ApplyLut(source, BandPassLut(red), BandPassLut(green), BandPassLut(blue));
    }

    public ImageData CompressHistogram(ImageData source, int targetMin, int targetMax)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(targetMin, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(targetMax, 255);

        var lut = PixelOps.BuildLut(v => (int)Math.Round(targetMin + v / 255.0 * (targetMax - targetMin)));
        return PixelOps.ApplyLut(source, lut, lut, lut);
    }

    public ImageData ContrastStretchGray(ImageData source, ChannelBounds bounds)
    {
        ArgumentNullException.ThrowIfNull(source);
        return PixelOps.MapLuma(source, ContrastStretchLut(bounds));
    }

    public ImageData ContrastStretchRgb(ImageData source, ChannelBounds red, ChannelBounds green, ChannelBounds blue)
    {
        ArgumentNullException.ThrowIfNull(source);
        return PixelOps.ApplyLut(source, ContrastStretchLut(red), ContrastStretchLut(green), ContrastStretchLut(blue));
    }

    private static byte[] BandPassLut(ChannelBounds bounds)
    {
        var (low, high) = bounds.Normalized();
        return PixelOps.BuildLut(v => v >= low && v <= high ? v : 0);
    }

    private static byte[] ContrastStretchLut(ChannelBounds bounds)
    {
        var (x1, x2) = bounds.Normalized();
        return x1 == x2
            ? PixelOps.BuildLut(v => v < x1 ? 0 : 255)
            : PixelOps.BuildLut(v => (int)Math.Round((v - x1) / (double)(x2 - x1) * 255));
    }
}
