using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Uzamsal yumuşatma filtreleri. Hepsi ortak bir çekirdek olan <see cref="FilterRect"/> üzerinden çalışır:
/// kaynak görüntünün yalnızca istenen dikdörtgeni filtrelenir, komşular ise tüm kaynaktan okunur.
/// Böylece aynı kod tüm görüntüye, poligonun içine/dışına ve fırça darbelerine uygulanır.
/// Kenar kuralı: görüntü dışına taşan komşular en yakın kenar pikseliyle değiştirilir (replicate / clamp).
/// </summary>
public sealed partial class ImageProcessorService
{
    public ImageData Smooth(ImageData source, SmoothingOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        var filtered = FilterRect(source, options, new PixelRect(0, 0, source.Width, source.Height));
        var bytes = new byte[source.Pixels.Length];
        Buffer.BlockCopy(filtered, 0, bytes, 0, bytes.Length);
        return new ImageData(source.Width, source.Height, bytes);
    }

    public ImageData SmoothRegion(ImageData source, PolygonRegion region, SmoothingOptions options, bool inside)
    {
        var filter = new SmoothFilter(options);
        return ProcessRegion(source, region, inside ? filter : null, inside ? null : filter);
    }

    public ImageData AddSaltPepperNoise(ImageData source, double density, int seed)
    {
        ArgumentNullException.ThrowIfNull(source);
        density = Math.Clamp(density, 0, 1);

        // Her piksel density/2 olasılıkla siyah (biber), density/2 olasılıkla beyaz (tuz) olur.
        var result = source.Clone();
        var px = MemoryMarshal.Cast<byte, uint>(result.Pixels.AsSpan());
        var random = new Random(seed);
        for (int i = 0; i < px.Length; i++)
        {
            double r = random.NextDouble();
            if (r < density / 2) px[i] &= 0xFF000000;
            else if (r < density) px[i] |= 0x00FFFFFF;
        }
        return result;
    }

    public BrushStroke BeginBrush(ImageData source, BrushOptions options) => new(source, options);

    // =====================================================================
    // Ortak çekirdek
    // =====================================================================

    /// <summary>
    /// <paramref name="r"/> dikdörtgenindeki pikselleri filtreler ve satır satır (r.Width × r.Height) döndürür.
    /// </summary>
    internal static uint[] FilterRect(ImageData source, SmoothingOptions o, PixelRect r)
    {
        ArgumentNullException.ThrowIfNull(o);
        if (o.KernelSize < 3 || o.KernelSize > 15 || o.KernelSize % 2 == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(o), "Çekirdek boyutu 3–15 arası tek sayı olmalıdır.");
        }
        if (o.Filter == SmoothingFilter.Gaussian && !(o.Sigma > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(o), "σ pozitif olmalıdır.");
        }

        int n = o.KernelSize;
        var win = new Window(source, r, n);
        return o.Filter switch
        {
            // Ortalama çekirdeği (her ağırlık 1/N²) ve Gauss çekirdeği (g·gᵀ) ayrılabilir: 2D konvolüsyon,
            // önce satırlara sonra sütunlara uygulanan iki 1D konvolüsyona eşittir (N² yerine 2N işlem).
            SmoothingFilter.Mean => ConvolveSeparable(win, Enumerable.Repeat(1.0 / n, n).ToArray()),
            SmoothingFilter.Gaussian => ConvolveSeparable(win, SmoothingKernels.Gaussian1D(n, o.Sigma)),
            SmoothingFilter.Pyramid => Convolve2D(win, NormalizedPyramid(n)),
            SmoothingFilter.Median => MedianFilter(win),
            SmoothingFilter.Conservative => ConservativeFilter(win),
            SmoothingFilter.Mode => o.ModeBasis == ModeBasis.Luminance ? ModeFilterLuminance(win) : ModeFilterPerChannel(win),
            _ => throw new ArgumentOutOfRangeException(nameof(o), o.Filter, null),
        };
    }

    /// <summary>
    /// Filtrelenecek dikdörtgen ve kenara sıkıştırılmış komşu indeksleri: (lx, ly) çıktı pikselinin penceresi
    /// <c>Rows[ly .. ly+N−1]</c> × <c>Cols[lx .. lx+N−1]</c>'dir; merkez <c>(Cols[lx+R], Rows[ly+R])</c>.
    /// </summary>
    private sealed class Window
    {
        public Window(ImageData source, PixelRect rect, int n)
        {
            Source = source;
            Rect = rect;
            N = n;
            Radius = n / 2;
            Cols = new int[rect.Width + n - 1];
            Rows = new int[rect.Height + n - 1];
            for (int k = 0; k < Cols.Length; k++) Cols[k] = Math.Clamp(rect.X - Radius + k, 0, source.Width - 1);
            for (int k = 0; k < Rows.Length; k++) Rows[k] = Math.Clamp(rect.Y - Radius + k, 0, source.Height - 1) * source.Width;
        }

        public ImageData Source { get; }
        public PixelRect Rect { get; }
        public int N { get; }
        public int Radius { get; }
        public int[] Cols { get; }

        /// <summary>Satır başlangıç indeksleri (y · W).</summary>
        public int[] Rows { get; }

        public Span<uint> Pixels => MemoryMarshal.Cast<byte, uint>(Source.Pixels.AsSpan());
    }

    /// <summary>Mean ve Gauss: yatay 1D geçiş (ara tampon, float) ardından dikey 1D geçiş.</summary>
    private static uint[] ConvolveSeparable(Window win, double[] kernel)
    {
        int n = win.N;
        int tw = win.Rect.Width;
        int th = win.Rect.Height + n - 1;
        var k = kernel.Select(v => (float)v).ToArray();
        var tmp = new float[th * tw * 4];

        Parallel.For(0, th, ty =>
        {
            var s = win.Pixels;
            int row = win.Rows[ty];
            int o = ty * tw * 4;
            for (int lx = 0; lx < tw; lx++, o += 4)
            {
                float b = 0, g = 0, r = 0, a = 0;
                for (int i = 0; i < n; i++)
                {
                    uint c = s[row + win.Cols[lx + i]];
                    float wgt = k[i];
                    b += (c & 0xFF) * wgt;
                    g += ((c >> 8) & 0xFF) * wgt;
                    r += ((c >> 16) & 0xFF) * wgt;
                    a += (c >> 24) * wgt;
                }
                tmp[o] = b; tmp[o + 1] = g; tmp[o + 2] = r; tmp[o + 3] = a;
            }
        });

        var output = new uint[tw * win.Rect.Height];
        Parallel.For(0, win.Rect.Height, ly =>
        {
            for (int lx = 0; lx < tw; lx++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                for (int j = 0; j < n; j++)
                {
                    int o = ((ly + j) * tw + lx) * 4;
                    float wgt = k[j];
                    b += tmp[o] * wgt;
                    g += tmp[o + 1] * wgt;
                    r += tmp[o + 2] * wgt;
                    a += tmp[o + 3] * wgt;
                }
                output[ly * tw + lx] = PixelOps.Pack(ToByte(b), ToByte(g), ToByte(r), ToByte(a));
            }
        });

        return output;
    }

    /// <summary>Piramit: ayrılabilir olmayan N × N çekirdekle doğrudan 2D konvolüsyon (Σ w·p).</summary>
    private static uint[] Convolve2D(Window win, float[] kernel)
    {
        int n = win.N;
        int tw = win.Rect.Width;
        var output = new uint[tw * win.Rect.Height];

        Parallel.For(0, win.Rect.Height, ly =>
        {
            var s = win.Pixels;
            for (int lx = 0; lx < tw; lx++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                for (int j = 0; j < n; j++)
                {
                    int row = win.Rows[ly + j];
                    int kj = j * n;
                    for (int i = 0; i < n; i++)
                    {
                        uint c = s[row + win.Cols[lx + i]];
                        float wgt = kernel[kj + i];
                        b += (c & 0xFF) * wgt;
                        g += ((c >> 8) & 0xFF) * wgt;
                        r += ((c >> 16) & 0xFF) * wgt;
                        a += (c >> 24) * wgt;
                    }
                }
                output[ly * tw + lx] = PixelOps.Pack(ToByte(b), ToByte(g), ToByte(r), ToByte(a));
            }
        });

        return output;
    }

    private static float[] NormalizedPyramid(int n)
    {
        var p = SmoothingKernels.Pyramid(n);
        float sum = p.Cast<int>().Sum();
        var k = new float[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
                k[j * n + i] = p[j, i] / sum;
        return k;
    }

    /// <summary>
    /// Median (Huang algoritması): N² değeri her piksel için yeniden sıralamak yerine, pencerenin her kanal için
    /// 256 kutulu histogramı (sayma sıralaması) tutulur. Pencere sağa kayarken sol sütun çıkarılır, sağ sütun
    /// eklenir ve ortanca, "ortancadan küçük değer sayısı" izlenerek birkaç adımda güncellenir.
    /// Sonuç, sıralayıp ortadaki (N²/2 + 1'inci) değeri almakla birebir aynıdır.
    /// </summary>
    private static uint[] MedianFilter(Window win)
    {
        int n = win.N;
        int k = n * n / 2;               // 0 tabanlı ortanca sırası
        int tw = win.Rect.Width;
        var output = new uint[tw * win.Rect.Height];

        Parallel.For(0, win.Rect.Height, ly =>
        {
            var s = win.Pixels;
            Span<int> hb = stackalloc int[256];
            Span<int> hg = stackalloc int[256];
            Span<int> hr = stackalloc int[256];
            int mb = 0, mg = 0, mr = 0;   // ortanca adayları
            int lb = 0, lg = 0, lr = 0;   // ortancadan küçük değer sayıları

            for (int j = 0; j < n; j++)
            {
                int row = win.Rows[ly + j];
                for (int i = 0; i < n; i++)
                {
                    uint c = s[row + win.Cols[i]];
                    hb[(int)(c & 0xFF)]++;
                    hg[(int)((c >> 8) & 0xFF)]++;
                    hr[(int)((c >> 16) & 0xFF)]++;
                }
            }

            int centerRow = win.Rows[ly + win.Radius];
            for (int lx = 0; lx < tw; lx++)
            {
                if (lx > 0)
                {
                    int outCol = win.Cols[lx - 1];
                    int inCol = win.Cols[lx + n - 1];
                    for (int j = 0; j < n; j++)
                    {
                        int row = win.Rows[ly + j];
                        uint co = s[row + outCol];
                        uint ci = s[row + inCol];
                        Update(hb, (int)(co & 0xFF), -1, mb, ref lb);
                        Update(hg, (int)((co >> 8) & 0xFF), -1, mg, ref lg);
                        Update(hr, (int)((co >> 16) & 0xFF), -1, mr, ref lr);
                        Update(hb, (int)(ci & 0xFF), 1, mb, ref lb);
                        Update(hg, (int)((ci >> 8) & 0xFF), 1, mg, ref lg);
                        Update(hr, (int)((ci >> 16) & 0xFF), 1, mr, ref lr);
                    }
                }

                Settle(hb, k, ref mb, ref lb);
                Settle(hg, k, ref mg, ref lg);
                Settle(hr, k, ref mr, ref lr);

                byte alpha = (byte)(s[centerRow + win.Cols[lx + win.Radius]] >> 24);
                output[ly * tw + lx] = PixelOps.Pack((byte)mb, (byte)mg, (byte)mr, alpha);
            }
        });

        return output;

        static void Update(Span<int> hist, int value, int delta, int median, ref int lessThan)
        {
            hist[value] += delta;
            if (value < median) lessThan += delta;
        }

        // Ortanca m için koşul: (m'den küçük sayısı) ≤ k < (m'den küçük sayısı) + hist[m]
        static void Settle(Span<int> hist, int k, ref int median, ref int lessThan)
        {
            while (lessThan > k)
            {
                median--;
                lessThan -= hist[median];
            }
            while (lessThan + hist[median] <= k)
            {
                lessThan += hist[median];
                median++;
            }
        }
    }

    /// <summary>Konservatif: her kanal, merkez hariç komşuların [min, max] aralığına kırpılır.</summary>
    private static uint[] ConservativeFilter(Window win)
    {
        int n = win.N;
        int rad = win.Radius;
        int tw = win.Rect.Width;
        var output = new uint[tw * win.Rect.Height];

        Parallel.For(0, win.Rect.Height, ly =>
        {
            var s = win.Pixels;
            for (int lx = 0; lx < tw; lx++)
            {
                int minB = 255, minG = 255, minR = 255, maxB = 0, maxG = 0, maxR = 0;
                for (int j = 0; j < n; j++)
                {
                    int row = win.Rows[ly + j];
                    for (int i = 0; i < n; i++)
                    {
                        if (i == rad && j == rad) continue; // merkez karşılaştırmaya katılmaz
                        uint c = s[row + win.Cols[lx + i]];
                        int b = (int)(c & 0xFF), g = (int)((c >> 8) & 0xFF), r = (int)((c >> 16) & 0xFF);
                        if (b < minB) minB = b; if (b > maxB) maxB = b;
                        if (g < minG) minG = g; if (g > maxG) maxG = g;
                        if (r < minR) minR = r; if (r > maxR) maxR = r;
                    }
                }

                uint center = s[win.Rows[ly + rad] + win.Cols[lx + rad]];
                output[ly * tw + lx] = PixelOps.Pack(
                    (byte)Math.Clamp((int)(center & 0xFF), minB, maxB),
                    (byte)Math.Clamp((int)((center >> 8) & 0xFF), minG, maxG),
                    (byte)Math.Clamp((int)((center >> 16) & 0xFF), minR, maxR),
                    (byte)(center >> 24));
            }
        });

        return output;
    }

    /// <summary>
    /// Mod (kanal bazında): her kanalda penceredeki değerlerin frekansı sayılır, en sık olan atanır.
    /// Eşitlikte merkeze en yakın değer seçilir; böylece tüm değerler farklıysa merkez korunur.
    /// </summary>
    private static uint[] ModeFilterPerChannel(Window win)
    {
        int n = win.N;
        int rad = win.Radius;
        int tw = win.Rect.Width;
        var output = new uint[tw * win.Rect.Height];

        Parallel.For(0, win.Rect.Height, ly =>
        {
            var s = win.Pixels;
            var counts = new int[3 * 256];
            var values = new uint[n * n];
            for (int lx = 0; lx < tw; lx++)
            {
                int m = 0;
                for (int j = 0; j < n; j++)
                {
                    int row = win.Rows[ly + j];
                    for (int i = 0; i < n; i++)
                    {
                        uint c = s[row + win.Cols[lx + i]];
                        values[m++] = c;
                        counts[c & 0xFF]++;
                        counts[256 + ((c >> 8) & 0xFF)]++;
                        counts[512 + ((c >> 16) & 0xFF)]++;
                    }
                }

                uint center = s[win.Rows[ly + rad] + win.Cols[lx + rad]];
                byte b = ModeOf(counts, 0, values, 0, (int)(center & 0xFF));
                byte g = ModeOf(counts, 256, values, 8, (int)((center >> 8) & 0xFF));
                byte r = ModeOf(counts, 512, values, 16, (int)((center >> 16) & 0xFF));
                output[ly * tw + lx] = PixelOps.Pack(b, g, r, (byte)(center >> 24));

                foreach (uint c in values) // sayaçları sıfırla (yalnızca kullanılanlar)
                {
                    counts[c & 0xFF] = 0;
                    counts[256 + ((c >> 8) & 0xFF)] = 0;
                    counts[512 + ((c >> 16) & 0xFF)] = 0;
                }
            }
        });

        return output;

        static byte ModeOf(int[] counts, int offset, uint[] values, int shift, int center)
        {
            int best = center;
            int bestCount = counts[offset + center];
            foreach (uint c in values)
            {
                int v = (int)((c >> shift) & 0xFF);
                int count = counts[offset + v];
                if (count > bestCount || (count == bestCount && Math.Abs(v - center) < Math.Abs(best - center)))
                {
                    best = v;
                    bestCount = count;
                }
            }
            return (byte)best;
        }
    }

    /// <summary>
    /// Mod (parlaklık): pencerede en sık tekrar eden gri seviye bulunur; renk bozulmasın diye o gri seviyeye
    /// sahip ve merkeze en yakın pikselin rengi atanır.
    /// </summary>
    private static uint[] ModeFilterLuminance(Window win)
    {
        int n = win.N;
        int rad = win.Radius;
        int tw = win.Rect.Width;
        var output = new uint[tw * win.Rect.Height];

        Parallel.For(0, win.Rect.Height, ly =>
        {
            var s = win.Pixels;
            var counts = new int[256];
            var values = new uint[n * n];
            var lumas = new byte[n * n];
            for (int lx = 0; lx < tw; lx++)
            {
                int m = 0;
                for (int j = 0; j < n; j++)
                {
                    int row = win.Rows[ly + j];
                    for (int i = 0; i < n; i++, m++)
                    {
                        uint c = s[row + win.Cols[lx + i]];
                        values[m] = c;
                        lumas[m] = PixelOps.Luma((byte)((c >> 16) & 0xFF), (byte)((c >> 8) & 0xFF), (byte)(c & 0xFF));
                        counts[lumas[m]]++;
                    }
                }

                int centerIndex = rad * n + rad;
                int best = lumas[centerIndex];
                int bestCount = counts[best];
                foreach (byte v in lumas)
                {
                    int count = counts[v];
                    if (count > bestCount || (count == bestCount && Math.Abs(v - lumas[centerIndex]) < Math.Abs(best - lumas[centerIndex])))
                    {
                        best = v;
                        bestCount = count;
                    }
                }

                // O parlaklıktaki, merkeze (uzamsal olarak) en yakın piksel.
                uint chosen = values[centerIndex];
                int bestDistance = int.MaxValue;
                for (int q = 0; q < values.Length; q++)
                {
                    if (lumas[q] != best) continue;
                    int dx = q % n - rad, dy = q / n - rad;
                    int d = dx * dx + dy * dy;
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        chosen = values[q];
                    }
                }
                output[ly * tw + lx] = chosen;

                foreach (byte v in lumas) counts[v] = 0;
            }
        });

        return output;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ToByte(float v) => (byte)Math.Clamp((int)(v + 0.5f), 0, 255);
}
