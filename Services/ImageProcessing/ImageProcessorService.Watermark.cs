using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Döndürülmüş, saydam yazı filigranı: harf dış hatları → örtme maskesi → piksel harmanlama.</summary>
public sealed partial class ImageProcessorService
{
    private sealed record CachedOutline(string Text, double Size, TextOutline? Outline);

    // Son yazının dış hatları: açı, saydamlık veya renk sürgüsü oynatılırken yeniden üretilmez.
    private CachedOutline? _outlineCache;

    public ImageData AddWatermark(ImageData source, WatermarkOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.Text) || options.Text.Length > WatermarkOptions.MaxTextLength)
        {
            throw new ArgumentException($"Filigran metni 1–{WatermarkOptions.MaxTextLength} karakter olmalıdır.", nameof(options));
        }
        if (!(options.FontSize > 0) || !double.IsFinite(options.AngleDegrees) || !(options.TileGap >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Yazı boyutu, açı veya aralık geçersiz.");
        }

        if (GetOutline(options.Text, options.FontSize) is not { } outline)
        {
            return source.Clone();
        }

        int w = source.Width, h = source.Height;
        double radians = options.AngleDegrees * Math.PI / 180, cos = Math.Cos(radians), sin = Math.Sin(radians);
        double halfW = (outline.Width * Math.Abs(cos) + outline.Height * Math.Abs(sin)) / 2;
        double halfH = (outline.Width * Math.Abs(sin) + outline.Height * Math.Abs(cos)) / 2;
        var raster = new CoverageRasterizer(w, h);

        // (u, v): yazının kendi eksenlerinde, görüntü ortasına göre konumu. y aşağı arttığından pozitif açı saat yönüdür.
        void Stamp(double u, double v)
        {
            double cx = w / 2.0 + u * cos - v * sin, cy = h / 2.0 + u * sin + v * cos;
            if (cx + halfW <= 0 || cx - halfW >= w || cy + halfH <= 0 || cy - halfH >= h) return;

            foreach (var contour in outline.Contours)
            {
                raster.AddContour(contour, p => new PointD(cx + p.X * cos - p.Y * sin, cy + p.X * sin + p.Y * cos));
            }
        }

        if (options.Layout == WatermarkLayout.Centered)
        {
            Stamp(0, 0);
        }
        else
        {
            double gap = Math.Max(1, options.TileGap * options.FontSize);
            double stepU = outline.Width + gap, stepV = outline.Height + gap;
            double reach = Math.Sqrt((double)w * w + (double)h * h) / 2; // her açıda köşelere ulaşan yarıçap
            int rows = (int)Math.Ceiling(reach / stepV) + 1, columns = (int)Math.Ceiling(reach / stepU) + 1;
            for (int j = -rows; j <= rows; j++)
            {
                double shift = j % 2 == 0 ? 0 : stepU / 2; // tuğla düzeni
                for (int i = -columns; i <= columns; i++)
                {
                    Stamp(i * stepU + shift, j * stepV);
                }
            }
        }

        var result = source.Clone();
        byte[] dst = result.Pixels;
        float opacity = (float)Math.Clamp(options.Opacity, 0, 1);
        var (r, g, b) = options.Color;
        Parallel.For(0, h, () => new float[w], (y, _, coverage) =>
        {
            raster.ReadRow(y, coverage);
            for (int x = 0, d = y * result.Stride; x < w; x++, d += ImageData.BytesPerPixel)
            {
                float a = coverage[x] * opacity;
                if (a < 1f / 512) continue;

                // Yazı üstte: sonuç = renk · a + zemin · (1 − a); saydam zeminde alfa da birleşir.
                float under = dst[d + PixelOps.OffsetA] / 255f * (1 - a), alpha = a + under;
                dst[d + PixelOps.OffsetB] = ToByte((b * a + dst[d + PixelOps.OffsetB] * under) / alpha);
                dst[d + PixelOps.OffsetG] = ToByte((g * a + dst[d + PixelOps.OffsetG] * under) / alpha);
                dst[d + PixelOps.OffsetR] = ToByte((r * a + dst[d + PixelOps.OffsetR] * under) / alpha);
                dst[d + PixelOps.OffsetA] = ToByte(alpha * 255);
            }
            return coverage;
        }, _ => { });
        return result;
    }

    private TextOutline? GetOutline(string text, double size)
    {
        if (_outlineCache is { } cached && cached.Text == text && cached.Size == size)
        {
            return cached.Outline;
        }
        var outline = TextOutline.Create(text, size);
        _outlineCache = new CachedOutline(text, size, outline);
        return outline;
    }
}
