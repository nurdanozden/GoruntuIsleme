using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Gölgeli belge temizleme: zemin ışığı büyük pencereli ortalama ile tahmin edilir, Orijinal − Zemin + 255 ile
/// düzleştirilir (zemin → 255, yazı → koyu), ardından kontrast [0, 255]'e gerilir.
/// </summary>
public sealed partial class ImageProcessorService
{
    public ImageData RemoveShadow(ImageData source, ShadowRemovalOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        int n = options.WindowSize;
        if (n < ShadowRemovalOptions.MinWindow || n > ShadowRemovalOptions.MaxWindow || n % 2 == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Pencere boyutu 3–201 arası tek sayı olmalıdır.");
        }

        var input = options.Output == ShadowOutput.Color ? source : ToGrayscale(source);
        byte[] src = input.Pixels;
        byte[] background = src;
        if (options.StrengthenText)
        {
            // n × n kapama = 3×3 karenin n/2 kez yayılıp n/2 kez aşındırılması.
            for (int i = 0; i < n / 2 * 2; i++)
            {
                background = MorphPass(
                    background, input.Stride, input.Height, ImageData.BytesPerPixel, StructuringElement.Square, erode: i >= n / 2);
            }
        }
        background = BoxMean(background, input.Width, input.Height, n);

        var flat = input.CreateEmptyLike();
        byte[] dst = flat.Pixels;
        Parallel.For(0, input.Height, y =>
        {
            for (int i = y * input.Stride; i < (y + 1) * input.Stride; i += ImageData.BytesPerPixel)
            {
                for (int c = 0; c < 3; c++)
                {
                    int difference = src[i + c] - background[i + c];
                    if (options.StrengthenText)
                    {
                        // Işık çarpımsaldır: aynı mürekkep, zeminin yarı aydınlık olduğu yerde yarısı kadar fark verir.
                        // Alt sınır, neredeyse siyah zeminde sensör gürültüsünün büyütülmesini önler.
                        difference = difference * 255 / Math.Max((int)background[i + c], 32);
                    }
                    dst[i + c] = (byte)Math.Clamp(difference + 255, 0, 255);
                }
                dst[i + PixelOps.OffsetA] = src[i + PixelOps.OffsetA];
            }
        });

        // Normalizasyon: [alt, 255] → [0, 255]. Alt sınır en koyu %0,5'lik dilimdir (tek bir koyu nokta belirlemesin).
        // 155 tavanı, yazısız sayfada kâğıt dokusunun siyaha kadar gerilmesini önler.
        int low = Math.Min(DarkPercentile(flat, 0.005), 155);
        var stretch = PixelOps.BuildLut(v => (int)Math.Round((v - low) * 255.0 / (255 - low)));
        var result = PixelOps.ApplyLut(flat, stretch, stretch, stretch);
        if (options.Output != ShadowOutput.BlackWhite)
        {
            return result;
        }

        int threshold = options.Threshold ?? OtsuThreshold(result) ?? 128;
        return PixelOps.MapLuma(result, PixelOps.BuildLut(v => v >= threshold ? 255 : 0));
    }

    /// <summary>Piksellerin <paramref name="ratio"/> kadarının altında kaldığı gri değer.</summary>
    private static int DarkPercentile(ImageData image, double ratio)
    {
        var histogram = new long[256];
        byte[] src = image.Pixels;
        long count = 0;
        for (int i = 0; i < src.Length; i += ImageData.BytesPerPixel)
        {
            if (src[i + PixelOps.OffsetA] == 0) continue;
            histogram[PixelOps.Luma(src[i + PixelOps.OffsetR], src[i + PixelOps.OffsetG], src[i + PixelOps.OffsetB])]++;
            count++;
        }

        long limit = (long)(count * ratio), seen = 0;
        for (int v = 0; v < 256; v++)
        {
            seen += histogram[v];
            if (seen > limit) return v;
        }
        return 255;
    }

    /// <summary>
    /// n × n ortalama, pencere boyundan bağımsız hızda: pencere yüksekliğindeki sütun toplamları satır ilerledikçe,
    /// bunların toplamı da satır boyunca kaydırılır. Kenarda en yakın piksel tekrarlanır.
    /// </summary>
    private static byte[] BoxMean(byte[] src, int w, int h, int n)
    {
        const int Bpp = ImageData.BytesPerPixel;
        int stride = w * Bpp, radius = n / 2, area = n * n;
        var dst = new byte[src.Length];

        // Satırlar şeritlere bölünür; her şerit kendi sütun toplamlarıyla bağımsız çalışır.
        int strips = Math.Clamp(Math.Min(Environment.ProcessorCount, h / Math.Max(n, 16)), 1, h);
        Parallel.For(0, strips, strip =>
        {
            int from = (int)((long)h * strip / strips), to = (int)((long)h * (strip + 1) / strips);
            var columns = new int[stride];

            void AddRow(int row, int sign)
            {
                int s = Math.Clamp(row, 0, h - 1) * stride;
                for (int i = 0; i < stride; i++) columns[i] += sign * src[s + i];
            }

            for (int k = -radius; k <= radius; k++) AddRow(from + k, 1);

            for (int y = from; y < to; y++)
            {
                for (int c = 0; c < Bpp; c++)
                {
                    int sum = 0;
                    for (int k = -radius; k <= radius; k++) sum += columns[Math.Clamp(k, 0, w - 1) * Bpp + c];
                    for (int x = 0; x < w; x++)
                    {
                        dst[y * stride + x * Bpp + c] = (byte)((sum + area / 2) / area);
                        sum += columns[Math.Min(x + radius + 1, w - 1) * Bpp + c] - columns[Math.Max(x - radius, 0) * Bpp + c];
                    }
                }
                AddRow(y + radius + 1, 1);
                AddRow(y - radius, -1);
            }
        });
        return dst;
    }
}
