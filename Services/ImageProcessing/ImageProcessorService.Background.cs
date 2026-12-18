using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Renk anahtarıyla arka plan çıkarma (chroma key) ve yeni arka planla birleştirme.</summary>
public sealed partial class ImageProcessorService
{
    public ImageData RemoveBackground(ImageData source, BackgroundKey key)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(key);

        var result = source.CreateEmptyLike();
        byte[] src = source.Pixels, dst = result.Pixels;
        int limit = key.Tolerance * key.Tolerance;

        Parallel.For(0, source.Height, y =>
        {
            for (int i = y * source.Stride; i < (y + 1) * source.Stride; i += ImageData.BytesPerPixel)
            {
                int db = src[i + PixelOps.OffsetB] - key.B;
                int dg = src[i + PixelOps.OffsetG] - key.G;
                int dr = src[i + PixelOps.OffsetR] - key.R;
                if (dr * dr + dg * dg + db * db > limit)
                {
                    Buffer.BlockCopy(src, i, dst, i, ImageData.BytesPerPixel);
                }
                // Arka plan pikseli 0,0,0,0 kalır: alfa desteklemeyen biçimde kaydedilirse eski zemin geri gelmez.
            }
        });
        return result;
    }

    public ImageData ReplaceBackground(ImageData source, BackgroundKey? key, ImageData background, CompositeFit fit)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(background);

        if (key is null && !HasTransparency(source))
        {
            throw new InvalidOperationException("Önce “Rengi Görüntüden Al” butonuna basın ve görüntüde kaldırılacak zemine tıklayın.");
        }
        var foreground = key is null ? source : RemoveBackground(source, key);

        if (fit == CompositeFit.BackgroundToForeground)
        {
            // Kaplama: hedefle aynı en-boy oranındaki en büyük orta bölge alınıp hedef boyuta getirilir.
            double cover = Math.Max((double)source.Width / background.Width, (double)source.Height / background.Height);
            double rw = source.Width / cover, rh = source.Height / cover;
            var backdrop = Resample(background, (background.Width - rw) / 2, (background.Height - rh) / 2, rw, rh, source.Width, source.Height);
            return DrawOver(backdrop, foreground, 0, 0);
        }

        double contain = Math.Min((double)background.Width / source.Width, (double)background.Height / source.Height);
        int w = Math.Clamp((int)Math.Round(source.Width * contain), 1, background.Width);
        int h = Math.Clamp((int)Math.Round(source.Height * contain), 1, background.Height);
        var subject = Resample(foreground, 0, 0, source.Width, source.Height, w, h);
        return DrawOver(background.Clone(), subject, (background.Width - w) / 2, background.Height - h);
    }

    private static bool HasTransparency(ImageData image)
    {
        for (int i = PixelOps.OffsetA; i < image.Pixels.Length; i += ImageData.BytesPerPixel)
        {
            if (image.Pixels[i] < 255) return true;
        }
        return false;
    }

    /// <summary>
    /// <paramref name="top"/> görüntüsünü alfa karışımıyla <paramref name="canvas"/> üzerine (yerinde) çizer ve
    /// tuvali döndürür.
    /// </summary>
    private static ImageData DrawOver(ImageData canvas, ImageData top, int left, int upper)
    {
        byte[] dst = canvas.Pixels, src = top.Pixels;
        Parallel.For(0, top.Height, y =>
        {
            int s = y * top.Stride, d = (y + upper) * canvas.Stride + left * ImageData.BytesPerPixel;
            for (int x = 0; x < top.Width; x++, s += ImageData.BytesPerPixel, d += ImageData.BytesPerPixel)
            {
                float a = src[s + PixelOps.OffsetA] / 255f;
                if (a == 0) continue;

                float b = dst[d + PixelOps.OffsetA] / 255f * (1 - a);
                float alpha = a + b;
                for (int c = 0; c < 3; c++)
                {
                    dst[d + c] = ToByte((src[s + c] * a + dst[d + c] * b) / alpha);
                }
                dst[d + PixelOps.OffsetA] = ToByte(alpha * 255);
            }
        });
        return canvas;
    }

    /// <summary>
    /// Kaynağın (rx, ry, rw, rh) bölgesini w × h boyutuna getirir. Üçgen çekirdek büyütmede bilinear'a eşittir;
    /// küçültmede oranla genişleyip aradaki tüm pikselleri ortalar (piksel atlama bozulması olmaz).
    /// </summary>
    private static ImageData Resample(ImageData source, double rx, double ry, double rw, double rh, int w, int h)
    {
        var (xStart, xWeights) = ResampleWeights(source.Width, rx, rw, w);
        var (yStart, yWeights) = ResampleWeights(source.Height, ry, rh, h);
        byte[] src = source.Pixels;
        var dst = new byte[w * h * ImageData.BytesPerPixel];

        Parallel.For(0, h, y =>
        {
            float[] wy = yWeights[y];
            for (int x = 0; x < w; x++)
            {
                float[] wx = xWeights[x];
                float b = 0, g = 0, r = 0, a = 0; // renkler alfayla çarpılı toplanır: saydam piksel kenara renk sızdırmaz
                for (int j = 0; j < wy.Length; j++)
                {
                    int s = (yStart[y] + j) * source.Stride + xStart[x] * ImageData.BytesPerPixel;
                    for (int i = 0; i < wx.Length; i++, s += ImageData.BytesPerPixel)
                    {
                        float weight = wy[j] * wx[i] * src[s + PixelOps.OffsetA];
                        a += weight;
                        b += weight * src[s + PixelOps.OffsetB];
                        g += weight * src[s + PixelOps.OffsetG];
                        r += weight * src[s + PixelOps.OffsetR];
                    }
                }

                byte alpha = ToByte(a);
                if (alpha == 0) continue;
                int d = (y * w + x) * ImageData.BytesPerPixel;
                dst[d + PixelOps.OffsetB] = ToByte(b / a);
                dst[d + PixelOps.OffsetG] = ToByte(g / a);
                dst[d + PixelOps.OffsetR] = ToByte(r / a);
                dst[d + PixelOps.OffsetA] = alpha;
            }
        });
        return new ImageData(w, h, dst);
    }

    /// <summary>Bir eksende her hedef piksel için ilk kaynak indeksi ve toplamı 1 olan ağırlıklar.</summary>
    private static (int[] Start, float[][] Weights) ResampleWeights(int sourceSize, double origin, double length, int size)
    {
        double ratio = length / size, support = Math.Max(1, ratio);
        var start = new int[size];
        var weights = new float[size][];
        for (int i = 0; i < size; i++)
        {
            double center = origin + (i + 0.5) * ratio - 0.5;
            int from = Math.Clamp((int)Math.Ceiling(center - support), 0, sourceSize - 1);
            int to = Math.Clamp((int)Math.Floor(center + support), from, sourceSize - 1);
            var row = new float[to - from + 1];
            double total = 0;
            for (int k = 0; k < row.Length; k++)
            {
                double weight = Math.Max(0, 1 - Math.Abs(from + k - center) / support);
                row[k] = (float)weight;
                total += weight;
            }
            for (int k = 0; k < row.Length; k++)
            {
                row[k] = total > 0 ? (float)(row[k] / total) : 1f / row.Length;
            }
            start[i] = from;
            weights[i] = row;
        }
        return (start, weights);
    }
}
