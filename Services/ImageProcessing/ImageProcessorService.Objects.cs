using System.Globalization;
using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public sealed partial class ImageProcessorService
{
    private const double Lira1Mm = 26.15, Kurus50Mm = 23.85, Kurus25Mm = 20.5, Kurus10Mm = 18.5;

    private const double MinCircularity = 0.72;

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

            int area = tail - start;
            double cx = (double)sumX / area, cy = (double)sumY / area, maxSquared = 0;
            for (int i = start; i < tail; i++)
            {
                double dx = queue[i] % w - cx, dy = queue[i] / w - cy;
                maxSquared = Math.Max(maxSquared, dx * dx + dy * dy);
            }
            double radius = Math.Sqrt(maxSquared) + 0.5;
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
                from25 = (Kurus10Mm + Kurus25Mm) / 2 * pixelsPerMm;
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

    private static (byte R, byte G, byte B) FrameColor(ObjectClass type) => type switch
    {
        ObjectClass.Walnut or ObjectClass.Kurus50 => (229, 106, 16),
        ObjectClass.Hazelnut or ObjectClass.Kurus25 => (30, 150, 80),
        ObjectClass.Lira1 => (62, 99, 221),
        _ => (120, 120, 128),
    };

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
