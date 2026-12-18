using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Aydınlatma ve renk iyileştirme: normalizasyon, otomatik / formüllü kontrast, gece görüşü ve birkaç renk noktasından
/// siyah-beyaz fotoğraf renklendirme.
/// </summary>
public sealed partial class ImageProcessorService
{
    // =====================================================================
    // Normalizasyon ve kontrast
    // =====================================================================

    public ImageData NormalizeRange(ImageData source, int targetMin, int targetMax)
    {
        ArgumentNullException.ThrowIfNull(source);
        var (min, max) = ValueRange(source, 0);

        // yeni = (eski − min) / (max − min) × (HedefMax − HedefMin) + HedefMin
        double scale = max > min ? (targetMax - targetMin) / (double)(max - min) : 0;
        var lut = PixelOps.BuildLut(v => (int)Math.Round((v - min) * scale + targetMin));
        return PixelOps.ApplyLut(source, lut, lut, lut);
    }

    public ImageData AutoContrast(ImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);

        // Uçlardaki %0,5 yok sayılır: tek bir siyah / beyaz nokta germeyi engellemesin.
        var (x1, x2) = ValueRange(source, 0.005);
        var bounds = new ChannelBounds(x1, x2);
        return ContrastStretchRgb(source, bounds, bounds, bounds);
    }

    public ImageData AdjustContrast(ImageData source, int level)
    {
        ArgumentNullException.ThrowIfNull(source);
        level = Math.Clamp(level, -255, 255);

        // F = 259 (C + 255) / (255 (259 − C)),  yeni = F × (eski − 128) + 128
        double factor = 259.0 * (level + 255) / (255.0 * (259 - level));
        var lut = PixelOps.BuildLut(v => (int)Math.Round(factor * (v - 128) + 128));
        return PixelOps.ApplyLut(source, lut, lut, lut);
    }

    public ImageData ScalePixels(ImageData source, double factor, OverflowMode overflow)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(factor);

        double divisor = overflow == OverflowMode.Normalize
            ? Math.Max(1, ValueRange(source, 0).Max * factor / 255)
            : 1;
        var lut = PixelOps.BuildLut(v =>
        {
            int value = (int)Math.Round(v * factor / divisor);
            return overflow == OverflowMode.Wrap ? value & 0xFF : value;
        });
        return PixelOps.ApplyLut(source, lut, lut, lut);
    }

    /// <summary>
    /// Saydam olmayan piksellerin R, G, B değerlerinin en küçüğü ve en büyüğü. <paramref name="clip"/> &gt; 0 ise her
    /// uçtan değerlerin bu oranı atılır.
    /// </summary>
    private static (int Min, int Max) ValueRange(ImageData source, double clip)
    {
        var histogram = new long[256];
        byte[] src = source.Pixels;
        for (int i = 0; i < src.Length; i += ImageData.BytesPerPixel)
        {
            if (src[i + PixelOps.OffsetA] == 0) continue;
            histogram[src[i]]++;
            histogram[src[i + 1]]++;
            histogram[src[i + 2]]++;
        }

        long limit = (long)(histogram.Sum() * clip);
        int min = 0, max = 255;
        long seen = histogram[0];
        while (min < 255 && seen <= limit) seen += histogram[++min];
        seen = histogram[255];
        while (max > 0 && seen <= limit) seen += histogram[--max];
        return min <= max ? (min, max) : (0, 255);
    }

    // =====================================================================
    // Gece görüşü
    // =====================================================================

    /// <summary>
    /// 1) medyan ile gürültü temizliği, 2) parlaklığın 0–1'e gerilmesi, 3) bölgesel gamma: çevresi ne kadar karanlıksa
    /// piksel o kadar çok açılır, 4) renk tonu korunarak yeni parlaklığın yazılması.
    /// </summary>
    public ImageData EnhanceNight(ImageData source, NightVisionOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        if (options.Denoise)
        {
            source = Smooth(source, new SmoothingOptions(SmoothingFilter.Median, 3));
        }

        var (low, high) = ValueRange(source, 0.005);
        double range = Math.Max(1, high - low);
        double strength = Math.Clamp(options.Strength, 0, 100) / 100.0;

        // Parlaklığın karekökü: karanlıktaki farklar da bölge ortalamasında seçilir.
        var root = PixelOps.BuildLut(v => (int)(255 * Math.Sqrt(Math.Clamp((v - low) / range, 0, 1))));
        int window = Math.Max(3, Math.Min(w, h) / 6) | 1;
        byte[]? surround = options.Local ? BoxMean(PixelOps.MapLuma(source, root).Pixels, w, h, window) : null;

        var result = source.CreateEmptyLike();
        byte[] src = source.Pixels, dst = result.Pixels;
        Parallel.For(0, h, y =>
        {
            for (int i = y * source.Stride; i < (y + 1) * source.Stride; i += ImageData.BytesPerPixel)
            {
                int b = src[i], g = src[i + 1], r = src[i + 2];
                double luma = 0.299 * r + 0.587 * g + 0.114 * b;
                double value = Math.Clamp((luma - low) / range, 0, 1);

                double exponent = 1 / (1 + 2.2 * strength);
                if (surround is not null)
                {
                    exponent *= Math.Pow(2, (surround[i] - 128) / 128.0 * 0.9 * strength);
                }
                double target = 255 * Math.Pow(value, exponent);

                if (options.GreenTint)
                {
                    dst[i] = ToByte((float)(target * 0.28));
                    dst[i + 1] = ToByte((float)target);
                    dst[i + 2] = ToByte((float)(target * 0.18));
                }
                else
                {
                    // Oranla çarpmak renk tonunu korur; çok karanlıkta gürültü rengi büyümesin diye oran sınırlıdır.
                    double gain = Math.Min(target / Math.Max(luma, 1), 14);
                    double rest = Math.Max(0, target - luma * gain);
                    dst[i] = ToByte((float)(b * gain + rest));
                    dst[i + 1] = ToByte((float)(g * gain + rest));
                    dst[i + 2] = ToByte((float)(r * gain + rest));
                }
                dst[i + 3] = src[i + 3];
            }
        });
        return result;
    }

    // =====================================================================
    // Siyah-beyaz fotoğraf renklendirme
    // =====================================================================

    private const int ColorizeWorkSize = 900;

    /// <summary>
    /// Her renk noktasından tüm piksellere "jeodezik" uzaklık bulunur: yol boyunca parlaklık değiştikçe uzaklık büyür,
    /// yani renk aynı yüzeyde kolay yayılır, kenarı geçmekte zorlanır. Pikselin renk bileşenleri (Cb, Cr), noktaların bu
    /// uzaklıkla ters orantılı ağırlıklı ortalamasıdır; parlaklığı (Y) fotoğraftan aynen alınır.
    /// </summary>
    public ImageData Colorize(ImageData source, IReadOnlyList<ColorHint> hints)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(hints);
        if (hints.Count == 0)
        {
            throw new ArgumentException("En az bir renk noktası gerekli.", nameof(hints));
        }

        // Uzaklıklar küçük kopyada hesaplanır; renk geçişleri yumuşak olduğundan sonuç gözle ayırt edilmez.
        int w = source.Width, h = source.Height;
        double ratio = Math.Min(1, ColorizeWorkSize / (double)Math.Max(w, h));
        int sw = Math.Max(1, (int)Math.Round(w * ratio)), sh = Math.Max(1, (int)Math.Round(h * ratio));
        float[] gray = LumaPlane(ResizeTo(source, sw, sh));

        var distances = new float[hints.Count][];
        Parallel.For(0, hints.Count, k => distances[k] = GeodesicDistance(gray, sw, sh,
            Math.Clamp((int)(hints[k].Position.X * sw / w), 0, sw - 1),
            Math.Clamp((int)(hints[k].Position.Y * sh / h), 0, sh - 1)));

        var chroma = hints.Select(c => (
            Cb: (float)(-0.168736 * c.R - 0.331264 * c.G + 0.5 * c.B),
            Cr: (float)(0.5 * c.R - 0.418688 * c.G - 0.081312 * c.B))).ToArray();
        var cb = new float[sw * sh];
        var cr = new float[sw * sh];
        Parallel.For(0, sh, y =>
        {
            for (int i = y * sw; i < (y + 1) * sw; i++)
            {
                double sum = 0, u = 0, v = 0;
                for (int k = 0; k < distances.Length; k++)
                {
                    double d = distances[k][i] + 0.5;
                    double weight = 1 / (d * d * d);
                    sum += weight;
                    u += weight * chroma[k].Cb;
                    v += weight * chroma[k].Cr;
                }
                cb[i] = (float)(u / sum);
                cr[i] = (float)(v / sum);
            }
        });

        var result = source.CreateEmptyLike();
        byte[] src = source.Pixels, dst = result.Pixels;
        Parallel.For(0, h, y =>
        {
            float fy = Math.Clamp((y + 0.5f) * sh / h - 0.5f, 0, sh - 1);
            int y0 = (int)fy, y1 = Math.Min(y0 + 1, sh - 1);
            fy -= y0;
            for (int x = 0; x < w; x++)
            {
                float fx = Math.Clamp((x + 0.5f) * sw / w - 0.5f, 0, sw - 1);
                int x0 = (int)fx, x1 = Math.Min(x0 + 1, sw - 1);
                fx -= x0;

                float Sample(float[] plane) =>
                    (plane[y0 * sw + x0] * (1 - fx) + plane[y0 * sw + x1] * fx) * (1 - fy) +
                    (plane[y1 * sw + x0] * (1 - fx) + plane[y1 * sw + x1] * fx) * fy;

                int i = y * source.Stride + x * ImageData.BytesPerPixel;
                float luma = PixelOps.Luma(src[i + 2], src[i + 1], src[i]);
                float u = Sample(cb), v = Sample(cr);
                dst[i] = ToByte(luma + 1.772f * u);
                dst[i + 1] = ToByte(luma - 0.344136f * u - 0.714136f * v);
                dst[i + 2] = ToByte(luma + 1.402f * v);
                dst[i + 3] = src[i + 3];
            }
        });
        return result;
    }

    /// <summary>
    /// Noktadan her piksele en ucuz yolun maliyeti; bir adımın maliyeti = küçük sabit + parlaklık farkı. Görüntü dört
    /// yönde art arda taranarak (raster scan) yakınsatılır.
    /// </summary>
    private static float[] GeodesicDistance(float[] gray, int w, int h, int startX, int startY)
    {
        const float Step = 0.15f, Diagonal = Step * 1.414f;
        const int Passes = 3;
        var d = new float[w * h];
        Array.Fill(d, float.MaxValue / 4);
        d[startY * w + startX] = 0;

        void Relax(int i, int j, float step)
        {
            float candidate = d[j] + step + Math.Abs(gray[i] - gray[j]);
            if (candidate < d[i]) d[i] = candidate;
        }

        for (int pass = 0; pass < Passes; pass++)
        {
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    if (x > 0) Relax(row + x, row + x - 1, Step);
                    if (y == 0) continue;
                    Relax(row + x, row + x - w, Step);
                    if (x > 0) Relax(row + x, row + x - w - 1, Diagonal);
                    if (x < w - 1) Relax(row + x, row + x - w + 1, Diagonal);
                }
                for (int x = w - 2; x >= 0; x--) Relax(row + x, row + x + 1, Step);
            }
            for (int y = h - 1; y >= 0; y--)
            {
                int row = y * w;
                for (int x = w - 1; x >= 0; x--)
                {
                    if (x < w - 1) Relax(row + x, row + x + 1, Step);
                    if (y == h - 1) continue;
                    Relax(row + x, row + x + w, Step);
                    if (x < w - 1) Relax(row + x, row + x + w + 1, Diagonal);
                    if (x > 0) Relax(row + x, row + x + w - 1, Diagonal);
                }
                for (int x = 1; x < w; x++) Relax(row + x, row + x - 1, Step);
            }
        }
        return d;
    }
}
