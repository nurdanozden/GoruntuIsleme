using GoruntuIsleme.Models;

namespace GoruntuIsleme.ViewModels;

/// <summary>
/// Görüntünün üzerine çizilecek etkileşim önizlemesi (işaretçiler, eksen, seçim dikdörtgeni, dönen çerçeve).
/// Tüm koordinatlar görüntü PİKSEL koordinatlarındadır; çizim katmanı ekrandaki boyuta ölçekler.
/// </summary>
public sealed record CanvasOverlayScene(IReadOnlyList<OverlayShape> Shapes)
{
    public static readonly CanvasOverlayScene Empty = new([]);
}

public abstract record OverlayShape;

/// <summary>Şeklin renk tonu: Accent (kaynak / genel), Secondary (hedef noktaları, karşılık çizgileri).</summary>
public enum OverlayTone
{
    Accent,
    Secondary,
}

/// <summary>Tıklanan nokta: beyaz daire ve isteğe bağlı etiket (ör. "1", "A").</summary>
public sealed record OverlayMarker(PointD Position, string? Label = null, OverlayTone Tone = OverlayTone.Accent) : OverlayShape;

/// <summary>Beyaz çerçeveli renk noktası (renklendirme).</summary>
public sealed record OverlaySwatch(PointD Position, byte R, byte G, byte B) : OverlayShape;

/// <summary>"+" işareti (döndürme merkezi). Soluk: varsayılan merkez.</summary>
public sealed record OverlayCross(PointD Position, bool Faint = false) : OverlayShape;

public enum OverlayLineStyle
{
    /// <summary>Vurgu renginde kesikli çizgi.</summary>
    Dashed,

    /// <summary>Henüz tamamlanmamış seçim için soluk lastik çizgi.</summary>
    Faint,

    /// <summary>Uçta ok başı olan düz çizgi (taşıma vektörü).</summary>
    Arrow,
}

/// <summary>A ile B arasındaki doğru parçası.</summary>
public sealed record OverlaySegment(PointD A, PointD B, OverlayLineStyle Style = OverlayLineStyle.Dashed, OverlayTone Tone = OverlayTone.Accent)
    : OverlayShape;

/// <summary>A ve B'den geçen, görüntü sınırlarına kadar uzatılmış doğru (aynalama ekseni).</summary>
public sealed record OverlayInfiniteLine(PointD A, PointD B, bool Faint = false) : OverlayShape;

/// <summary>Kesikli seçim dikdörtgeni.</summary>
public sealed record OverlayRect(PointD A, PointD B) : OverlayShape;

/// <summary>Kapalı çokgen (ör. döndürülmüş görüntü çerçevesi).</summary>
public sealed record OverlayPolygon(IReadOnlyList<PointD> Points, OverlayTone Tone = OverlayTone.Accent) : OverlayShape;

/// <summary>
/// Fırça imleci: dış çizgi fırçanın sınırı, iç soluk çizgi tam bulanıklığın bittiği (kenar yumuşatmanın
/// başladığı) sınır. <paramref name="Square"/> ise kare, değilse daire.
/// </summary>
public sealed record OverlayBrush(PointD Center, double Radius, double InnerRadius, bool Square) : OverlayShape;

/// <summary>Bir noktanın yanında küçük bilgi etiketi (ör. "320 × 240", "θ = 30°").</summary>
public sealed record OverlayLabel(PointD Position, string Text) : OverlayShape;
