using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>İki görüntüyü çıkarma, çarpma, bölme; cam yansımasını giderme ve matristen görüntü üretme.</summary>
public sealed partial class ImageProcessorService
{
    // =====================================================================
    // Çıkarma, çarpma, bölme
    // =====================================================================

    public ImageData CombineImages(ImageData first, ImageData second, ArithmeticOperation operation, OverflowMode overflow)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }

        int h = first.Height, stride = first.Stride;
        second = ResizeTo(second, first.Width, h);
        byte[] p1 = first.Pixels, p2 = second.Pixels;

        float Value(int i, int c)
        {
            int a = OverBlack(p1, i, c), b = OverBlack(p2, i, c);
            return operation switch
            {
                ArithmeticOperation.Subtract => a - b,
                ArithmeticOperation.AbsoluteDifference => Math.Abs(a - b),
                // İkinci görüntü 0–1 arası katsayı (maske) sayılır; aksi hâlde neredeyse her çarpım 255'i aşardı.
                ArithmeticOperation.Multiply => a * b / 255f,
                _ => b == 0 ? 255 : a * 255f / b,
            };
        }

        float low = 0, scale = 1;
        if (overflow == OverflowMode.Normalize)
        {
            var rows = new (float Min, float Max)[h];
            Parallel.For(0, h, y =>
            {
                float min = float.MaxValue, max = float.MinValue;
                for (int i = y * stride; i < (y + 1) * stride; i += ImageData.BytesPerPixel)
                {
                    for (int c = 0; c < 3; c++)
                    {
                        float v = Value(i, c);
                        min = Math.Min(min, v);
                        max = Math.Max(max, v);
                    }
                }
                rows[y] = (min, max);
            });
            float high = rows.Max(r => r.Max);
            low = rows.Min(r => r.Min);
            if (high > low) scale = 255 / (high - low);
            else low = 0;
        }

        var result = first.CreateEmptyLike();
        byte[] dst = result.Pixels;
        Parallel.For(0, h, y =>
        {
            for (int i = y * stride; i < (y + 1) * stride; i += ImageData.BytesPerPixel)
            {
                for (int c = 0; c < 3; c++)
                {
                    float v = (Value(i, c) - low) * scale;
                    dst[i + c] = overflow == OverflowMode.Wrap ? (byte)((int)MathF.Round(v) & 0xFF) : ToByte(v);
                }
                dst[i + PixelOps.OffsetA] = 255;
            }
        });
        return result;
    }

    // =====================================================================
    // Cam yansıması
    // =====================================================================

    /// <summary>
    /// İçerinin ışığı açıkken çekilen görüntüde (<paramref name="lit"/>) oda aydınlıktır ama camda yansıma vardır; ışık
    /// kapalıyken çekilende (<paramref name="dark"/>) cam nettir ama oda karanlıktır. Cam alanı karanlık çekimden, geri
    /// kalanı aydınlık çekimden alınır.
    /// </summary>
    public ImageData RemoveReflection(ImageData lit, ImageData dark, ReflectionOptions options)
    {
        ArgumentNullException.ThrowIfNull(lit);
        ArgumentNullException.ThrowIfNull(dark);
        ArgumentNullException.ThrowIfNull(options);

        int w = lit.Width, h = lit.Height;
        dark = ResizeTo(dark, w, h);

        byte[] mask;
        if (options.Window is { } window)
        {
            mask = PolygonMask.Create(window, w, h);
        }
        else
        {
            // Manzaradaki küçük karanlık boşluklar (ağaç, duvar) da cama aittir: kapama ile birleştirilir.
            mask = ThresholdMask(dark, options.Threshold, ObjectPolarity.LightObjects);
            int rounds = Math.Clamp(Math.Min(w, h) / 60, 2, 12);
            for (int i = 0; i < rounds; i++) mask = Morph(mask, w, h, 1, StructuringElement.Square, MorphologyOperation.Dilation);
            for (int i = 0; i < rounds; i++) mask = Morph(mask, w, h, 1, StructuringElement.Square, MorphologyOperation.Erosion);
            FillHoles(mask, w, h, new int[w * h]);
        }

        // Geçiş yumuşasın diye maske bulanıklaştırılır.
        var plane = new uint[w * h];
        for (int i = 0; i < plane.Length; i++) plane[i] = mask[i] != 0 ? uint.MaxValue : 0;
        byte[] weights = FromUints(w, h, plane).Pixels;
        if (options.Feather > 0)
        {
            weights = BoxMean(weights, w, h, options.Feather * 2 + 1);
        }

        var result = lit.CreateEmptyLike();
        byte[] dst = result.Pixels;
        Parallel.For(0, h, y =>
        {
            for (int i = y * lit.Stride; i < (y + 1) * lit.Stride; i += ImageData.BytesPerPixel)
            {
                int t = weights[i];
                for (int c = 0; c < 3; c++)
                {
                    dst[i + c] = (byte)((OverBlack(dark.Pixels, i, c) * t + OverBlack(lit.Pixels, i, c) * (255 - t) + 127) / 255);
                }
                dst[i + PixelOps.OffsetA] = 255;
            }
        });
        return result;
    }

    // =====================================================================
    // Matristen görüntü üretme
    // =====================================================================

    public ImageData CreateGradient(int size, int maximum)
    {
        maximum = Math.Clamp(maximum, 0, 255);
        return FromFunction(size, (x, _) => size > 1 ? (int)Math.Round((double)x * maximum / (size - 1)) : 0);
    }

    public ImageData CreateDisk(int size, int radius)
    {
        double c = size / 2.0;
        return FromFunction(size, (x, y) => Square(x - c) + Square(y - c) < (double)radius * radius ? 255 : 0);
    }

    private static ImageData FromFunction(int size, Func<int, int, int> value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 8192);

        var dst = new uint[size * size];
        Parallel.For(0, size, y =>
        {
            for (int x = 0; x < size; x++)
            {
                byte v = (byte)value(x, y);
                dst[y * size + x] = PixelOps.Pack(v, v, v, 255);
            }
        });
        return FromUints(size, size, dst);
    }
}
