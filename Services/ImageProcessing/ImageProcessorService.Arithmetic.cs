using System.Globalization;
using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// İki görüntü aritmetiği: toplama / harmanlama ve mutlak farkla hareket algılama. İkinci görüntü birincinin boyutuna
/// getirilir. Saydam pikseller siyah (0) sayılır: kanal değeri alfayla çarpılarak okunur.
/// </summary>
public sealed partial class ImageProcessorService
{
    public ImageData ResizeTo(ImageData source, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source.Width == width && source.Height == height
            ? source
            : Resample(source, 0, 0, source.Width, source.Height, width, height);
    }

    // =====================================================================
    // Toplama
    // =====================================================================

    public AdditionResult AddImages(ImageData first, ImageData second, AdditionOptions options)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        ArgumentNullException.ThrowIfNull(options);

        int w = first.Width, h = first.Height;
        second = ResizeTo(second, w, h);
        double avg1 = MeanLuma(first), avg2 = MeanLuma(second);

        var (alpha, beta) = options.Mode switch
        {
            AdditionMode.Weighted => (options.Alpha, options.Beta),

            // Her görüntü diğerinin parlaklık payı kadar ağırlık alır: α·avg1 = β·avg2 ve α + β = 1.
            // Böylece ikisi sonuca eşit parlaklık katar ve toplam 255'i aşamaz.
            AdditionMode.BrightnessBalanced => avg1 + avg2 > 0
                ? (avg2 / (avg1 + avg2), avg1 / (avg1 + avg2))
                : (0.5, 0.5),

            AdditionMode.Normalized => (1.0, 1.0),
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Mode, null),
        };

        // 1. geçiş: kırpılmamış toplamın en küçük / en büyük değeri ve 255'i aşan değer sayısı.
        byte[] p1 = first.Pixels, p2 = second.Pixels;
        int stride = first.Stride;
        float a = (float)alpha, b = (float)beta;
        var rows = new (float Min, float Max, long Clipped)[h];
        Parallel.For(0, h, y =>
        {
            float min = float.MaxValue, max = float.MinValue;
            long clipped = 0;
            for (int i = y * stride; i < (y + 1) * stride; i += ImageData.BytesPerPixel)
            {
                for (int c = 0; c < 3; c++)
                {
                    float sum = a * OverBlack(p1, i, c) + b * OverBlack(p2, i, c);
                    min = Math.Min(min, sum);
                    max = Math.Max(max, sum);
                    if (sum >= 255.5f) clipped++;
                }
            }
            rows[y] = (min, max, clipped);
        });
        float low = rows.Min(r => r.Min), high = rows.Max(r => r.Max);

        // 2. geçiş: kırpma veya min-max. Tüm kanallarda aynı min ve max kullanılır, renk dengesi bozulmaz.
        bool normalize = options.Mode == AdditionMode.Normalized && high > low;
        float offset = normalize ? low : 0, scale = normalize ? 255f / (high - low) : 1;
        var result = first.CreateEmptyLike();
        byte[] dst = result.Pixels;
        Parallel.For(0, h, y =>
        {
            for (int i = y * stride; i < (y + 1) * stride; i += ImageData.BytesPerPixel)
            {
                for (int c = 0; c < 3; c++)
                {
                    dst[i + c] = ToByte((a * OverBlack(p1, i, c) + b * OverBlack(p2, i, c) - offset) * scale);
                }
                dst[i + PixelOps.OffsetA] = 255;
            }
        });

        double clippedRatio = normalize ? 0 : rows.Sum(r => r.Clipped) / (3.0 * w * h);
        return new AdditionResult(result, alpha, beta, avg1, avg2, low, high, clippedRatio);
    }

    /// <summary>Kanalın siyah zemin üzerindeki değeri (opak pikselde kendisi).</summary>
    private static int OverBlack(byte[] pixels, int pixel, int channel)
    {
        int alpha = pixels[pixel + PixelOps.OffsetA];
        return alpha == 255 ? pixels[pixel + channel] : (pixels[pixel + channel] * alpha + 127) / 255;
    }

    /// <summary>Ortalama parlaklık (luminans), 0–255.</summary>
    private static double MeanLuma(ImageData image)
    {
        byte[] src = image.Pixels;
        var sums = new long[image.Height];
        Parallel.For(0, image.Height, y =>
        {
            long sum = 0;
            for (int i = y * image.Stride; i < (y + 1) * image.Stride; i += ImageData.BytesPerPixel)
            {
                sum += PixelOps.Luma(
                    (byte)OverBlack(src, i, PixelOps.OffsetR),
                    (byte)OverBlack(src, i, PixelOps.OffsetG),
                    (byte)OverBlack(src, i, PixelOps.OffsetB));
            }
            sums[y] = sum;
        });
        return sums.Sum() / ((double)image.Width * image.Height);
    }

    // =====================================================================
    // Çıkarma ve hareket algılama
    // =====================================================================

    public MotionResult DetectMotion(ImageData source, ImageData reference, MotionOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        reference = ResizeTo(reference, w, h);

        // |P1 − P2| kanal başına alınır; karar en çok değişen kanala göre verilir. Yalnız griye bakılsaydı
        // parlaklığı zemine yakın ama rengi farklı nesneler kaçardı.
        byte[] p1 = source.Pixels, p2 = reference.Pixels;
        var mask = new byte[w * h];
        var difference = options.View == MotionView.Difference ? source.CreateEmptyLike() : null;
        var changed = new int[h];
        Parallel.For(0, h, y =>
        {
            for (int i = y * w, s = y * source.Stride; i < (y + 1) * w; i++, s += ImageData.BytesPerPixel)
            {
                int largest = 0;
                for (int c = 0; c < 3; c++)
                {
                    int d = Math.Abs(OverBlack(p1, s, c) - OverBlack(p2, s, c));
                    largest = Math.Max(largest, d);
                    if (difference is not null) difference.Pixels[s + c] = (byte)d;
                }
                if (difference is not null) difference.Pixels[s + PixelOps.OffsetA] = 255;
                if (largest > options.Threshold)
                {
                    mask[i] = On;
                    changed[y]++;
                }
            }
        });

        if (options.Opening is { } element)
        {
            mask = Morph(mask, w, h, 1, element, MorphologyOperation.Opening);
        }

        var queue = new int[w * h];
        var blobs = LabelComponents(mask, w, h, queue);
        int total = blobs.Count;
        blobs.RemoveAll(b => b.Area < options.MinArea);
        if (options.IgnoreScattered)
        {
            blobs.RemoveAll(b => b.Area < 0.2 * (b.X2 - b.X1 + 1) * (b.Y2 - b.Y1 + 1));
        }

        // Piksel indeksleri 0 … W−1 olduğundan görüntünün tam ortası (W − 1) / 2'dir.
        double midX = (w - 1) / 2.0, midY = (h - 1) / 2.0;
        var targets = blobs
            .OrderByDescending(b => b.Area)
            .Select((b, i) => new MotionTarget(
                i + 1, b.Area, b.X1, b.Y1, b.X2, b.Y2, b.CenterX, b.CenterY, b.CenterX - midX, b.CenterY - midY))
            .ToList();

        var image = options.View switch
        {
            MotionView.Marked => DrawTargets(source, targets, options.DrawDeviation),
            MotionView.Difference => difference!,
            MotionView.Mask => DrawMask(w, h, blobs, queue),
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.View, null),
        };
        return new MotionResult(image, targets, total - blobs.Count, changed.Sum() / ((double)w * h));
    }

    public (ImageData Image, double Zoom) ZoomToTarget(ImageData source, MotionTarget target, double margin)
    {
        const double MaxZoom = 8;
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        int mx = (int)Math.Round(target.Width * margin), my = (int)Math.Round(target.Height * margin);
        var area = new PixelRect(target.X1 - mx, target.Y1 - my, target.Width + 2 * mx, target.Height + 2 * my)
            .ClampTo(source.Width, source.Height);

        // Görüntü paneli küçük resimleri büyütmez; kırpılan alan en fazla ana görüntünün boyutuna kadar büyütülür.
        double zoom = Math.Clamp(Math.Min((double)source.Width / area.Width, (double)source.Height / area.Height), 1, MaxZoom);
        int w = Math.Max(1, (int)Math.Round(area.Width * zoom)), h = Math.Max(1, (int)Math.Round(area.Height * zoom));
        var crop = Crop(source, area.X, area.Y, area.Width, area.Height);
        return (ResizeTo(crop, w, h), zoom);
    }

    private static ImageData DrawMask(int w, int h, IReadOnlyList<Blob> blobs, int[] queue)
    {
        var dst = new uint[w * h];
        dst.AsSpan().Fill(PixelOps.Pack(0, 0, 0, 255));
        foreach (var blob in blobs)
        {
            for (int i = blob.Start; i < blob.End; i++)
            {
                dst[queue[i]] = uint.MaxValue;
            }
        }
        return FromUints(w, h, dst);
    }

    /// <summary>Her hedefe sınır kutusu, ağırlık merkezine kırmızı + (artikel) ve "No dx dy" etiketi çizer.</summary>
    private static ImageData DrawTargets(ImageData source, IReadOnlyList<MotionTarget> targets, bool drawDeviation)
    {
        int w = source.Width, h = source.Height;
        uint[] dst = MemoryMarshal.Cast<byte, uint>(source.Pixels.AsSpan()).ToArray();
        var (thickness, scale) = MarkerSize(w, h);
        thickness = Math.Max(2, thickness); // ince çizgi fotoğraf dokusunda kaybolur
        int half = thickness / 2;
        uint red = PixelOps.Pack(0, 0, 255, 255), blue = PixelOps.Pack(255, 120, 0, 255), white = uint.MaxValue;

        void Bars(int x, int y, int reach, int halfWidth, uint color)
        {
            FillRect(dst, w, h, x - reach, y - halfWidth, x + reach + 1, y + halfWidth + 1, color);
            FillRect(dst, w, h, x - halfWidth, y - reach, x + halfWidth + 1, y + reach + 1, color);
        }

        // Beyaz dış hat artının her zeminde seçilmesini sağlar.
        void Cross(int x, int y, int arm, uint color)
        {
            Bars(x, y, arm + 1, half + 1, white);
            Bars(x, y, arm, half, color);
        }

        foreach (var t in targets)
        {
            DrawFrame(dst, w, h, t.X1, t.Y1, t.X2, t.Y2, thickness, red);
        }

        if (drawDeviation && targets.Count > 0)
        {
            // Ortadan ana hedefe önce yatay (dx), sonra dikey (dy) parça: sapma doğrudan okunur.
            int mx = (w - 1) / 2, my = (h - 1) / 2;
            int tx = (int)Math.Round(targets[0].CenterX), ty = (int)Math.Round(targets[0].CenterY);
            FillRect(dst, w, h, Math.Min(mx, tx) - half, my - half, Math.Max(mx, tx) + half + 1, my + half + 1, blue);
            FillRect(dst, w, h, tx - half, Math.Min(my, ty) - half, tx + half + 1, Math.Max(my, ty) + half + 1, blue);
            Cross(mx, my, 4 * thickness, blue);
        }

        foreach (var t in targets)
        {
            int arm = Math.Clamp(Math.Min(t.Width, t.Height) / 4, 4 * thickness, 14 * thickness);
            Cross((int)Math.Round(t.CenterX), (int)Math.Round(t.CenterY), arm, red);
        }

        foreach (var t in targets)
        {
            string text = string.Create(CultureInfo.InvariantCulture, $"{t.Number} dx{t.DeltaX:+0;-0;0} dy{t.DeltaY:+0;-0;0}");
            DrawLabel(dst, w, h, text, t.X1 - thickness, t.Y1 - thickness, t.Y1, scale, red, white);
        }
        return FromUints(w, h, dst);
    }
}
