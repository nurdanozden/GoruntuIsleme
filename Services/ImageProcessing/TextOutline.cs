using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Bir yazının çokgenlere indirgenmiş harf dış hatları; orijin yazının görünen kutusunun ortasıdır. WPF yalnızca yazı
/// tipinden eğrileri okumak için kullanılır, pikselleştirme <see cref="CoverageRasterizer"/> ile yapılır.
/// </summary>
internal sealed class TextOutline
{
    private TextOutline(IReadOnlyList<PointD[]> contours, double width, double height)
    {
        Contours = contours;
        Width = width;
        Height = height;
    }

    public IReadOnlyList<PointD[]> Contours { get; }
    public double Width { get; }
    public double Height { get; }

    /// <summary>Görünür harf yoksa (ör. yalnızca boşluk) null.</summary>
    public static TextOutline? Create(string text, double fontSize)
    {
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        var formatted = new FormattedText(
            text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, fontSize, Brushes.Black, pixelsPerDip: 1);
        var geometry = formatted.BuildGeometry(new Point(0, 0));
        if (geometry is null || geometry.IsEmpty() || geometry.Bounds is not { Width: > 0, Height: > 0 } box)
        {
            return null;
        }

        double cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2;
        var contours = new List<PointD[]>();
        foreach (var figure in geometry.GetFlattenedPathGeometry(0.1, ToleranceType.Absolute).Figures)
        {
            var points = new List<Point> { figure.StartPoint };
            foreach (var segment in figure.Segments)
            {
                switch (segment)
                {
                    case PolyLineSegment poly: points.AddRange(poly.Points); break;
                    case LineSegment line: points.Add(line.Point); break;
                }
            }
            contours.Add(points.Select(p => new PointD(p.X - cx, p.Y - cy)).ToArray());
        }
        return new TextOutline(contours, box.Width, box.Height);
    }
}

/// <summary>
/// Kapalı çokgenleri kenar yumuşatmalı (0–1 örtme oranı) bir maskeye çevirir. Her kenar, geçtiği piksellere işaretli alan
/// farkını yazar; satır boyunca kümülatif toplam, pikselin çokgen içinde kalan alanını verir. Harf içi boşluklar ters
/// yönlü konturlar olduğundan kendiliğinden düşer.
/// </summary>
internal sealed class CoverageRasterizer(int width, int height)
{
    // Satır başına iki ek hücre: sağ kenara değen kenarların yazdığı, okunmayan pay.
    private readonly int _stride = width + 2;
    private readonly float[] _delta = new float[(width + 2) * height];

    public void AddContour(IReadOnlyList<PointD> points, Func<PointD, PointD> transform)
    {
        var previous = transform(points[^1]);
        foreach (var point in points)
        {
            var current = transform(point);
            AddLine(previous, current);
            previous = current;
        }
    }

    /// <summary>Satırın örtme oranlarını yazar.</summary>
    public void ReadRow(int y, Span<float> coverage)
    {
        float sum = 0;
        for (int x = 0, i = y * _stride; x < width; x++, i++)
        {
            sum += _delta[i];
            coverage[x] = Math.Min(Math.Abs(sum), 1);
        }
    }

    private void AddLine(PointD p, PointD q)
    {
        if (p.Y == q.Y) return;
        double sign = 1;
        if (p.Y > q.Y)
        {
            (p, q) = (q, p);
            sign = -1;
        }
        if (q.Y <= 0 || p.Y >= height) return;

        double slope = (q.X - p.X) / (q.Y - p.Y);
        double top = Math.Max(p.Y, 0), bottom = Math.Min(q.Y, height);
        double XAt(double y) => Math.Clamp(p.X + (y - p.Y) * slope, 0, width);

        // Kenar, görüntünün sol ve sağ sınırını kestiği yerden bölünür: solda kalan parça x = 0'a izdüşürülür
        // (sağındaki tüm pikselleri örter), sağda kalan parça x = genişlik'e (hiçbir pikseli örtmez).
        double cut1 = bottom, cut2 = bottom;
        if (slope != 0)
        {
            double atLeft = p.Y - p.X / slope, atRight = p.Y + (width - p.X) / slope;
            cut1 = Math.Clamp(Math.Min(atLeft, atRight), top, bottom);
            cut2 = Math.Clamp(Math.Max(atLeft, atRight), top, bottom);
        }
        AddInside(XAt(top), top, XAt(cut1), cut1, sign);
        AddInside(XAt(cut1), cut1, XAt(cut2), cut2, sign);
        AddInside(XAt(cut2), cut2, XAt(bottom), bottom, sign);
    }

    /// <summary>Tamamı maskenin içinde kalan kenar (y0 ≤ y1).</summary>
    private void AddInside(double x0, double y0, double x1, double y1, double sign)
    {
        if (y1 <= y0) return;
        double slope = (x1 - x0) / (y1 - y0);
        double x = x0;
        int end = Math.Min(height, (int)Math.Ceiling(y1));
        for (int row = (int)y0; row < end; row++)
        {
            double dy = Math.Min(row + 1, y1) - Math.Max(row, y0);
            double next = Math.Clamp(x + slope * dy, 0, width);
            double left = Math.Min(x, next), right = Math.Max(x, next), amount = sign * dy;
            x = next;

            int line = row * _stride, first = (int)left, last = (int)Math.Ceiling(right);
            if (last <= first + 1)
            {
                // Kenar bu satırda tek pikselde kalıyor: örtülen alan, ortalama x'in sağındaki kısımdır.
                double mid = (left + right) / 2 - first;
                _delta[line + first] += (float)(amount * (1 - mid));
                _delta[line + first + 1] += (float)(amount * mid);
                continue;
            }

            // Birden çok piksel: t(x) kenarın x'e kadar katettiği dikey paydır; pikselin örtülen alanı t'nin integralidir.
            double covered = 0;
            for (int px = first; px < last; px++)
            {
                double a = Math.Max(px, left), b = Math.Min(px + 1, right);
                double ta = (a - left) / (right - left), tb = (b - left) / (right - left);
                double area = (ta + tb) / 2 * (b - a) + (px + 1 - b) * tb;
                _delta[line + px] += (float)(amount * (area - covered));
                covered = area;
            }
            _delta[line + last] += (float)(amount * (1 - covered));
        }
    }
}
