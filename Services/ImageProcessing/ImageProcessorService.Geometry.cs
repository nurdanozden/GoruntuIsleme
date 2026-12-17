using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Geometrik (afin) dönüşümler: taşıma, aynalama, eğme, ölçekleme, kırpma ve döndürme.
/// </summary>
/// <remarks>
/// Koordinat kuralı: (x, y) pikseli sürekli düzlemde [x, x+1) × [y, y+1) karesini kaplar, merkezi (x + 0.5, y + 0.5)'tir;
/// y ekseni aşağı doğru artar. Ters eşlemede her HEDEF pikselin merkezi kaynağa geri götürülür, böylece
/// hedefte boşluk (alias) oluşmaz. Görüntü dışına düşen alanlar şeffaf (alfa = 0) bırakılır.
/// </remarks>
public sealed partial class ImageProcessorService
{
    private const int Bpp = ImageData.BytesPerPixel;

    /// <summary>Tek kenarda izin verilen en büyük piksel sayısı.</summary>
    private const int MaxDimension = 30_000;

    /// <summary>Sonuç görüntüde izin verilen en fazla piksel (~320 MB BGRA); bellek taşmasını önler.</summary>
    private const long MaxPixelCount = 80_000_000;

    // =====================================================================
    // Taşıma
    // =====================================================================

    public ImageData Translate(ImageData source, int dx, int dy)
    {
        ArgumentNullException.ThrowIfNull(source);

        // x' = x + dx, y' = y + dy. Boyut korunur; dışarı taşan kısım kesilir, açılan alan şeffaf kalır.
        int w = source.Width;
        int h = source.Height;
        var result = source.CreateEmptyLike();

        int x0 = Math.Max(0, dx);
        int x1 = Math.Min(w, w + dx);
        if (x1 <= x0)
        {
            return result;
        }

        int rowBytes = (x1 - x0) * Bpp;
        byte[] src = source.Pixels;
        byte[] dst = result.Pixels;
        Parallel.For(Math.Max(0, dy), Math.Min(h, h + dy), y =>
        {
            int sy = y - dy;
            Buffer.BlockCopy(src, (sy * w + (x0 - dx)) * Bpp, dst, (y * w + x0) * Bpp, rowBytes);
        });

        return result;
    }

    // =====================================================================
    // Aynalama
    // =====================================================================

    public ImageData FlipHorizontal(ImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);

        // x' = (W − 1) − x
        int w = source.Width;
        int stride = source.Stride;
        var result = source.CreateEmptyLike();
        byte[] src = source.Pixels;
        byte[] dst = result.Pixels;

        Parallel.For(0, source.Height, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(src.AsSpan(y * stride, stride));
            var d = MemoryMarshal.Cast<byte, uint>(dst.AsSpan(y * stride, stride));
            for (int x = 0; x < w; x++)
            {
                d[x] = s[w - 1 - x];
            }
        });

        return result;
    }

    public ImageData FlipVertical(ImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);

        // y' = (H − 1) − y : satırlar ters sırayla kopyalanır.
        int h = source.Height;
        int stride = source.Stride;
        var result = source.CreateEmptyLike();
        byte[] src = source.Pixels;
        byte[] dst = result.Pixels;

        Parallel.For(0, h, y => Buffer.BlockCopy(src, (h - 1 - y) * stride, dst, y * stride, stride));
        return result;
    }

    public ImageData ReflectAcrossLine(ImageData source, PointD a, PointD b)
    {
        ArgumentNullException.ThrowIfNull(source);

        double x1 = a.X, y1 = a.Y, x2 = b.X, y2 = b.Y;
        if (Math.Abs(x2 - x1) < 1e-9 && Math.Abs(y2 - y1) < 1e-9)
        {
            throw new ArgumentException("Eksen için iki farklı nokta gerekir.");
        }

        // Doğrunun açısı ve birim normali n = (sin θ, −cos θ).
        double theta = Math.Atan2(y2 - y1, x2 - x1);
        double sin = Math.Sin(theta);
        double cos = Math.Cos(theta);

        int w = source.Width;
        int h = source.Height;
        var result = source.CreateEmptyLike();
        byte[] srcBytes = source.Pixels;
        byte[] dstBytes = result.Pixels;

        // Yansıma kendi kendisinin tersidir (iki kez yansıtınca nokta yerine döner). Bu yüzden aynı formülü
        // her HEDEF piksele uygulayıp kaynağı okumak (ters eşleme) ileri eşlemeyle aynı sonucu verir, boşluk bırakmaz.
        Parallel.For(0, h, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan());
            var d = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan());
            double py = y + 0.5;
            int row = y * w;

            for (int x = 0; x < w; x++)
            {
                double px = x + 0.5;
                double delta = (px - x1) * sin - (py - y1) * cos;   // doğruya işaretli uzaklık
                double xNew = px + 2 * delta * (-sin);
                double yNew = py + 2 * delta * cos;

                int sx = (int)Math.Floor(xNew);
                int sy = (int)Math.Floor(yNew);
                if ((uint)sx < (uint)w && (uint)sy < (uint)h)
                {
                    d[row + x] = s[sy * w + sx];
                }
            }
        });

        return result;
    }

    // =====================================================================
    // Eğme (Shearing)
    // =====================================================================

    public ImageData Shear(ImageData source, double shX, double shY, bool expandCanvas, Interpolation interpolation)
    {
        ArgumentNullException.ThrowIfNull(source);

        // İleri: x' = x + shX · y,  y' = y + shY · x   →   M = [[1, shX], [shY, 1]]
        double det = 1 - shX * shY;
        if (Math.Abs(det) < 1e-6)
        {
            throw new ArgumentException(
                "shX × shY = 1 olduğunda eğme dönüşümü tersinir değildir (görüntü bir çizgiye çöker). Değerlerden birini değiştirin.");
        }

        int w = source.Width;
        int h = source.Height;
        double ox = 0, oy = 0;
        int outW = w, outH = h;

        if (expandCanvas)
        {
            // Dört köşenin eğilmiş konumlarını içine alan kutu: hiçbir piksel kesilmez.
            PointD[] corners =
            [
                new(0, 0), new(w, 0), new(0, h), new(w, h),
            ];
            (ox, oy, outW, outH) = BoundingBox(corners.Select(p => new PointD(p.X + shX * p.Y, p.Y + shY * p.X)));
        }

        // Ters: M⁻¹ = 1/det · [[1, −shX], [−shY, 1]]
        var inverse = new Affine(1 / det, -shX / det, -shY / det, 1 / det, 0, 0).WithInputOffset(ox, oy);
        return Warp(source, outW, outH, inverse, interpolation, EdgeMode.Transparent);
    }

    // =====================================================================
    // Ölçekleme
    // =====================================================================

    public ImageData Scale(ImageData source, double scaleX, double scaleY, Interpolation interpolation)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!(scaleX > 0) || !(scaleY > 0) || !double.IsFinite(scaleX) || !double.IsFinite(scaleY))
        {
            throw new ArgumentOutOfRangeException(nameof(scaleX), "Ölçek çarpanları pozitif olmalıdır.");
        }

        int outW = Math.Max(1, (int)Math.Round(source.Width * scaleX));
        int outH = Math.Max(1, (int)Math.Round(source.Height * scaleY));

        // Yuvarlama sonrası gerçek oranlar kullanılır; böylece görüntünün kenarları tam hizalanır.
        // Ters eşleme: x_kaynak = x_hedef · (W / W'), y_kaynak = y_hedef · (H / H')
        // En yakın komşu → büyütmede her kaynak piksel blok olarak tekrarlanır (alias/merdiven).
        // Bilinear       → 4 komşunun ağırlıklı ortalaması ile geçişler yumuşar.
        var inverse = new Affine((double)source.Width / outW, 0, 0, (double)source.Height / outH, 0, 0);
        return Warp(source, outW, outH, inverse, interpolation, EdgeMode.Clamp);
    }

    // =====================================================================
    // Kırpma
    // =====================================================================

    public ImageData Crop(ImageData source, int x, int y, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(source);

        int x0 = Math.Clamp(x, 0, source.Width);
        int y0 = Math.Clamp(y, 0, source.Height);
        int x1 = Math.Clamp(x + width, 0, source.Width);
        int y1 = Math.Clamp(y + height, 0, source.Height);
        if (x1 - x0 < 1 || y1 - y0 < 1)
        {
            throw new ArgumentException("Kırpma alanı boş veya tamamen görüntünün dışında.");
        }

        return CropPadded(source, x0, y0, x1 - x0, y1 - y0);
    }

    // =====================================================================
    // Döndürme
    // =====================================================================

    public ImageData Rotate(ImageData source, RotationOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        if (!double.IsFinite(options.AngleDegrees))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Açı geçerli bir sayı olmalıdır.");
        }

        var center = options.Center ?? new PointD(source.Width / 2.0, source.Height / 2.0);
        return options.Method switch
        {
            RotationMethod.ForwardMapping => RotateForward(source, options.AngleDegrees, center, options.FitCanvas, options.FillHoles),
            RotationMethod.InverseBilinear => RotateInverse(source, options.AngleDegrees, center, options.FitCanvas),
            RotationMethod.ThreeShear => RotateThreeShear(source, options.AngleDegrees, center, options.FitCanvas),
            _ => throw new ArgumentOutOfRangeException(nameof(options), options.Method, null),
        };
    }

    /// <summary>
    /// (a) İleri eşleme: her KAYNAK pikselin merkezi döndürülüp hedefte düştüğü piksele yazılır.
    /// Yuvarlama nedeniyle bazı hedef piksellere hiç değer gelmez (alias boşlukları); bunlar komşu
    /// piksellerin ortalamasıyla doldurulur.
    /// </summary>
    private static ImageData RotateForward(ImageData source, double angle, PointD center, bool fit, bool fillHoles)
    {
        int w = source.Width;
        int h = source.Height;
        var (ox, oy, outW, outH) = RotationCanvas(w, h, center, angle, fit);
        var forward = RotationForward(center, angle, ox, oy);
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
                var (X, Y) = forward.Map(x + 0.5, yc);
                int dx = (int)Math.Floor(X);
                int dy = (int)Math.Floor(Y);
                if ((uint)dx < (uint)outW && (uint)dy < (uint)outH)
                {
                    int i = dy * outW + dx;
                    d[i] = s[y * w + x];
                    written[i] = 1;
                }
            }
        });

        var inverse = RotationInverse(center, angle, ox, oy);
        FillForwardMappingHoles(result, written, (u, v) =>
        {
            var (sx, sy) = inverse.Map(u, v);
            return sx >= 0 && sy >= 0 && sx < w && sy < h;
        }, fillHoles);
        return result;
    }

    /// <summary>(b) Ters eşleme + bilinear: her hedef piksel kaynaktan interpolasyonla okunur, boşluk oluşmaz.</summary>
    private static ImageData RotateInverse(ImageData source, double angle, PointD center, bool fit)
    {
        var (ox, oy, outW, outH) = RotationCanvas(source.Width, source.Height, center, angle, fit);
        return Warp(source, outW, outH, RotationInverse(center, angle, ox, oy), Interpolation.Bilinear, EdgeMode.Transparent);
    }

    /// <summary>
    /// (c) 3 adımlı kaydırma (Paeth): R(θ) = Sx(α) · Sy(β) · Sx(α), α = tan(θ/2), β = −sin θ.
    /// Her adım yalnızca satırları (yatay) veya sütunları (dikey) kaydırır; bu yüzden boşluk oluşmaz.
    /// tan(θ/2) büyük açılarda patladığından önce 90°'nin katları kayıpsız indeks dönüşümüyle yapılır,
    /// kalan [−45°, 45°] açı üç kaydırmayla döndürülür.
    /// </summary>
    private static ImageData RotateThreeShear(ImageData source, double angle, PointD center, bool fit)
    {
        int w = source.Width;
        int h = source.Height;

        int quarterTurns = (int)Math.Round(angle / 90.0);
        double residual = angle - quarterTurns * 90.0;
        int q = ((quarterTurns % 4) + 4) % 4;

        // (ox, oy): döndürme merkezinin o anki ara görüntüdeki konumu.
        ImageData image = source;
        double ox = center.X;
        double oy = center.Y;
        for (int i = 0; i < q; i++)
        {
            (image, ox, oy) = Rotate90Ccw(image, ox, oy);
        }

        if (Math.Abs(residual) > 1e-9)
        {
            double t = residual * Math.PI / 180.0;
            double alpha = Math.Tan(t / 2);
            double beta = -Math.Sin(t);

            (image, ox) = ShearRows(image, alpha, ox, oy);     // 1) yatay:  x' = x + α (y − cy)
            (image, oy) = ShearColumns(image, beta, ox, oy);   // 2) dikey:  y' = y + β (x − cx)
            (image, ox) = ShearRows(image, alpha, ox, oy);     // 3) yatay:  x' = x + α (y − cy)
        }

        if (fit)
        {
            // Döndürülmüş orijinal çerçevenin son ara görüntüdeki sınır kutusu.
            var frame = GeometryMath.RotatedFrame(w, h, center, angle)
                .Select(p => new PointD(p.X - center.X + ox, p.Y - center.Y + oy))
                .ToArray();
            int x0 = (int)Math.Floor(frame.Min(p => p.X) + 1e-6);
            int y0 = (int)Math.Floor(frame.Min(p => p.Y) + 1e-6);
            int x1 = (int)Math.Ceiling(frame.Max(p => p.X) - 1e-6);
            int y1 = (int)Math.Ceiling(frame.Max(p => p.Y) - 1e-6);
            return CropPadded(image, x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0));
        }

        // Orijinal çerçeve: merkez, kaynaktaki yerine gelecek şekilde W × H kesilir.
        return CropPadded(image, (int)Math.Round(ox - center.X), (int)Math.Round(oy - center.Y), w, h);
    }

    /// <summary>Kayıpsız 90° saat yönü tersi döndürme: (x, y) → (y, W − 1 − x).</summary>
    private static (ImageData Image, double Ox, double Oy) Rotate90Ccw(ImageData source, double ox, double oy)
    {
        int w = source.Width;
        int outW = source.Height;
        int outH = w;
        var result = CreateImage(outW, outH);
        byte[] srcBytes = source.Pixels;
        byte[] dstBytes = result.Pixels;

        Parallel.For(0, outH, yd =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan());
            var d = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan());
            int sx = w - 1 - yd;
            int row = yd * outW;
            for (int xd = 0; xd < outW; xd++)
            {
                d[row + xd] = s[xd * w + sx];
            }
        });

        return (result, oy, w - ox);
    }

    /// <summary>
    /// Yatay kaydırma: her satır α · (y − oy) kadar kaydırılır (alt piksel kısmı doğrusal interpolasyonla).
    /// Tuval, hiçbir piksel kesilmeyecek kadar genişletilir; merkezin yeni x konumu döndürülür.
    /// </summary>
    private static (ImageData Image, double Ox) ShearRows(ImageData source, double alpha, double ox, double oy)
    {
        int w = source.Width;
        int h = source.Height;
        double s0 = alpha * (0 - oy);
        double s1 = alpha * (h - oy);
        int tx = -(int)Math.Floor(Math.Min(s0, s1));          // tamsayı öteleme: merkez ızgaraya hizalı kalır
        int outW = Math.Max(1, (int)Math.Ceiling(w + Math.Max(s0, s1) + tx - 1e-9));

        var result = CreateImage(outW, h);
        byte[] srcBytes = source.Pixels;
        byte[] dstBytes = result.Pixels;

        Parallel.For(0, h, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan(y * w * Bpp, w * Bpp));
            var d = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan(y * outW * Bpp, outW * Bpp));
            double shift = alpha * (y + 0.5 - oy) + tx;
            for (int xd = 0; xd < outW; xd++)
            {
                double u = xd - shift;                         // kaynak satırdaki piksel-merkezli konum
                int i0 = (int)Math.Floor(u);
                if (i0 < -1 || i0 >= w)
                {
                    continue;
                }

                uint p0 = i0 >= 0 ? s[i0] : 0u;
                uint p1 = i0 + 1 < w ? s[i0 + 1] : 0u;
                d[xd] = BlendPremultiplied(p0, p1, 0u, 0u, u - i0, 0);
            }
        });

        return (result, ox + tx);
    }

    /// <summary>Dikey kaydırma: her sütun β · (x − ox) kadar kaydırılır; merkezin yeni y konumu döndürülür.</summary>
    private static (ImageData Image, double Oy) ShearColumns(ImageData source, double beta, double ox, double oy)
    {
        int w = source.Width;
        int h = source.Height;
        double s0 = beta * (0 - ox);
        double s1 = beta * (w - ox);
        int ty = -(int)Math.Floor(Math.Min(s0, s1));
        int outH = Math.Max(1, (int)Math.Ceiling(h + Math.Max(s0, s1) + ty - 1e-9));

        var shifts = new double[w];
        for (int x = 0; x < w; x++)
        {
            shifts[x] = beta * (x + 0.5 - ox) + ty;
        }

        var result = CreateImage(w, outH);
        byte[] srcBytes = source.Pixels;
        byte[] dstBytes = result.Pixels;

        Parallel.For(0, outH, yd =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan());
            var d = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan(yd * w * Bpp, w * Bpp));
            for (int x = 0; x < w; x++)
            {
                double v = yd - shifts[x];
                int j0 = (int)Math.Floor(v);
                if (j0 < -1 || j0 >= h)
                {
                    continue;
                }

                uint p0 = j0 >= 0 ? s[j0 * w + x] : 0u;
                uint p1 = j0 + 1 < h ? s[(j0 + 1) * w + x] : 0u;
                d[x] = BlendPremultiplied(p0, p1, 0u, 0u, v - j0, 0);
            }
        });

        return (result, oy + ty);
    }

    /// <summary>
    /// İleri eşleme sonrası alias boşluklarını bulur ve doldurur.
    /// Boşluk: hiç yazılmamış AMA <paramref name="insideFootprint"/> testine göre dönüştürülen görüntünün ayak
    /// izinde kalan hedef pikseldir (ters eşlemeyle kaynağın içine düşer); ayak izi dışı şeffaf arka plandır.
    /// Doldurma: her boşluk, 3×3 komşuluğundaki DOLU piksellerin R, G, B (ve alfa) ortalamasını alır. Büyütülen
    /// bölgelerde boşluklar birkaç piksel genişliğinde olabileceğinden işlem, kenardan içe doğru ilerleyen
    /// geçişlerle tüm boşluklar dolana kadar tekrarlanır. Doldurma kapalıysa boşluklar siyah boyanır.
    /// </summary>
    /// <param name="insideFootprint">Hedef pikselin merkezi (u, v) dönüştürülen görüntünün içinde mi.</param>
    private static void FillForwardMappingHoles(ImageData image, byte[] written, Func<double, double, bool> insideFootprint, bool fill)
    {
        const uint OpaqueBlack = 0xFF000000;
        const int MaxPasses = 256;
        int w = image.Width;
        int h = image.Height;
        byte[] bytes = image.Pixels;

        // 1) Boşlukları tespit et (satır başına yerel listeler, sonra birleştir).
        var rows = new List<int>?[h];
        Parallel.For(0, h, y =>
        {
            List<int>? local = null;
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (written[i] == 0 && insideFootprint(x + 0.5, y + 0.5))
                {
                    (local ??= []).Add(i);
                }
            }
            rows[y] = local;
        });

        var holes = new List<int>();
        foreach (var row in rows)
        {
            if (row is not null) holes.AddRange(row);
        }
        if (holes.Count == 0)
        {
            return;
        }

        if (!fill)
        {
            var px = MemoryMarshal.Cast<byte, uint>(bytes.AsSpan());
            foreach (int i in holes) px[i] = OpaqueBlack;
            return;
        }

        // 2) Geçişler: her geçiş yalnızca bir önceki geçişin sonunda dolu olan komşuları kullanır.
        var values = new uint[holes.Count];
        var filled = new bool[holes.Count];
        for (int pass = 0; pass < MaxPasses && holes.Count > 0; pass++)
        {
            var current = holes;
            Parallel.For(0, current.Count, k =>
            {
                var p = MemoryMarshal.Cast<byte, uint>(bytes.AsSpan());
                int i = current[k];
                int x = i % w;
                int y = i / w;
                int count = 0, sb = 0, sg = 0, sr = 0, sa = 0;

                for (int ny = Math.Max(0, y - 1); ny <= Math.Min(h - 1, y + 1); ny++)
                {
                    for (int nx = Math.Max(0, x - 1); nx <= Math.Min(w - 1, x + 1); nx++)
                    {
                        int j = ny * w + nx;
                        if (written[j] == 0)
                        {
                            continue; // boşluk veya arka plan
                        }

                        uint c = p[j];
                        sb += (int)(c & 0xFF);
                        sg += (int)((c >> 8) & 0xFF);
                        sr += (int)((c >> 16) & 0xFF);
                        sa += (int)(c >> 24);
                        count++;
                    }
                }

                filled[k] = count > 0;
                if (count > 0)
                {
                    int half = count / 2;
                    values[k] = PixelOps.Pack(
                        (byte)((sb + half) / count), (byte)((sg + half) / count),
                        (byte)((sr + half) / count), (byte)((sa + half) / count));
                }
            });

            var pixels = MemoryMarshal.Cast<byte, uint>(bytes.AsSpan());
            var remaining = new List<int>();
            for (int k = 0; k < current.Count; k++)
            {
                int i = current[k];
                if (filled[k])
                {
                    pixels[i] = values[k];
                    written[i] = 1; // sonraki geçişte komşu kaynağı olarak kullanılabilir
                }
                else
                {
                    remaining.Add(i);
                }
            }

            if (remaining.Count == current.Count)
            {
                break; // ilerleme yok (komşusu hiç dolu olmayan izole bölge)
            }
            holes = remaining;
        }

        var rest = MemoryMarshal.Cast<byte, uint>(bytes.AsSpan());
        foreach (int i in holes)
        {
            if (written[i] == 0) rest[i] = OpaqueBlack;
        }
    }

    /// <summary>Döndürme sonucu tuvali: Fit Canvas ise döndürülmüş köşelerin sınır kutusu, değilse orijinal çerçeve.</summary>
    private static (double Ox, double Oy, int Width, int Height) RotationCanvas(int w, int h, PointD center, double angle, bool fit) =>
        fit ? BoundingBox(GeometryMath.RotatedFrame(w, h, center, angle)) : (0, 0, w, h);

    /// <summary>İleri döndürme: P' = R(θ) · (P − C) + C − O, R = [[cos, sin], [−sin, cos]] (saat yönü tersi).</summary>
    private static Affine RotationForward(PointD c, double angle, double ox, double oy)
    {
        var (cos, sin) = CosSin(angle);
        return new Affine(cos, sin, -sin, cos,
            c.X - cos * c.X - sin * c.Y - ox,
            c.Y + sin * c.X - cos * c.Y - oy);
    }

    /// <summary>Ters döndürme: P = Rᵀ · (P' + O − C) + C.</summary>
    private static Affine RotationInverse(PointD c, double angle, double ox, double oy)
    {
        var (cos, sin) = CosSin(angle);
        double u = ox - c.X;
        double v = oy - c.Y;
        return new Affine(cos, -sin, sin, cos,
            c.X + cos * u - sin * v,
            c.Y + sin * u + cos * v);
    }

    /// <summary>cos/sin; 90°'nin tam katlarında kayan nokta artığı olmadan tam değer döndürür.</summary>
    private static (double Cos, double Sin) CosSin(double degrees)
    {
        double q = degrees / 90.0;
        if (Math.Abs(q - Math.Round(q)) < 1e-12)
        {
            return (((int)Math.Round(q) % 4 + 4) % 4) switch
            {
                0 => (1, 0),
                1 => (0, 1),
                2 => (-1, 0),
                _ => (0, -1),
            };
        }

        double t = degrees * Math.PI / 180.0;
        return (Math.Cos(t), Math.Sin(t));
    }

    // =====================================================================
    // Ortak çekirdekler
    // =====================================================================

    private enum EdgeMode
    {
        /// <summary>Kaynak dışı şeffaftır (döndürme, eğme: kenarlar yumuşak geçer).</summary>
        Transparent,

        /// <summary>Kaynak dışı en yakın kenar pikseline sıkıştırılır (ölçekleme).</summary>
        Clamp,
    }

    /// <summary>Hedef → kaynak afin eşlemesi: X = M11·x + M12·y + Dx, Y = M21·x + M22·y + Dy.</summary>
    private readonly record struct Affine(double M11, double M12, double M21, double M22, double Dx, double Dy)
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public (double X, double Y) Map(double x, double y) => (M11 * x + M12 * y + Dx, M21 * x + M22 * y + Dy);

        /// <summary>Girdi koordinatlarına önceden (ox, oy) eklenmiş gibi davranan eşleme (tuval kaydırma).</summary>
        public Affine WithInputOffset(double ox, double oy) =>
            this with { Dx = Dx + M11 * ox + M12 * oy, Dy = Dy + M21 * ox + M22 * oy };
    }

    /// <summary>
    /// Genel ters eşleme: her hedef pikselin merkezi <paramref name="inverse"/> ile kaynağa götürülür ve
    /// seçilen interpolasyonla okunur. Satırlar paralel işlenir.
    /// </summary>
    private static ImageData Warp(ImageData source, int outW, int outH, Affine inverse, Interpolation interpolation, EdgeMode edge)
    {
        var result = CreateImage(outW, outH);
        int w = source.Width;
        int h = source.Height;
        byte[] srcBytes = source.Pixels;
        byte[] dstBytes = result.Pixels;
        bool bilinear = interpolation == Interpolation.Bilinear;
        bool clamp = edge == EdgeMode.Clamp;

        Parallel.For(0, outH, y =>
        {
            var s = MemoryMarshal.Cast<byte, uint>(srcBytes.AsSpan());
            var d = MemoryMarshal.Cast<byte, uint>(dstBytes.AsSpan(y * outW * Bpp, outW * Bpp));
            var (rowX, rowY) = inverse.Map(0.5, y + 0.5);

            for (int x = 0; x < outW; x++)
            {
                double X = rowX + inverse.M11 * x;
                double Y = rowY + inverse.M21 * x;

                if (!bilinear)
                {
                    // En yakın komşu: hedef merkezinin düştüğü kaynak piksel.
                    int sx = (int)Math.Floor(X);
                    int sy = (int)Math.Floor(Y);
                    if (clamp)
                    {
                        d[x] = s[Math.Clamp(sy, 0, h - 1) * w + Math.Clamp(sx, 0, w - 1)];
                    }
                    else if ((uint)sx < (uint)w && (uint)sy < (uint)h)
                    {
                        d[x] = s[sy * w + sx];
                    }
                    continue;
                }

                // Bilinear: piksel merkezli koordinatta en yakın 4 piksel ve kesirli uzaklıklar (fx, fy).
                double u = X - 0.5;
                double v = Y - 0.5;
                int x0 = (int)Math.Floor(u);
                int y0 = (int)Math.Floor(v);
                double fx = u - x0;
                double fy = v - y0;

                uint p00, p10, p01, p11;
                if (clamp)
                {
                    int xa = Math.Clamp(x0, 0, w - 1), xb = Math.Clamp(x0 + 1, 0, w - 1);
                    int ya = Math.Clamp(y0, 0, h - 1), yb = Math.Clamp(y0 + 1, 0, h - 1);
                    p00 = s[ya * w + xa];
                    p10 = s[ya * w + xb];
                    p01 = s[yb * w + xa];
                    p11 = s[yb * w + xb];
                }
                else
                {
                    if (x0 < -1 || x0 >= w || y0 < -1 || y0 >= h)
                    {
                        continue;
                    }
                    p00 = At(s, w, h, x0, y0);
                    p10 = At(s, w, h, x0 + 1, y0);
                    p01 = At(s, w, h, x0, y0 + 1);
                    p11 = At(s, w, h, x0 + 1, y0 + 1);
                }

                d[x] = BlendPremultiplied(p00, p10, p01, p11, fx, fy);
            }
        });

        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint At(Span<uint> s, int w, int h, int x, int y) =>
        (uint)x < (uint)w && (uint)y < (uint)h ? s[y * w + x] : 0u;

    /// <summary>
    /// Dört pikselin bilinear ağırlıklı ortalaması. Renkler alfa ile ağırlıklandırılır (premultiplied);
    /// böylece şeffaf komşular kenarda rengi karartmaz, yalnızca saydamlığı artırır.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint BlendPremultiplied(uint p00, uint p10, uint p01, uint p11, double fx, double fy)
    {
        double w00 = (1 - fx) * (1 - fy) * (p00 >> 24);
        double w10 = fx * (1 - fy) * (p10 >> 24);
        double w01 = (1 - fx) * fy * (p01 >> 24);
        double w11 = fx * fy * (p11 >> 24);
        double alpha = w00 + w10 + w01 + w11;      // ağırlıkların toplamı 1 olduğundan doğrudan yeni alfa
        if (alpha < 0.5)
        {
            return 0u;
        }

        double inv = 1.0 / alpha;
        byte b = Channel(p00, p10, p01, p11, 0, w00, w10, w01, w11, inv);
        byte g = Channel(p00, p10, p01, p11, 8, w00, w10, w01, w11, inv);
        byte r = Channel(p00, p10, p01, p11, 16, w00, w10, w01, w11, inv);
        return PixelOps.Pack(b, g, r, (byte)Math.Min(255, (int)(alpha + 0.5)));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte Channel(uint p00, uint p10, uint p01, uint p11, int shift,
        double w00, double w10, double w01, double w11, double inv)
    {
        double value = (((p00 >> shift) & 0xFF) * w00 + ((p10 >> shift) & 0xFF) * w10 +
                        ((p01 >> shift) & 0xFF) * w01 + ((p11 >> shift) & 0xFF) * w11) * inv;
        return (byte)Math.Min(255, (int)(value + 0.5));
    }

    /// <summary>
    /// Kaynağın (x0, y0) köşeli outW × outH bölgesini kopyalar; görüntü dışına taşan kısımlar şeffaf kalır.
    /// </summary>
    private static ImageData CropPadded(ImageData source, int x0, int y0, int outW, int outH)
    {
        var result = CreateImage(outW, outH);
        int w = source.Width;
        int cx0 = Math.Max(0, x0);
        int cx1 = Math.Min(w, x0 + outW);
        if (cx1 <= cx0)
        {
            return result;
        }

        int rowBytes = (cx1 - cx0) * Bpp;
        byte[] src = source.Pixels;
        byte[] dst = result.Pixels;
        Parallel.For(Math.Max(0, y0), Math.Min(source.Height, y0 + outH), sy =>
            Buffer.BlockCopy(src, (sy * w + cx0) * Bpp, dst, ((sy - y0) * outW + (cx0 - x0)) * Bpp, rowBytes));

        return result;
    }

    /// <summary>Noktaları içine alan, tamsayı boyutlu kutu: (sol, üst, genişlik, yükseklik).</summary>
    private static (double Ox, double Oy, int Width, int Height) BoundingBox(IEnumerable<PointD> points)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in points)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }

        int width = Math.Max(1, (int)Math.Ceiling(maxX - minX - 1e-6));
        int height = Math.Max(1, (int)Math.Ceiling(maxY - minY - 1e-6));
        return (minX, minY, width, height);
    }

    /// <summary>Boyut sınırlarını denetleyerek şeffaf yeni görüntü oluşturur.</summary>
    private static ImageData CreateImage(int width, int height)
    {
        if (width < 1 || height < 1 || width > MaxDimension || height > MaxDimension || (long)width * height > MaxPixelCount)
        {
            throw new InvalidOperationException(
                $"Sonuç görüntü çok büyük ({width} × {height} px). En fazla {MaxDimension} px kenar ve " +
                $"{MaxPixelCount / 1_000_000} megapiksel desteklenir.");
        }

        return new ImageData(width, height, new byte[width * height * Bpp]);
    }
}
