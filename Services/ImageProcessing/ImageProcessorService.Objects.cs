using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public sealed partial class ImageProcessorService
{
    private readonly record struct Blob(int Start, int End, int X1, int Y1, int X2, int Y2, double CenterX, double CenterY)
    {
        public int Area => End - Start;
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
            blobs.Add(new Blob(start, tail, x1, y1, x2, y2, (double)sumX / area, (double)sumY / area));
        }
        return blobs;
    }
}
