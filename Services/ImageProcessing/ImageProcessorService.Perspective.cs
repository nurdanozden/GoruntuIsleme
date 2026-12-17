using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Perspektif düzeltme (homografi). Matris hesabı için bkz. <see cref="Homography"/>.</summary>
public sealed partial class ImageProcessorService
{
    public ImageData PerspectiveTransform(ImageData source, PerspectiveOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        Homography.ValidateQuad(options.Source, "Kaynak");
        Homography.ValidateQuad(options.Target, "Hedef");

        // H: kaynak → hedef, H⁻¹: hedef → kaynak. İşaretler, seçilen dörtgenlerin içinde W > 0 olacak şekilde ayarlanır.
        var forward = Homography.FromCorrespondences(options.Source, options.Target)
            .OrientedAt(Homography.Centroid(options.Source));
        var inverse = forward.Inverse().OrientedAt(Homography.Centroid(options.Target));

        return options.Method switch
        {
            PerspectiveMethod.ForwardMapping =>
                PerspectiveForward(source, forward, inverse, options.OutputWidth, options.OutputHeight, options.FillHoles),
            PerspectiveMethod.InverseBilinear =>
                PerspectiveInverse(source, inverse, options.OutputWidth, options.OutputHeight),
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Method, null),
        };
    }

    /// <summary>
    /// (a) İleri eşleme: her kaynak pikselin merkezi H ile hedefe taşınır. Büyütülen bölgelerde bazı hedef
    /// piksellere hiç kaynak düşmez (siyah alias boşlukları); bunlar 3×3 komşuluktaki dolu piksellerin
    /// ortalamasıyla doldurulur.
    /// </summary>
    private static ImageData PerspectiveForward(ImageData source, Homography forward, Homography inverse, int outW, int outH, bool fillHoles)
    {
        int w = source.Width;
        int h = source.Height;
        var result = CreateImage(outW, outH);
        var written = new byte[outW * outH];
        byte[] srcBytes = source.Pixels;
        byte[] dstBytes = result.Pixels;

        Parallel.For(0, h, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan());
            var d = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan());
            double yc = y + 0.5;
            for (int x = 0; x < w; x++)
            {
                if (!forward.TryMap(x + 0.5, yc, out double u, out double v) ||
                    u < 0 || v < 0 || u >= outW || v >= outH)
                {
                    continue;
                }

                int i = (int)v * outW + (int)u;
                d[i] = s[y * w + x];
                written[i] = 1;
            }
        });

        // Boşluk: yazılmamış ama H⁻¹ ile kaynağın içine düşen hedef piksel.
        FillForwardMappingHoles(result, written,
            (u, v) => inverse.TryMap(u, v, out double sx, out double sy) && sx >= 0 && sy >= 0 && sx < w && sy < h,
            fillHoles);
        return result;
    }

    /// <summary>
    /// (b) Ters eşleme: her hedef pikselin merkezi H⁻¹ ile kaynağa götürülür ve en yakın 4 pikselden bilinear
    /// interpolasyonla okunur. Her hedef piksel hesaplandığından boşluk oluşmaz.
    /// </summary>
    private static ImageData PerspectiveInverse(ImageData source, Homography inverse, int outW, int outH)
    {
        int w = source.Width;
        int h = source.Height;
        var result = CreateImage(outW, outH);
        byte[] srcBytes = source.Pixels;
        byte[] dstBytes = result.Pixels;

        Parallel.For(0, outH, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan());
            var d = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan(y * outW * Bpp, outW * Bpp));
            double yc = y + 0.5;
            for (int x = 0; x < outW; x++)
            {
                if (!inverse.TryMap(x + 0.5, yc, out double sx, out double sy))
                {
                    continue;
                }

                double u = sx - 0.5;
                double v = sy - 0.5;
                if (u < -1 || v < -1 || u >= w || v >= h)
                {
                    continue; // kaynağın dışı: şeffaf
                }

                int x0 = (int)Math.Floor(u);
                int y0 = (int)Math.Floor(v);
                d[x] = BlendPremultiplied(
                    At(s, w, h, x0, y0), At(s, w, h, x0 + 1, y0),
                    At(s, w, h, x0, y0 + 1), At(s, w, h, x0 + 1, y0 + 1),
                    u - x0, v - y0);
            }
        });

        return result;
    }
}
