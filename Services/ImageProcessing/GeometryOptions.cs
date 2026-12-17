using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Ters eşlemede kaynak görüntüden renk okuma (yeniden örnekleme) yöntemi.</summary>
public enum Interpolation
{
    /// <summary>En yakın komşu: hedef pikselin düştüğü kaynak piksel aynen kopyalanır (piksel tekrarı).</summary>
    NearestNeighbor,

    /// <summary>Bilinear: en yakın 4 kaynak pikselin uzaklığa göre ağırlıklı ortalaması.</summary>
    Bilinear,
}

/// <summary>Döndürme algoritması.</summary>
public enum RotationMethod
{
    /// <summary>İleri eşleme: her kaynak piksel hedefe taşınır; oluşan boşluklar komşu ortalamasıyla doldurulabilir.</summary>
    ForwardMapping,

    /// <summary>Ters eşleme: her hedef piksel için kaynak konum hesaplanır ve bilinear interpolasyonla okunur.</summary>
    InverseBilinear,

    /// <summary>Üç ardışık kaydırma (yatay → dikey → yatay) ile döndürme (Paeth yöntemi).</summary>
    ThreeShear,
}

/// <summary>Ölçekleme oranının giriş biçimi.</summary>
public enum ScaleMode
{
    /// <summary>Tek yüzde değeri, iki eksene birden (ör. %150).</summary>
    Percent,

    /// <summary>Ayrı yatay / dikey çarpanlar.</summary>
    Separate,
}

/// <summary>Döndürme ayarları.</summary>
/// <param name="AngleDegrees">Derece; pozitif değer saat yönünün TERSİNE (↺) döndürür.</param>
/// <param name="Center">Döndürme merkezi (piksel koordinatı). null ise görüntünün ortası.</param>
/// <param name="FitCanvas">true ise tuval, dönen görüntünün köşeleri kesilmeyecek şekilde büyütülür.</param>
/// <param name="FillHoles">Yalnızca ileri eşlemede: alias boşlukları komşu ortalamasıyla doldurulsun mu.</param>
public sealed record RotationOptions(
    double AngleDegrees,
    PointD? Center,
    RotationMethod Method,
    bool FitCanvas,
    bool FillHoles = true);

/// <summary>Perspektif düzeltmede noktaların seçilme biçimi.</summary>
public enum PerspectiveMode
{
    /// <summary>Önce kaynak dörtgenin 4 köşesi (1–4), sonra hedef dörtgenin 4 köşesi (a–d) tıklanır.</summary>
    EightPoint,

    /// <summary>Yalnızca eğik nesnenin 4 köşesi tıklanır; hedef otomatik olarak dikdörtgen hesaplanır.</summary>
    FourPoint,
}

/// <summary>Perspektif dönüşümün uygulanma yöntemi.</summary>
public enum PerspectiveMethod
{
    /// <summary>İleri eşleme (H): kaynak pikseller hedefe taşınır; boşluklar 3×3 komşu ortalamasıyla doldurulabilir.</summary>
    ForwardMapping,

    /// <summary>Ters eşleme (H⁻¹): her hedef piksel kaynaktan bilinear interpolasyonla okunur.</summary>
    InverseBilinear,
}

/// <summary>Perspektif dönüşüm ayarları.</summary>
/// <param name="Source">Kaynak dörtgenin 4 köşesi (piksel koordinatı).</param>
/// <param name="Target">Her kaynak köşenin hedefteki karşılığı (çıktı görüntüsünün koordinatlarında).</param>
/// <param name="FillHoles">Yalnızca ileri eşlemede: boş kalan pikseller 3×3 komşu ortalamasıyla doldurulsun mu.</param>
public sealed record PerspectiveOptions(
    IReadOnlyList<PointD> Source,
    IReadOnlyList<PointD> Target,
    int OutputWidth,
    int OutputHeight,
    PerspectiveMethod Method,
    bool FillHoles = true);

/// <summary>Geometrik dönüşümlerin hem algoritmalar hem de ekran önizlemesi tarafından paylaşılan matematiği.</summary>
public static class GeometryMath
{
    /// <summary>
    /// Noktayı <paramref name="center"/> etrafında <paramref name="degrees"/> derece saat yönünün tersine döndürür.
    /// Görüntü koordinatlarında y aşağı doğru arttığı için matris [[cos, sin], [−sin, cos]] biçimindedir.
    /// </summary>
    public static PointD RotateCcw(PointD p, PointD center, double degrees)
    {
        double t = degrees * Math.PI / 180.0;
        double c = Math.Cos(t);
        double s = Math.Sin(t);
        double dx = p.X - center.X;
        double dy = p.Y - center.Y;
        return new PointD(center.X + c * dx + s * dy, center.Y - s * dx + c * dy);
    }

    /// <summary>Genişlik × yükseklik dikdörtgeninin köşelerini merkez etrafında döndürür (saat yönünde sırayla).</summary>
    public static PointD[] RotatedFrame(int width, int height, PointD center, double degrees) =>
    [
        RotateCcw(new PointD(0, 0), center, degrees),
        RotateCcw(new PointD(width, 0), center, degrees),
        RotateCcw(new PointD(width, height), center, degrees),
        RotateCcw(new PointD(0, height), center, degrees),
    ];

    /// <summary>Ekranda (y aşağı) saat yönünün tersine artan açı, derece: atan2(−(y − cy), x − cx).</summary>
    public static double ScreenAngle(PointD p, PointD center) =>
        Math.Atan2(-(p.Y - center.Y), p.X - center.X) * 180.0 / Math.PI;

    /// <summary>Açı farkını (−180, 180] aralığına getirir.</summary>
    public static double NormalizeDelta(double degrees)
    {
        degrees %= 360.0;
        if (degrees > 180.0) degrees -= 360.0;
        if (degrees <= -180.0) degrees += 360.0;
        return degrees;
    }
}
