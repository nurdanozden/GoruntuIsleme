using System.Numerics;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// 3×3 morfoloji: aşındırma = komşuluktaki en küçük, yayma = komşuluktaki en büyük değer. Aynı çekirdek hem
/// BGRA görüntüde (kanal başına) hem 1 bayt/piksel maskede (0 / 255) çalışır. Görüntü dışında kalan komşular
/// hesaba katılmaz.
/// </summary>
public sealed partial class ImageProcessorService
{
    private const byte On = 255;

    public ImageData Morphology(ImageData source, MorphologyOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        if (options.Range is { } range)
        {
            byte[] mask = Morph(ColorRangeMask(source, range), w, h, 1, options.Element, options.Operation);
            return MaskToImage(source, mask);
        }

        byte[] pixels = Morph(source.Pixels, source.Stride, h, ImageData.BytesPerPixel, options.Element, options.Operation);
        for (int i = PixelOps.OffsetA; i < pixels.Length; i += ImageData.BytesPerPixel)
        {
            pixels[i] = source.Pixels[i]; // alfa morfolojiye girmez
        }
        return new ImageData(w, h, pixels);
    }

    /// <summary>Üç kanalı da aralığında olan (ve saydam olmayan) pikseller 255, diğerleri 0.</summary>
    private static byte[] ColorRangeMask(ImageData source, ColorRange range)
    {
        var (rLow, rHigh) = range.Red.Normalized();
        var (gLow, gHigh) = range.Green.Normalized();
        var (bLow, bHigh) = range.Blue.Normalized();
        byte[] src = source.Pixels;
        int w = source.Width;
        var mask = new byte[w * source.Height];

        Parallel.For(0, source.Height, y =>
        {
            for (int i = y * w, s = y * source.Stride; i < (y + 1) * w; i++, s += ImageData.BytesPerPixel)
            {
                byte r = src[s + PixelOps.OffsetR], g = src[s + PixelOps.OffsetG], b = src[s + PixelOps.OffsetB];
                if (r >= rLow && r <= rHigh && g >= gLow && g <= gHigh && b >= bLow && b <= bHigh && src[s + PixelOps.OffsetA] != 0)
                {
                    mask[i] = On;
                }
            }
        });
        return mask;
    }

    private static ImageData MaskToImage(ImageData source, byte[] mask)
    {
        var result = source.CreateEmptyLike();
        byte[] dst = result.Pixels;
        for (int i = 0, d = 0; i < mask.Length; i++, d += ImageData.BytesPerPixel)
        {
            dst[d + PixelOps.OffsetB] = dst[d + PixelOps.OffsetG] = dst[d + PixelOps.OffsetR] = mask[i];
            dst[d + PixelOps.OffsetA] = source.Pixels[d + PixelOps.OffsetA];
        }
        return result;
    }

    /// <summary>Seçilen işlemi uygular; girdi değişmez, her zaman yeni bir dizi döner.</summary>
    /// <param name="step">Bir pikselin bayt sayısı: yatay komşunun uzaklığı.</param>
    private static byte[] Morph(byte[] src, int rowBytes, int height, int step, StructuringElement element, MorphologyOperation operation)
    {
        byte[] Erode(byte[] a) => MorphPass(a, rowBytes, height, step, element, erode: true);
        byte[] Dilate(byte[] a) => MorphPass(a, rowBytes, height, step, element, erode: false);

        switch (operation)
        {
            case MorphologyOperation.Erosion:
                return Erode(src);
            case MorphologyOperation.Dilation:
                return Dilate(src);
            case MorphologyOperation.Opening:
                return Dilate(Erode(src));
            case MorphologyOperation.Closing:
                return Erode(Dilate(src));
            case MorphologyOperation.ErosionEdge:
                byte[] result = Erode(src);
                for (int i = 0; i < result.Length; i++)
                {
                    result[i] = (byte)(src[i] - result[i]); // aşındırma ≤ orijinal: negatif olmaz
                }
                return result;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }
    }

    /// <summary>
    /// Tek aşındırma / yayma. Önce her satırda H = op(sol, merkez, sağ) bulunur. Kare şablon H'nin üst, orta ve alt
    /// satırlarını; artı şablon H'nin orta satırı ile orijinalin üst ve alt satırlarını birleştirir.
    /// </summary>
    private static byte[] MorphPass(byte[] src, int rowBytes, int height, int step, StructuringElement element, bool erode)
    {
        var horizontal = new byte[src.Length];
        Parallel.For(0, height, y =>
        {
            var row = src.AsSpan(y * rowBytes, rowBytes);
            var dst = horizontal.AsSpan(y * rowBytes, rowBytes);
            row.CopyTo(dst);
            Combine(dst[step..], row[..^step], erode); // sol komşu
            Combine(dst[..^step], row[step..], erode); // sağ komşu
        });

        byte[] neighbours = element == StructuringElement.Square ? horizontal : src;
        var result = new byte[src.Length];
        Parallel.For(0, height, y =>
        {
            var dst = result.AsSpan(y * rowBytes, rowBytes);
            horizontal.AsSpan(y * rowBytes, rowBytes).CopyTo(dst);
            if (y > 0) Combine(dst, neighbours.AsSpan((y - 1) * rowBytes, rowBytes), erode);
            if (y < height - 1) Combine(dst, neighbours.AsSpan((y + 1) * rowBytes, rowBytes), erode);
        });
        return result;
    }

    /// <summary>dst[i] = min veya max(dst[i], other[i]); .NET'in yerleşik vektör türüyle toplu işlenir.</summary>
    private static void Combine(Span<byte> dst, ReadOnlySpan<byte> other, bool min)
    {
        int i = 0;
        for (; i <= dst.Length - Vector<byte>.Count; i += Vector<byte>.Count)
        {
            var a = new Vector<byte>(dst[i..]);
            var b = new Vector<byte>(other[i..]);
            (min ? Vector.Min(a, b) : Vector.Max(a, b)).CopyTo(dst[i..]);
        }
        for (; i < dst.Length; i++)
        {
            dst[i] = min ? Math.Min(dst[i], other[i]) : Math.Max(dst[i], other[i]);
        }
    }
}
