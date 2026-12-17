using System.Diagnostics;
using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Bir fırça darbesi (blur veya sharpen; fare basılıp bırakılana kadar). Darbe boyunca fırça damgaları <see cref="Result"/>
/// üzerine işlenir; kaynak görüntü değişmez.
/// </summary>
/// <remarks>
/// Her damgada fırçanın altındaki dikdörtgen, darbe BAŞINDAKİ görüntüden seçilen filtreyle (bulanıklaştırma veya
/// netleştirme) işlenir ve
/// pikseller şu ağırlıkla harmanlanır (alpha blending):
/// <code>sonuç = orijinal · (1 − w) + filtrelenmiş · w</code>
/// w, iç bölgede 1'dir; "kenar %" kadarlık dış halkada merkezden uzaklaştıkça doğrusal olarak 0'a iner.
/// Her piksel için darbe boyunca ulaşılan en büyük w saklanır (kapsama haritası); böylece fare aynı yerden
/// tekrar geçse de etki seçilen filtreden fazla olmaz. Yeni bir darbe bir öncekinin üzerine eklenir.
/// </remarks>
public sealed class BrushStroke
{
    private readonly ImageData _source;
    private readonly byte[] _coverage;
    private readonly Stopwatch _stopwatch = new();
    private PointD? _last;
    private PointD? _first;
    private PixelRect _touched;

    internal BrushStroke(ImageData source, BrushOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Size < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Fırça boyutu en az 1 piksel olmalıdır.");
        }

        _source = source;
        Options = options;
        Result = source.Clone();
        _coverage = new byte[source.Width * source.Height];
    }

    public BrushOptions Options { get; }

    /// <summary>Darbenin işlendiği çalışma kopyası.</summary>
    public ImageData Result { get; }

    public int DabCount { get; private set; }

    /// <summary>Damgaların toplam hesaplama süresi.</summary>
    public TimeSpan Elapsed => _stopwatch.Elapsed;

    /// <summary>
    /// Fırçayı <paramref name="point"/>'e götürür: ilk çağrıda tek damga, sonrakilerde son damgadan bu noktaya
    /// kadar çizgi boyunca eşit aralıklı damgalar basılır. Değişen bölgeyi döndürür (değişiklik yoksa boş).
    /// </summary>
    public PixelRect StrokeTo(PointD point)
    {
        _stopwatch.Start();
        try
        {
            if (_last is not { } from)
            {
                _last = point;
                _first ??= point;
                return Dab(point);
            }

            // Damgalar arası mesafe fırça boyutunun ~%15'i: kenar geçişi kesintisiz görünür.
            double spacing = Math.Max(1.5, Options.Size * 0.15);
            double dx = point.X - from.X;
            double dy = point.Y - from.Y;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance < spacing)
            {
                return default;
            }

            var dirty = default(PixelRect);
            int steps = (int)(distance / spacing);
            PointD last = from;
            for (int s = 1; s <= steps; s++)
            {
                double t = s * spacing / distance;
                last = new PointD(from.X + dx * t, from.Y + dy * t);
                dirty = dirty.Union(Dab(last));
            }
            _last = last;
            return dirty;
        }
        finally
        {
            _stopwatch.Stop();
        }
    }

    /// <summary>
    /// Düz çizgi modu: darbenin o ana kadar boyadığı her şey geri alınır ve ilk noktadan <paramref name="point"/>'e
    /// tek bir doğru parçası çizilir. Ekranda yenilenmesi gereken bölgeyi (silinen + yeni çizilen) döndürür.
    /// </summary>
    public PixelRect LineTo(PointD point)
    {
        if (_first is not { } start)
        {
            return StrokeTo(point);
        }

        _stopwatch.Start();
        var restored = _touched;
        try
        {
            if (!restored.IsEmpty)
            {
                int w = _source.Width;
                for (int y = restored.Y; y < restored.Bottom; y++)
                {
                    int offset = (y * w + restored.X) * ImageData.BytesPerPixel;
                    Buffer.BlockCopy(_source.Pixels, offset, Result.Pixels, offset, restored.Width * ImageData.BytesPerPixel);
                    Array.Clear(_coverage, y * w + restored.X, restored.Width);
                }
            }
            _touched = default;
            _last = null;
            DabCount = 0;
        }
        finally
        {
            _stopwatch.Stop();
        }

        var dirty = StrokeTo(start);
        return restored.Union(dirty).Union(StrokeTo(point));
    }

    private PixelRect Dab(PointD c)
    {
        int w = _source.Width;
        double radius = Options.Size / 2.0;
        double inner = radius * (1 - Math.Clamp(Options.EdgePercent, 0, 100) / 100.0);
        bool circle = Options.Shape == BrushShape.Circle;

        int x0 = (int)Math.Floor(c.X - radius);
        int y0 = (int)Math.Floor(c.Y - radius);
        var rect = new PixelRect(x0, y0, (int)Math.Ceiling(c.X + radius) - x0, (int)Math.Ceiling(c.Y + radius) - y0)
            .ClampTo(w, _source.Height);
        if (rect.IsEmpty)
        {
            return default;
        }

        DabCount++;
        _touched = _touched.Union(rect);
        uint[] filtered = Options.Filter.Apply(_source, rect);
        var src = MemoryMarshal.Cast<byte, uint>(_source.Pixels.AsSpan());
        var dst = MemoryMarshal.Cast<byte, uint>(Result.Pixels.AsSpan());

        for (int ly = 0; ly < rect.Height; ly++)
        {
            int y = rect.Y + ly;
            double py = Math.Abs(y + 0.5 - c.Y);
            for (int lx = 0; lx < rect.Width; lx++)
            {
                int x = rect.X + lx;
                double px = Math.Abs(x + 0.5 - c.X);
                double d = circle ? Math.Sqrt(px * px + py * py) : Math.Max(px, py);

                // Ağırlık: iç bölge 1, kenar halkasında doğrusal azalma, dışarıda 0.
                double weight = d <= inner ? 1 : d >= radius ? 0 : (radius - d) / (radius - inner);
                byte coverage = (byte)(weight * 255 + 0.5);
                int i = y * w + x;
                if (coverage <= _coverage[i])
                {
                    continue;
                }

                _coverage[i] = coverage;
                dst[i] = Blend(src[i], filtered[ly * rect.Width + lx], coverage);
            }
        }

        return rect;
    }

    /// <summary>Kanal başına a · (1 − t) + b · t, t = coverage / 255.</summary>
    private static uint Blend(uint a, uint b, int t)
    {
        int u = 255 - t;
        uint result = 0;
        for (int shift = 0; shift < 32; shift += 8)
        {
            int ca = (int)((a >> shift) & 0xFF);
            int cb = (int)((b >> shift) & 0xFF);
            result |= (uint)((ca * u + cb * t + 127) / 255) << shift;
        }
        return result;
    }
}
