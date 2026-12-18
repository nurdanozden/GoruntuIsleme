using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GoruntuIsleme.Models;
using GoruntuIsleme.ViewModels;

namespace GoruntuIsleme.Views.Controls;

/// <summary>
/// Geometrik araçların görüntü üzerindeki etkileşim önizlemesini (<see cref="CanvasOverlayScene"/>) çizen
/// saydam katman: tıklanan noktalar, taşıma oku, aynalama ekseni, kesikli kırpma dikdörtgeni, döndürme
/// merkezi (+), dönen çerçeve ve perspektif dörtgenleri. Koordinatlar görüntü PİKSEL koordinatlarındadır ve
/// katmanın gerçek boyutuna ölçeklenir. Fare olaylarını almaz.
/// </summary>
public sealed class CanvasOverlay : FrameworkElement
{
    /// <summary>Bir renk tonunun fırça ve kalemleri.</summary>
    private sealed class Palette
    {
        public Palette(Color color)
        {
            Brush = Frozen(new SolidColorBrush(color));
            LabelBrush = Frozen(new SolidColorBrush(Color.FromArgb(0xE6, color.R, color.G, color.B)));
            FillBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x14, color.R, color.G, color.B)));
            DashPen = Frozen(new Pen(Brush, 1.6) { DashStyle = new DashStyle([4, 3], 0), LineJoin = PenLineJoin.Round });
            FaintPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(0xA0, color.R, color.G, color.B))), 1.2)
                { DashStyle = new DashStyle([2, 3], 0) });
            SolidPen = Frozen(new Pen(Brush, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            RingPen = Frozen(new Pen(Brush, 1.5));
        }

        public Brush Brush { get; }
        public Brush LabelBrush { get; }
        public Brush FillBrush { get; }
        public Pen DashPen { get; }
        public Pen FaintPen { get; }
        public Pen SolidPen { get; }
        public Pen RingPen { get; }
    }

    private static readonly Palette AccentPalette = new(Color.FromRgb(0x5E, 0x6A, 0xD2));     // mor-mavi (uygulama vurgusu)
    private static readonly Palette SecondaryPalette = new(Color.FromRgb(0xE5, 0x6A, 0x10));  // turuncu (hedef noktaları)
    private static readonly Brush WhiteBrush = Frozen(new SolidColorBrush(Colors.White));
    private static readonly Pen HaloPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF))), 3.5)
        { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    private static readonly Pen MarkerPen = Frozen(new Pen(WhiteBrush, 1.5));
    private static readonly Typeface LabelTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    public static readonly DependencyProperty SceneProperty = Register(nameof(Scene), typeof(CanvasOverlayScene), null);
    public static readonly DependencyProperty ImagePixelWidthProperty = Register(nameof(ImagePixelWidth), typeof(int), 0);
    public static readonly DependencyProperty ImagePixelHeightProperty = Register(nameof(ImagePixelHeight), typeof(int), 0);

    public CanvasOverlay()
    {
        IsHitTestVisible = false;
    }

    public CanvasOverlayScene? Scene { get => (CanvasOverlayScene?)GetValue(SceneProperty); set => SetValue(SceneProperty, value); }
    public int ImagePixelWidth { get => (int)GetValue(ImagePixelWidthProperty); set => SetValue(ImagePixelWidthProperty, value); }
    public int ImagePixelHeight { get => (int)GetValue(ImagePixelHeightProperty); set => SetValue(ImagePixelHeightProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Scene is not { Shapes.Count: > 0 } scene || ImagePixelWidth <= 0 || ImagePixelHeight <= 0)
        {
            return;
        }

        double sx = ActualWidth / ImagePixelWidth;
        double sy = ActualHeight / ImagePixelHeight;
        Point ToScreen(PointD p) => new(p.X * sx, p.Y * sy);

        // Katmanlar: çizgiler/alanlar → işaretçiler → etiketler (etiketler her zaman üstte okunur kalsın).
        foreach (var shape in scene.Shapes)
        {
            switch (shape)
            {
                case OverlaySegment segment:
                    DrawSegment(dc, ToScreen(segment.A), ToScreen(segment.B), segment.Style, PaletteOf(segment.Tone));
                    break;

                case OverlayInfiniteLine line when ClipToImage(line.A, line.B, ImagePixelWidth, ImagePixelHeight, out var a, out var b):
                    dc.DrawLine(HaloPen, ToScreen(a), ToScreen(b));
                    dc.DrawLine(line.Faint ? AccentPalette.FaintPen : AccentPalette.DashPen, ToScreen(a), ToScreen(b));
                    break;

                case OverlayRect rect:
                    var r = new Rect(ToScreen(rect.A), ToScreen(rect.B));
                    dc.DrawRectangle(AccentPalette.FillBrush, HaloPen, r);
                    dc.DrawRectangle(null, AccentPalette.DashPen, r);
                    break;

                case OverlayBrush brush:
                    DrawBrush(dc, ToScreen(brush.Center), brush.Radius * sx, brush.Radius * sy,
                        brush.InnerRadius * sx, brush.InnerRadius * sy, brush.Square);
                    break;

                case OverlayPolygon polygon when polygon.Points.Count >= 3:
                    var palette = PaletteOf(polygon.Tone);
                    var geometry = new StreamGeometry();
                    using (var ctx = geometry.Open())
                    {
                        ctx.BeginFigure(ToScreen(polygon.Points[0]), isFilled: true, isClosed: true);
                        ctx.PolyLineTo(polygon.Points.Skip(1).Select(ToScreen).ToList(), isStroked: true, isSmoothJoin: false);
                    }
                    geometry.Freeze();
                    dc.DrawGeometry(palette.FillBrush, HaloPen, geometry);
                    dc.DrawGeometry(null, palette.DashPen, geometry);
                    break;
            }
        }

        foreach (var shape in scene.Shapes)
        {
            switch (shape)
            {
                case OverlayMarker marker:
                    DrawMarker(dc, ToScreen(marker.Position), marker.Label, PaletteOf(marker.Tone));
                    break;
                case OverlaySwatch swatch:
                    var center = ToScreen(swatch.Position);
                    dc.DrawEllipse(WhiteBrush, HaloPen, center, 9, 9);
                    dc.DrawEllipse(Frozen(new SolidColorBrush(Color.FromRgb(swatch.R, swatch.G, swatch.B))), null, center, 7, 7);
                    break;
                case OverlayCross cross:
                    DrawCross(dc, ToScreen(cross.Position), cross.Faint);
                    break;
            }
        }

        foreach (var shape in scene.Shapes)
        {
            if (shape is OverlayLabel label)
            {
                DrawLabel(dc, ToScreen(label.Position), label.Text);
            }
        }
    }

    private static Palette PaletteOf(OverlayTone tone) => tone == OverlayTone.Secondary ? SecondaryPalette : AccentPalette;

    private static void DrawBrush(DrawingContext dc, Point c, double rx, double ry, double innerX, double innerY, bool square)
    {
        void Shape(Pen pen, double ax, double ay)
        {
            if (square) dc.DrawRectangle(null, pen, new Rect(c.X - ax, c.Y - ay, 2 * ax, 2 * ay));
            else dc.DrawEllipse(null, pen, c, ax, ay);
        }

        Shape(HaloPen, rx, ry);
        Shape(AccentPalette.SolidPen, rx, ry);
        if (innerX > 1 && innerX < rx - 1)
        {
            Shape(AccentPalette.FaintPen, innerX, innerY);
        }
        dc.DrawEllipse(AccentPalette.Brush, null, c, 1.5, 1.5); // merkez noktası
    }

    private static void DrawSegment(DrawingContext dc, Point a, Point b, OverlayLineStyle style, Palette palette)
    {
        switch (style)
        {
            case OverlayLineStyle.Faint:
                dc.DrawLine(palette.FaintPen, a, b); // soluk çizgide hale yok: ana şekillerin önüne geçmesin
                break;
            case OverlayLineStyle.Arrow:
                dc.DrawLine(HaloPen, a, b);
                dc.DrawLine(palette.SolidPen, a, b);
                var d = b - a;
                if (d.Length > 6)
                {
                    // Ok başı: uçtan geriye ±28° açıyla iki kısa çizgi.
                    d.Normalize();
                    var left = Rotate(d, 152) * 11;
                    var right = Rotate(d, -152) * 11;
                    dc.DrawLine(HaloPen, b, b + left);
                    dc.DrawLine(HaloPen, b, b + right);
                    dc.DrawLine(palette.SolidPen, b, b + left);
                    dc.DrawLine(palette.SolidPen, b, b + right);
                }
                break;
            default:
                dc.DrawLine(HaloPen, a, b);
                dc.DrawLine(palette.DashPen, a, b);
                break;
        }
    }

    private void DrawMarker(DrawingContext dc, Point p, string? label, Palette palette)
    {
        if (string.IsNullOrEmpty(label))
        {
            dc.DrawEllipse(WhiteBrush, palette.RingPen, p, 4, 4);
            return;
        }

        // Renkli dolu daire içinde beyaz etiket ("1", "2", "A", "a" …).
        dc.DrawEllipse(palette.Brush, MarkerPen, p, 8, 8);
        var text = CreateText(label, 10.5, WhiteBrush);
        dc.DrawText(text, new Point(p.X - text.Width / 2, p.Y - text.Height / 2));
    }

    private static void DrawCross(DrawingContext dc, Point p, bool faint)
    {
        dc.PushOpacity(faint ? 0.55 : 1);
        const double Arm = 10;
        var h0 = new Point(p.X - Arm, p.Y);
        var h1 = new Point(p.X + Arm, p.Y);
        var v0 = new Point(p.X, p.Y - Arm);
        var v1 = new Point(p.X, p.Y + Arm);
        dc.DrawLine(HaloPen, h0, h1);
        dc.DrawLine(HaloPen, v0, v1);
        dc.DrawLine(AccentPalette.SolidPen, h0, h1);
        dc.DrawLine(AccentPalette.SolidPen, v0, v1);
        dc.DrawEllipse(null, AccentPalette.RingPen, p, 4.5, 4.5);
        dc.Pop();
    }

    /// <summary>Noktanın sağ altına (sığmazsa diğer yanına) yarı saydam vurgu zeminli etiket.</summary>
    private void DrawLabel(DrawingContext dc, Point anchor, string value)
    {
        var text = CreateText(value, 11, WhiteBrush);
        const double PadX = 6, PadY = 2, Offset = 10;
        double w = text.Width + 2 * PadX;
        double h = text.Height + 2 * PadY;

        double x = anchor.X + Offset;
        double y = anchor.Y + Offset;
        if (x + w > ActualWidth) x = anchor.X - Offset - w;
        if (y + h > ActualHeight) y = anchor.Y - Offset - h;
        x = Math.Max(0, x);
        y = Math.Max(0, y);

        dc.DrawRoundedRectangle(AccentPalette.LabelBrush, null, new Rect(x, y, w, h), 4, 4);
        dc.DrawText(text, new Point(x + PadX, y + PadY));
    }

    private FormattedText CreateText(string value, double size, Brush brush) =>
        new(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelTypeface, size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// <summary>A–B doğrusunu (her iki yönde sonsuz) görüntü dikdörtgenine kırpar (Liang–Barsky).</summary>
    private static bool ClipToImage(PointD a, PointD b, double width, double height, out PointD p0, out PointD p1)
    {
        p0 = p1 = default;
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double tMin = double.NegativeInfinity;
        double tMax = double.PositiveInfinity;

        foreach (var (p, q) in new[] { (-dx, a.X), (dx, width - a.X), (-dy, a.Y), (dy, height - a.Y) })
        {
            if (Math.Abs(p) < 1e-12)
            {
                if (q < 0) return false; // sınıra paralel ve dışında
                continue;
            }

            double t = q / p;
            if (p < 0) tMin = Math.Max(tMin, t);
            else tMax = Math.Min(tMax, t);
        }

        if (tMin > tMax || double.IsInfinity(tMin) || double.IsInfinity(tMax))
        {
            return false;
        }

        p0 = new PointD(a.X + tMin * dx, a.Y + tMin * dy);
        p1 = new PointD(a.X + tMax * dx, a.Y + tMax * dy);
        return true;
    }

    private static Vector Rotate(Vector v, double degrees)
    {
        double t = degrees * Math.PI / 180;
        return new Vector(v.X * Math.Cos(t) - v.Y * Math.Sin(t), v.X * Math.Sin(t) + v.Y * Math.Cos(t));
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static DependencyProperty Register(string name, Type type, object? defaultValue) =>
        DependencyProperty.Register(name, type, typeof(CanvasOverlay),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));
}
