using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Netleştirme (unsharp masking, Laplacian matrisleri), sınır taşması yönetimi (clamp / min-max) ve poligonun
/// içine / dışına ayrı filtre uygulayan çift yönlü bölgesel işlem.
/// </summary>
public sealed partial class ImageProcessorService
{
    public ImageData Sharpen(ImageData source, SharpeningOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        var filtered = SharpenRect(source, options, new PixelRect(0, 0, source.Width, source.Height));
        var bytes = new byte[source.Pixels.Length];
        Buffer.BlockCopy(filtered, 0, bytes, 0, bytes.Length);
        return new ImageData(source.Width, source.Height, bytes);
    }

    public ImageData ProcessRegion(ImageData source, PolygonRegion region, LocalFilter? inside, LocalFilter? outside)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(region);

        int w = source.Width;
        int h = source.Height;
        byte[] mask = GetMask(region, w, h);   // Ray Casting ile 1 = çokgen içi
        var result = source.Clone();

        // İki taraf da ORİJİNAL görüntüden hesaplanır (biri diğerinin sonucunu girdi olarak almaz).
        if (inside is not null)
        {
            var box = new PixelRect((int)Math.Floor(region.MinX), (int)Math.Floor(region.MinY),
                (int)Math.Ceiling(region.MaxX) - (int)Math.Floor(region.MinX) + 1,
                (int)Math.Ceiling(region.MaxY) - (int)Math.Floor(region.MinY) + 1).ClampTo(w, h);
            Composite(result, mask, inside, box, wantInside: true);
        }

        if (outside is not null)
        {
            Composite(result, mask, outside, new PixelRect(0, 0, w, h), wantInside: false);
        }

        return result;

        void Composite(ImageData target, byte[] m, LocalFilter filter, PixelRect rect, bool wantInside)
        {
            if (rect.IsEmpty)
            {
                return;
            }

            uint[] filtered = filter.Apply(source, rect);
            byte[] dstBytes = target.Pixels;
            Parallel.For(0, rect.Height, ly =>
            {
                var dst = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan());
                int y = rect.Y + ly;
                for (int lx = 0; lx < rect.Width; lx++)
                {
                    int i = y * w + rect.X + lx;
                    if ((m[i] != 0) == wantInside)
                    {
                        dst[i] = filtered[ly * rect.Width + lx];
                    }
                }
            });
        }
    }

    /// <summary>
    /// Dikdörtgendeki pikselleri netleştirir. Sonuç önce sınırsız (float) hesaplanır — netleştirme 0'ın altına
    /// ve 255'in üstüne taşabilir — sonra seçilen kurala göre (clamp / min-max) 0–255'e getirilir.
    /// </summary>
    internal static uint[] SharpenRect(ImageData source, SharpeningOptions o, PixelRect r)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (o.KernelSize < 3 || o.KernelSize > 15 || o.KernelSize % 2 == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(o), "Çekirdek boyutu 3–15 arası tek sayı olmalıdır.");
        }
        if (!(o.Amount >= 0) || !double.IsFinite(o.Amount))
        {
            throw new ArgumentOutOfRangeException(nameof(o), "Netleştirme şiddeti (k) negatif olamaz.");
        }

        int n = o.KernelSize;
        int rad = n / 2;
        var win = new Window(source, r, n);
        int tw = r.Width;
        var raw = new float[tw * r.Height * 3];      // B, G, R (sınırsız)
        var alpha = new byte[tw * r.Height];

        if (o.IsUnsharp)
        {
            // Unsharp masking: g = f + k · (f − bulanık). (f − bulanık) "maske", yani kenar/ayrıntı bilgisidir.
            var blurFilter = o.Method switch
            {
                SharpenMethod.UnsharpMean => SmoothingFilter.Mean,
                SharpenMethod.UnsharpMedian => SmoothingFilter.Median,
                _ => SmoothingFilter.Gaussian,
            };
            uint[] blurred = FilterRect(source, new SmoothingOptions(blurFilter, n, SharpeningKernels.BlurSigma(n)), r);
            float k = (float)o.Amount;

            Parallel.For(0, r.Height, ly =>
            {
                var s = win.Pixels;
                int centerRow = win.Rows[ly + rad];
                for (int lx = 0; lx < tw; lx++)
                {
                    int q = ly * tw + lx;
                    uint f = s[centerRow + win.Cols[lx + rad]];
                    uint b = blurred[q];
                    for (int ch = 0; ch < 3; ch++)
                    {
                        float fv = (f >> (8 * ch)) & 0xFF;
                        float bv = (b >> (8 * ch)) & 0xFF;
                        raw[q * 3 + ch] = fv + k * (fv - bv);
                    }
                    alpha[q] = (byte)(f >> 24);
                }
            });
        }
        else
        {
            // Konvolüsyon netleştirme matrisi: g = Σ K(i, j) · f. Sıfır olmayan ağırlıklar ayrı listelenir.
            var m = SharpeningKernels.SharpenMatrix(o.Method, n, o.Amount);
            var taps = new List<(int I, int J, float W)>();
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                    if (m[j, i] != 0) taps.Add((i, j, (float)m[j, i]));
            var tapArray = taps.ToArray();

            Parallel.For(0, r.Height, ly =>
            {
                var s = win.Pixels;
                int centerRow = win.Rows[ly + rad];
                for (int lx = 0; lx < tw; lx++)
                {
                    float b = 0, g = 0, rr = 0;
                    foreach (var (i, j, wgt) in tapArray)
                    {
                        uint c = s[win.Rows[ly + j] + win.Cols[lx + i]];
                        b += (c & 0xFF) * wgt;
                        g += ((c >> 8) & 0xFF) * wgt;
                        rr += ((c >> 16) & 0xFF) * wgt;
                    }
                    int q = ly * tw + lx;
                    raw[q * 3] = b;
                    raw[q * 3 + 1] = g;
                    raw[q * 3 + 2] = rr;
                    alpha[q] = (byte)(s[centerRow + win.Cols[lx + rad]] >> 24);
                }
            });
        }

        return FinishRange(raw, alpha, o.Range);
    }

    /// <summary>
    /// Sınırsız değerleri 0–255'e getirir.
    /// Clamp: v &lt; 0 → 0, v &gt; 255 → 255.
    /// Min-Max: tüm bölgedeki (R, G, B) en küçük ve en büyük değer bulunur, v' = (v − min) / (max − min) · 255.
    /// Böylece taşan değerler kırpılmadan sığdırılır, dar aralıkta kalan değerler ise tam aralığa yayılır.
    /// </summary>
    private static uint[] FinishRange(float[] raw, byte[] alpha, RangeMode mode)
    {
        float min = 0, scale = 1;
        bool normalize = false;
        if (mode == RangeMode.MinMaxNormalize && raw.Length > 0)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (float v in raw)
            {
                if (v < lo) lo = v;
                if (v > hi) hi = v;
            }
            if (hi - lo > 1e-6f)
            {
                normalize = true;
                min = lo;
                scale = 255f / (hi - lo);
            }
        }

        var output = new uint[alpha.Length];
        Parallel.For(0, alpha.Length, q =>
        {
            float b = raw[q * 3], g = raw[q * 3 + 1], r = raw[q * 3 + 2];
            if (normalize)
            {
                b = (b - min) * scale;
                g = (g - min) * scale;
                r = (r - min) * scale;
            }
            output[q] = PixelOps.Pack(ToByte(b), ToByte(g), ToByte(r), alpha[q]);
        });
        return output;
    }
}
