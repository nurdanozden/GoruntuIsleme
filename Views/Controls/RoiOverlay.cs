using System.Windows;
using System.Windows.Media;

namespace GoruntuIsleme.Views.Controls;

/// <summary>
/// Görüntünün üzerine poligon seçimini (ROI) çizen saydam katman. Köşeler görüntü PİKSEL
/// koordinatlarındadır ve katmanın gerçek boyutuna ölçeklenir. Fare olaylarını almaz.
/// Çizim sürerken kenarlar ve imlece giden çizgi kesikli gösterilir; kapalı poligon yarı saydam doldurulur.
/// </summary>
public sealed class RoiOverlay : FrameworkElement
{
    private static readonly Color Accent = Color.FromRgb(0x5E, 0x6A, 0xD2);
    // Çok hafif dolgu: bölgeyi belli eder ama bölgeye uygulanan renk değişikliğini maskelemez.
    private static readonly Brush FillBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x12, Accent.R, Accent.G, Accent.B)));
    private static readonly Brush VertexBrush = Frozen(new SolidColorBrush(Colors.White));
    private static readonly Pen HaloPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF))), 3.5) { LineJoin = PenLineJoin.Round });
    private static readonly Pen DashPen = Frozen(new Pen(Frozen(new SolidColorBrush(Accent)), 1.6) { DashStyle = new DashStyle([4, 3], 0), LineJoin = PenLineJoin.Round });
    private static readonly Pen FaintDashPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(0x90, Accent.R, Accent.G, Accent.B))), 1) { DashStyle = new DashStyle([2, 3], 0) });
    // Kapalı (seçili) poligon: düz, kalın vurgu çizgisi — görüntü üzerinde belirgin görünsün.
    private static readonly Pen SolidPen = Frozen(new Pen(Frozen(new SolidColorBrush(Accent)), 2.4) { LineJoin = PenLineJoin.Round });
    private static readonly Pen VertexPen = Frozen(new Pen(Frozen(new SolidColorBrush(Accent)), 1.5));

    public static readonly DependencyProperty VerticesProperty = Register(nameof(Vertices), typeof(IReadOnlyList<Point>), null);
    public static readonly DependencyProperty IsClosedProperty = Register(nameof(IsClosed), typeof(bool), false);
    public static readonly DependencyProperty IsDrawingProperty = Register(nameof(IsDrawing), typeof(bool), false);
    public static readonly DependencyProperty HoverPointProperty = Register(nameof(HoverPoint), typeof(Point?), null);
    public static readonly DependencyProperty ImagePixelWidthProperty = Register(nameof(ImagePixelWidth), typeof(int), 0);
    public static readonly DependencyProperty ImagePixelHeightProperty = Register(nameof(ImagePixelHeight), typeof(int), 0);

    public RoiOverlay()
    {
        IsHitTestVisible = false;
    }

    public IReadOnlyList<Point>? Vertices { get => (IReadOnlyList<Point>?)GetValue(VerticesProperty); set => SetValue(VerticesProperty, value); }
    public bool IsClosed { get => (bool)GetValue(IsClosedProperty); set => SetValue(IsClosedProperty, value); }
    public bool IsDrawing { get => (bool)GetValue(IsDrawingProperty); set => SetValue(IsDrawingProperty, value); }
    public Point? HoverPoint { get => (Point?)GetValue(HoverPointProperty); set => SetValue(HoverPointProperty, value); }
    public int ImagePixelWidth { get => (int)GetValue(ImagePixelWidthProperty); set => SetValue(ImagePixelWidthProperty, value); }
    public int ImagePixelHeight { get => (int)GetValue(ImagePixelHeightProperty); set => SetValue(ImagePixelHeightProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        if (Vertices is not { Count: > 0 } vertices || ImagePixelWidth <= 0 || ImagePixelHeight <= 0)
        {
            return;
        }

        double sx = ActualWidth / ImagePixelWidth;
        double sy = ActualHeight / ImagePixelHeight;
        var points = vertices.Select(p => new Point(p.X * sx, p.Y * sy)).ToList();

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(points[0], isFilled: IsClosed, isClosed: IsClosed);
            ctx.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
        }
        geometry.Freeze();

        // Beyaz hale + kesikli vurgu çizgisi: hem açık hem koyu zeminde görünür.
        dc.DrawGeometry(IsClosed ? FillBrush : null, HaloPen, geometry);
        dc.DrawGeometry(null, IsClosed ? SolidPen : DashPen, geometry);

        if (IsDrawing && HoverPoint is { } hover)
        {
            var cursor = new Point(hover.X * sx, hover.Y * sy);
            var last = points[^1];
            dc.DrawLine(HaloPen, last, cursor);
            dc.DrawLine(DashPen, last, cursor);
            if (points.Count >= 2)
            {
                dc.DrawLine(FaintDashPen, cursor, points[0]); // kapanış önizlemesi
            }
        }

        for (int i = 0; i < points.Count; i++)
        {
            // Çizim sırasında ilk köşe daha büyük: poligonun nerede kapanacağını gösterir.
            double radius = IsDrawing && i == 0 ? 5 : 3.5;
            dc.DrawEllipse(VertexBrush, VertexPen, points[i], radius, radius);
        }
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static DependencyProperty Register(string name, Type type, object? defaultValue) =>
        DependencyProperty.Register(name, type, typeof(RoiOverlay),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));
}
