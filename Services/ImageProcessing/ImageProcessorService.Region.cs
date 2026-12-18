using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public sealed partial class ImageProcessorService
{
    private readonly object _maskLock = new();
    private (PolygonRegion Region, int Width, int Height, byte[] Mask)? _maskCache;

    public ImageData AdjustRegion(ImageData source, PolygonRegion region, RegionAdjustment adjustment)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(adjustment);

        byte[] mask = GetMask(region, source.Width, source.Height);
        byte[] lutR = RegionLut(adjustment, adjustment.RedShift);
        byte[] lutG = RegionLut(adjustment, adjustment.GreenShift);
        byte[] lutB = RegionLut(adjustment, adjustment.BlueShift);

        var result = source.Clone();
        byte[] src = source.Pixels;
        byte[] dst = result.Pixels;
        int width = source.Width;

        Parallel.For(0, source.Height, y =>
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                if (mask[row + x] == 0)
                {
                    continue;
                }

                int i = (row + x) * ImageData.BytesPerPixel;
                dst[i + PixelOps.OffsetB] = lutB[src[i + PixelOps.OffsetB]];
                dst[i + PixelOps.OffsetG] = lutG[src[i + PixelOps.OffsetG]];
                dst[i + PixelOps.OffsetR] = lutR[src[i + PixelOps.OffsetR]];
            }
        });

        return result;
    }

    private static byte[] RegionLut(RegionAdjustment a, int channelShift) =>
        PixelOps.BuildLut(v => (int)Math.Round((v - 128) * a.Contrast + 128) + a.Brightness + channelShift);

    private byte[] GetMask(PolygonRegion region, int width, int height)
    {
        lock (_maskLock)
        {
            if (_maskCache is { } c && ReferenceEquals(c.Region, region) && c.Width == width && c.Height == height)
            {
                return c.Mask;
            }
        }

        byte[] mask = PolygonMask.Create(region, width, height);
        lock (_maskLock)
        {
            _maskCache = (region, width, height, mask);
        }
        return mask;
    }
}
