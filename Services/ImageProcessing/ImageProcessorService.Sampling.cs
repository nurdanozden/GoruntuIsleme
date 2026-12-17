using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Uzamsal örnekleme ve mozaikleme.</summary>
public sealed partial class ImageProcessorService
{
    public ImageData NearestSample(ImageData source, int blockSize, SamplingOutput output)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(blockSize, 1);

        // Bloğun sol üst pikseli (BGRA, 4 bayt = 1 uint) olduğu gibi kopyalanır.
        return SampleBlocks(source, blockSize, output, (src, width, x0, y0, _, _) =>
            MemoryMarshal.Cast<byte, uint>(src)[y0 * width + x0]);
    }

    public ImageData AverageMosaic(ImageData source, int blockSize, SamplingOutput output)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(blockSize, 1);

        // Bloktaki her pikselin gri (luminans) değeri ve alfası toplanır; kenardaki eksik bloklarda
        // gerçek piksel sayısına bölünür.
        return SampleBlocks(source, blockSize, output, (src, width, x0, y0, x1, y1) =>
        {
            long graySum = 0;
            long alphaSum = 0;
            for (int y = y0; y < y1; y++)
            {
                int i = (y * width + x0) * ImageData.BytesPerPixel;
                int end = (y * width + x1) * ImageData.BytesPerPixel;
                for (; i < end; i += ImageData.BytesPerPixel)
                {
                    graySum += PixelOps.Luma(src[i + PixelOps.OffsetR], src[i + PixelOps.OffsetG], src[i + PixelOps.OffsetB]);
                    alphaSum += src[i + PixelOps.OffsetA];
                }
            }

            long count = (long)(x1 - x0) * (y1 - y0);
            byte gray = (byte)((graySum + count / 2) / count);
            byte alpha = (byte)((alphaSum + count / 2) / count);
            return PixelOps.Pack(gray, gray, gray, alpha);
        });
    }

    /// <summary>Bir bloğun [x0, x1) × [y0, y1) aralığı için tek bir BGRA piksel değeri hesaplar.</summary>
    private delegate uint BlockSampler(byte[] pixels, int width, int x0, int y0, int x1, int y1);

    /// <summary>
    /// Görüntüyü bloklara böler, her blok için <paramref name="sampler"/>'ın döndürdüğü değeri
    /// ya bloğun tamamına (orijinal boyut) ya da tek bir piksele (küçültülmüş) yazar.
    /// Blok satırları paralel işlenir.
    /// </summary>
    private static ImageData SampleBlocks(ImageData source, int blockSize, SamplingOutput output, BlockSampler sampler)
    {
        int width = source.Width;
        int height = source.Height;
        int blocksX = (width + blockSize - 1) / blockSize;
        int blocksY = (height + blockSize - 1) / blockSize;
        byte[] src = source.Pixels;

        ImageData result = output switch
        {
            SamplingOutput.OriginalSize => source.CreateEmptyLike(),
            SamplingOutput.Reduced => new ImageData(blocksX, blocksY, new byte[blocksX * blocksY * ImageData.BytesPerPixel]),
            _ => throw new ArgumentOutOfRangeException(nameof(output), output, null),
        };
        byte[] dstBytes = result.Pixels;

        Parallel.For(0, blocksY, by =>
        {
            Span<uint> dst = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan());
            int y0 = by * blockSize;
            int y1 = Math.Min(y0 + blockSize, height);

            for (int bx = 0; bx < blocksX; bx++)
            {
                int x0 = bx * blockSize;
                int x1 = Math.Min(x0 + blockSize, width);
                uint value = sampler(src, width, x0, y0, x1, y1);

                if (output == SamplingOutput.Reduced)
                {
                    dst[by * blocksX + bx] = value;
                }
                else
                {
                    for (int y = y0; y < y1; y++)
                    {
                        dst.Slice(y * width + x0, x1 - x0).Fill(value);
                    }
                }
            }
        });

        return result;
    }
}
