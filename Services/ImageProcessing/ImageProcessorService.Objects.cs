using System.Globalization;
using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Nesne etiketleme ve sayma: eşikleme → boşluk doldurma → açma → BFS ile 8-komşulu bağlı bileşen etiketleme →
/// ölçüm (alan, sınır kutusu, çap, dairesellik) → sınıflandırma → çizim.
/// </summary>
public sealed partial class ImageProcessorService
{
    // Tedavüldeki madeni paraların çapları (mm).
    private const double Lira1Mm = 26.15, Kurus50Mm = 23.85, Kurus25Mm = 20.5, Kurus10Mm = 18.5;

    /// <summary>Bunun altındaki nesneler para sayılmaz (karenin değeri 0,64'tür).</summary>
    private const double MinCircularity = 0.72;

    /// <summary>Bir bileşen: pikselleri BFS kuyruğunda [Start, End) aralığında bitişik durur.</summary>
    private readonly record struct Blob(
        int Start, int End, int X1, int Y1, int X2, int Y2, double CenterX, double CenterY, double Circularity)
    {
        public int Area => End - Start;
        public double Diameter => (X2 - X1 + Y2 - Y1 + 2) / 2.0;
    }

    public ObjectCountResult CountObjects(ImageData source, ObjectCountOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        int? threshold = options.Threshold ?? OtsuThreshold(source);
        byte[] mask = threshold is { } t
            ? ThresholdMask(source, t, options.Polarity == ObjectPolarity.Auto ? DetectPolarity(source, t) : options.Polarity)
            : new byte[w * h];

        var queue = new int[w * h];
        if (options.FillHoles)
        {
            FillHoles(mask, w, h, queue);
        }
        if (options.Opening is { } element)
        {
            mask = Morph(mask, w, h, 1, element, MorphologyOperation.Opening);
        }

        var blobs = LabelComponents(mask, w, h, queue);
        int total = blobs.Count;
        blobs.RemoveAll(b => b.Area < options.MinArea);

        var (classes, limits) = Classify(blobs, options.Classifier);
        var faces = options.DetectFaces ? EstimateFaces(source, blobs, classes, options.SwapFaces) : new CoinFace?[blobs.Count];
        var objects = blobs
            .Select((b, i) => new DetectedObject(i + 1, b.Area, b.X1, b.Y1, b.X2, b.Y2, b.Circularity, classes[i]) { Face = faces[i] })
            .ToList();

        var image = DrawObjects(source, objects, blobs, queue, options.BlackBackground);
        return new ObjectCountResult(image, objects, threshold, total - blobs.Count, limits);
    }

    /// <summary>
    /// Otsu: gri histogramı sınıflar arası varyansı en büyük yapan yerden ikiye böler. Dönen eşik açık sınıfın ilk
    /// değeridir. En iyi değer bir düzlükse (ör. siyah-beyaz görüntü) ortası alınır. Tek renkli görüntüde null.
    /// </summary>
    private static int? OtsuThreshold(ImageData source)
    {
        var histogram = new long[256];
        byte[] src = source.Pixels;
        for (int i = 0; i < src.Length; i += ImageData.BytesPerPixel)
        {
            if (src[i + PixelOps.OffsetA] != 0)
            {
                histogram[PixelOps.Luma(src[i + PixelOps.OffsetR], src[i + PixelOps.OffsetG], src[i + PixelOps.OffsetB])]++;
            }
        }

        double count = 0, sum = 0;
        for (int v = 0; v < 256; v++)
        {
            count += histogram[v];
            sum += (double)v * histogram[v];
        }

        double lowCount = 0, lowSum = 0, best = 0;
        int first = -1, last = -1;
        for (int v = 0; v < 255; v++)
        {
            lowCount += histogram[v];
            lowSum += (double)v * histogram[v];
            double highCount = count - lowCount;
            if (lowCount == 0 || highCount == 0) continue;

            double diff = lowSum / lowCount - (sum - lowSum) / highCount;
            double variance = lowCount * highCount * diff * diff;
            if (variance > best)
            {
                best = variance;
                first = last = v;
            }
            else if (variance == best && last == v - 1)
            {
                last = v;
            }
        }
        return first < 0 ? null : (first + last) / 2 + 1;
    }

    /// <summary>Zemin görüntünün kenarlarına değer: kenar piksellerinin çoğu açıksa nesneler koyudur.</summary>
    private static ObjectPolarity DetectPolarity(ImageData source, int threshold)
    {
        int w = source.Width, h = source.Height, light = 0, dark = 0;
        void Count(int x, int y)
        {
            int i = y * source.Stride + x * ImageData.BytesPerPixel;
            byte[] src = source.Pixels;
            if (src[i + PixelOps.OffsetA] == 0) return;
            if (PixelOps.Luma(src[i + PixelOps.OffsetR], src[i + PixelOps.OffsetG], src[i + PixelOps.OffsetB]) < threshold) dark++;
            else light++;
        }

        for (int x = 0; x < w; x++)
        {
            Count(x, 0);
            Count(x, h - 1);
        }
        for (int y = 0; y < h; y++)
        {
            Count(0, y);
            Count(w - 1, y);
        }
        return dark > light ? ObjectPolarity.LightObjects : ObjectPolarity.DarkObjects;
    }

    /// <summary>Ön plan 255. Saydam pikseller (ör. arka planı kaldırılmış görüntüde) her zaman zemindir.</summary>
    private static byte[] ThresholdMask(ImageData source, int threshold, ObjectPolarity polarity)
    {
        byte[] src = source.Pixels;
        int w = source.Width;
        bool dark = polarity == ObjectPolarity.DarkObjects;
        var mask = new byte[w * source.Height];
        Parallel.For(0, source.Height, y =>
        {
            for (int i = y * w, s = y * source.Stride; i < (y + 1) * w; i++, s += ImageData.BytesPerPixel)
            {
                byte gray = PixelOps.Luma(src[s + PixelOps.OffsetR], src[s + PixelOps.OffsetG], src[s + PixelOps.OffsetB]);
                if ((gray < threshold) == dark && src[s + PixelOps.OffsetA] != 0)
                {
                    mask[i] = On;
                }
            }
        });
        return mask;
    }

    /// <summary>
    /// Görüntü kenarından 4-komşulukla ulaşılamayan zemin pikselleri nesne içi boşluktur; ön plana katılır.
    /// (Nesneler 8-komşulu olduğundan zeminin 4-komşulu gezilmesi gerekir.)
    /// </summary>
    private static void FillHoles(byte[] mask, int w, int h, int[] queue)
    {
        const byte Outside = 1;
        int head = 0, tail = 0;

        void Visit(int index)
        {
            if (mask[index] == 0)
            {
                mask[index] = Outside;
                queue[tail++] = index;
            }
        }

        for (int x = 0; x < w; x++)
        {
            Visit(x);
            Visit((h - 1) * w + x);
        }
        for (int y = 0; y < h; y++)
        {
            Visit(y * w);
            Visit(y * w + w - 1);
        }

        while (head < tail)
        {
            int index = queue[head++];
            int x = index % w;
            if (x > 0) Visit(index - 1);
            if (x < w - 1) Visit(index + 1);
            if (index >= w) Visit(index - w);
            if (index < mask.Length - w) Visit(index + w);
        }

        for (int i = 0; i < mask.Length; i++)
        {
            mask[i] = mask[i] == Outside ? (byte)0 : On;
        }
    }

    /// <summary>
    /// BFS flood fill ile 8-komşulu bağlı bileşenler (satır satır tarama sırasıyla). Her piksel kuyruğa yalnızca bir
    /// kez girdiği için tek bir kuyruk dizisi yeter ve her bileşenin pikselleri onda bitişik kalır.
    /// <paramref name="mask"/> gezilirken silinir (ziyaret edildi işareti).
    /// </summary>
    private static List<Blob> LabelComponents(byte[] mask, int w, int h, int[] queue)
    {
        var blobs = new List<Blob>();
        int tail = 0;

        for (int seed = 0; seed < mask.Length; seed++)
        {
            if (mask[seed] == 0) continue;

            int start = tail, head = tail;
            int x1 = w, y1 = h, x2 = -1, y2 = -1;
            long sumX = 0, sumY = 0;
            mask[seed] = 0;
            queue[tail++] = seed;

            while (head < tail)
            {
                int index = queue[head++];
                int y = Math.DivRem(index, w, out int x);
                x1 = Math.Min(x1, x);
                x2 = Math.Max(x2, x);
                y1 = Math.Min(y1, y);
                y2 = Math.Max(y2, y);
                sumX += x;
                sumY += y;

                for (int ny = Math.Max(0, y - 1); ny <= Math.Min(h - 1, y + 1); ny++)
                {
                    for (int nx = Math.Max(0, x - 1); nx <= Math.Min(w - 1, x + 1); nx++)
                    {
                        int neighbour = ny * w + nx;
                        if (mask[neighbour] != 0)
                        {
                            mask[neighbour] = 0;
                            queue[tail++] = neighbour;
                        }
                    }
                }
            }

            // Dairesellik: alan / ağırlık merkezinden en uzak noktaya kadar olan dairenin alanı (dönmeden etkilenmez).
            int area = tail - start;
            double cx = (double)sumX / area, cy = (double)sumY / area, maxSquared = 0;
            for (int i = start; i < tail; i++)
            {
                double dx = queue[i] % w - cx, dy = queue[i] / w - cy;
                maxSquared = Math.Max(maxSquared, dx * dx + dy * dy);
            }
            double radius = Math.Sqrt(maxSquared) + 0.5; // piksel merkezinden kenarına
            blobs.Add(new Blob(start, tail, x1, y1, x2, y2, cx, cy, area / (Math.PI * radius * radius)));
        }
        return blobs;
    }

    private static (ObjectClass[] Classes, (double Kurus50From, double Lira1From)? Limits) Classify(
        List<Blob> blobs, ObjectClassifier classifier)
    {
        double from25 = 0, from50, from1;
        switch (classifier)
        {
            case NutClassifier nuts:
                return (blobs.Select(b => b.Area >= nuts.SplitArea ? ObjectClass.Walnut : ObjectClass.Hazelnut).ToArray(), null);

            case CoinDiameterClassifier manual:
                from50 = Math.Min(manual.Kurus50From, manual.Lira1From);
                from1 = Math.Max(manual.Kurus50From, manual.Lira1From);
                break;

            case CoinRatioClassifier ratio:
                double largest = blobs.Where(b => b.Circularity >= MinCircularity).Select(b => b.Diameter).DefaultIfEmpty(0).Max();
                if (largest == 0)
                {
                    return (blobs.Select(_ => ObjectClass.Unknown).ToArray(), null);
                }

                double millimetres = ratio.Largest switch
                {
                    ObjectClass.Lira1 => Lira1Mm,
                    ObjectClass.Kurus50 => Kurus50Mm,
                    ObjectClass.Kurus25 => Kurus25Mm,
                    _ => throw new ArgumentOutOfRangeException(nameof(classifier), ratio.Largest, null),
                };
                double pixelsPerMm = largest / millimetres;
                from25 = (Kurus10Mm + Kurus25Mm) / 2 * pixelsPerMm; // daha küçüğü 25 Kr değildir (ör. 10 Kr)
                from50 = (Kurus25Mm + Kurus50Mm) / 2 * pixelsPerMm;
                from1 = (Kurus50Mm + Lira1Mm) / 2 * pixelsPerMm;
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(classifier), classifier, null);
        }

        var classes = blobs.Select(b =>
            b.Circularity < MinCircularity || b.Diameter < from25 ? ObjectClass.Unknown
            : b.Diameter >= from1 ? ObjectClass.Lira1
            : b.Diameter >= from50 ? ObjectClass.Kurus50
            : ObjectClass.Kurus25).ToArray();
        return (classes, (from50, from1));
    }

    /// <summary>
    /// Yazı / tura tahmini: paranın iç dairesindeki (yarıçapın %70'i) ortalama kenar büyüklüğü kabartma yoğunluğudur.
    /// Yoğunluklar iki gruba ayrılır; rakam ve motiflerle dolu yüz (yazı) yoğun, portreli yüz (tura) seyrek kabul edilir.
    /// Gruplar birbirine çok yakınsa paraların hepsi aynı yüzdür.
    /// </summary>
    private static CoinFace?[] EstimateFaces(ImageData source, List<Blob> blobs, ObjectClass[] classes, bool swap)
    {
        int w = source.Width, h = source.Height;
        var (gx, gy) = Gradients(LumaPlane(source), w, h, EdgeKernels.SobelX, EdgeKernels.SobelY, EdgeKernels.SobelNorm);
        float[] magnitude = Magnitude(gx, gy, w, h);

        var coins = new List<(int Index, double Density)>();
        for (int k = 0; k < blobs.Count; k++)
        {
            if (classes[k] == ObjectClass.Unknown) continue;

            var b = blobs[k];
            double cx = (b.X1 + b.X2) / 2.0, cy = (b.Y1 + b.Y2) / 2.0, radius = 0.35 * b.Diameter, sum = 0;
            int count = 0;
            for (int y = Math.Max(0, (int)(cy - radius)); y <= Math.Min(h - 1, (int)(cy + radius)); y++)
            {
                for (int x = Math.Max(0, (int)(cx - radius)); x <= Math.Min(w - 1, (int)(cx + radius)); x++)
                {
                    if (Square(x - cx) + Square(y - cy) > radius * radius) continue;
                    sum += magnitude[y * w + x];
                    count++;
                }
            }
            coins.Add((k, count == 0 ? 0 : sum / count));
        }

        // Kabartma türden türe değiştiği için her para önce kendi türündekilerle karşılaştırılır. Türünde tek kalan veya
        // türü iki gruba ayrılmayan paralar, tüm paraların sınırına göre değerlendirilir.
        var faces = new CoinFace?[blobs.Count];
        double? overall = SplitDensities(coins.Select(c => c.Density));
        foreach (var group in coins.GroupBy(c => classes[c.Index]))
        {
            double split = SplitDensities(group.Select(c => c.Density)) ?? overall ?? double.NegativeInfinity;
            foreach (var (index, density) in group)
            {
                faces[index] = density >= split != swap ? CoinFace.Tails : CoinFace.Heads;
            }
        }
        return faces;
    }

    /// <summary>Değerleri, aradaki varyansı en büyük yapan yerden ikiye böler; belirgin iki grup yoksa null.</summary>
    private static double? SplitDensities(IEnumerable<double> values)
    {
        const double MinRatio = 1.15;
        double[] sorted = values.Order().ToArray();
        double best = 0;
        double? split = null;
        for (int k = 1; k < sorted.Length; k++)
        {
            double low = sorted[..k].Average(), high = sorted[k..].Average();
            double variance = k * (double)(sorted.Length - k) * Square(high - low);
            if (variance > best && high > MinRatio * low)
            {
                best = variance;
                split = (sorted[k - 1] + sorted[k]) / 2;
            }
        }
        return split;
    }

    // =====================================================================
    // Çizim
    // =====================================================================

    /// <summary>Sınıfın çerçeve rengi (sonuç kutusunda "turuncu çerçeve" gibi açıklanır).</summary>
    private static (byte R, byte G, byte B) FrameColor(ObjectClass type) => type switch
    {
        ObjectClass.Walnut or ObjectClass.Kurus50 => (229, 106, 16),  // turuncu
        ObjectClass.Hazelnut or ObjectClass.Kurus25 => (30, 150, 80), // yeşil
        ObjectClass.Lira1 => (62, 99, 221),                           // mavi
        _ => (120, 120, 128),                                         // gri
    };

    /// <summary>Her nesneyi ayrı bir renkle boyar; sınır kutusunu ve numarasını sınıfının rengiyle çizer.</summary>
    private static ImageData DrawObjects(
        ImageData source, IReadOnlyList<DetectedObject> objects, IReadOnlyList<Blob> blobs, int[] queue, bool blackBackground)
    {
        int w = source.Width, h = source.Height;
        var dst = new uint[w * h];
        if (blackBackground)
        {
            dst.AsSpan().Fill(PixelOps.Pack(0, 0, 0, 255));
        }
        else
        {
            MemoryMarshal.Cast<byte, uint>(source.Pixels.AsSpan()).CopyTo(dst);
        }

        uint[] colors = RandomColors(objects.Count);
        for (int k = 0; k < blobs.Count; k++)
        {
            for (int i = blobs[k].Start; i < blobs[k].End; i++)
            {
                dst[queue[i]] = colors[k];
            }
        }

        var (thickness, scale) = MarkerSize(w, h);
        uint white = PixelOps.Pack(255, 255, 255, 255);

        foreach (var o in objects)
        {
            var (r, g, b) = FrameColor(o.Class);
            uint color = PixelOps.Pack(b, g, r, 255);

            DrawFrame(dst, w, h, o.X1, o.Y1, o.X2, o.Y2, thickness, color);
            string text = o.Number.ToString(CultureInfo.InvariantCulture) + o.Face switch
            {
                CoinFace.Tails => " Y",
                CoinFace.Heads => " T",
                _ => "",
            };
            DrawLabel(dst, w, h, text, o.X1 - thickness, o.Y1 - thickness, o.Y1, scale, color, white);
        }
        return FromUints(w, h, dst);
    }

    /// <summary>
    /// Birbirinden farklı rastgele canlı renkler: ton altın oranla ilerler (art arda gelenler uzak düşer), doygunluk ve
    /// parlaklık rastgeledir. Tohum sabittir; böylece sürgü oynatılırken önizlemenin renkleri titremez.
    /// </summary>
    private static uint[] RandomColors(int count)
    {
        var random = new Random(8);
        var used = new HashSet<uint>();
        var colors = new uint[count];
        double hue = random.NextDouble();
        for (int i = 0; i < count; i++)
        {
            do
            {
                hue = (hue + 0.618033988749895) % 1;
                double saturation = 0.55 + 0.45 * random.NextDouble();
                double value = 0.7 + 0.3 * random.NextDouble();

                // HSV → RGB: n = 5, 3, 1 sırasıyla R, G, B kanalını verir.
                byte Channel(int n)
                {
                    double k = (n + hue * 6) % 6;
                    return (byte)Math.Round(255 * value * (1 - saturation * Math.Clamp(Math.Min(k, 4 - k), 0, 1)));
                }
                colors[i] = PixelOps.Pack(Channel(1), Channel(3), Channel(5), 255);
            }
            while (!used.Add(colors[i]));
        }
        return colors;
    }
}
