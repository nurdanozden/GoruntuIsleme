using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

// =====================================================================
// Gece görüşü
// =====================================================================

/// <param name="Strength">Aydınlatma gücü (0–100).</param>
/// <param name="Local">Karanlık bölgeler, aydınlık bölgelerden daha çok açılır (ışık kaynakları patlamaz).</param>
/// <param name="Denoise">Karanlıkta beliren noktasal gürültü önce 3×3 medyan ile temizlenir.</param>
/// <param name="GreenTint">Sonuç, gece görüş dürbünü gibi yeşil tonda verilir.</param>
public sealed record NightVisionOptions(int Strength, bool Local = true, bool Denoise = true, bool GreenTint = false);

// =====================================================================
// Noktalardan renklendirme
// =====================================================================

/// <summary>Siyah-beyaz fotoğrafta kullanıcının rengini belirlediği nokta.</summary>
public sealed record ColorHint(PointD Position, byte R, byte G, byte B);

// =====================================================================
// Hough dönüşümü
// =====================================================================

/// <param name="Threshold">Canny üst eşiği; alt eşik bunun 0,4 katıdır.</param>
/// <param name="Sensitivity">1–100: büyüdükçe daha zayıf (kısa, kesikli) şekiller de bulunur.</param>
/// <param name="MaxCount">En güçlü kaç şekil çizilecek.</param>
public sealed record HoughOptions(int Threshold, int Sensitivity, int MaxCount)
{
    /// <summary>Yalnızca doğrularda: true ise doğru görüntü boyunca uzatılır, false ise kenarın olduğu parça çizilir.</summary>
    public bool ExtendLines { get; init; }

    /// <summary>Yalnızca dairelerde: aranacak en küçük / en büyük yarıçap (piksel).</summary>
    public int MinRadius { get; init; } = 15;

    public int MaxRadius { get; init; } = 120;
}

/// <param name="Rho">Orijinin (sol üst köşe) doğruya dik uzaklığı, piksel.</param>
/// <param name="AngleDegrees">Doğrunun yatayla yaptığı açı: 0° yatay, saat yönünün tersine artar.</param>
/// <param name="Votes">Bu doğruya oy veren kenar pikseli sayısı.</param>
public sealed record HoughLine(double Rho, double AngleDegrees, int Votes);

public sealed record HoughCircle(double CenterX, double CenterY, double Radius);

public sealed record HoughLineResult(ImageData Image, IReadOnlyList<HoughLine> Lines);

public sealed record HoughCircleResult(ImageData Image, IReadOnlyList<HoughCircle> Circles);

// =====================================================================
// İki görüntü / sabit sayı ile aritmetik
// =====================================================================

public enum ArithmeticOperation
{
    Subtract,
    AbsoluteDifference,
    Multiply,
    Divide,
}

/// <summary>0–255 dışına taşan sonuçların yönetimi.</summary>
public enum OverflowMode
{
    /// <summary>Sınırda sabitlenir.</summary>
    Clamp,

    /// <summary>Başa sarar: 255'ten sonra yeniden 0'dan başlar (280 → 24).</summary>
    Wrap,

    /// <summary>Tüm sonuçlar en küçük–en büyük değere göre 0–255'e yayılır.</summary>
    Normalize,
}

/// <summary>Cam yansıması giderme ayarları.</summary>
/// <param name="Threshold">Karanlık çekimde bundan parlak olan bölgeler dışarının manzarasıdır.</param>
/// <param name="Feather">Alanlar arası yumuşak geçişin genişliği (piksel).</param>
/// <param name="Window">null değilse cam alanı eşik yerine bu çokgendir.</param>
public sealed record ReflectionOptions(int Threshold, int Feather, PolygonRegion? Window = null);
