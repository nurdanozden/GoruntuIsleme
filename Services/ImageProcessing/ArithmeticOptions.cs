using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

// =====================================================================
// İki görüntüyü toplama
// =====================================================================

public enum AdditionMode
{
    /// <summary>α·P1 + β·P2, 0–255'e kırpılır.</summary>
    Weighted,

    /// <summary>Ağırlıklar ortalama parlaklıklardan bulunur; koyu görüntü daha büyük ağırlık alır.</summary>
    BrightnessBalanced,

    /// <summary>P1 + P2 kırpılmadan toplanır, sonuç min-max ile [0, 255]'e yayılır.</summary>
    Normalized,
}

/// <param name="Alpha">Birinci görüntünün ağırlığı (yalnızca <see cref="AdditionMode.Weighted"/>).</param>
/// <param name="Beta">İkinci görüntünün ağırlığı (yalnızca <see cref="AdditionMode.Weighted"/>).</param>
public sealed record AdditionOptions(AdditionMode Mode, double Alpha = 1, double Beta = 1);

/// <param name="Alpha">Kullanılan birinci ağırlık.</param>
/// <param name="Beta">Kullanılan ikinci ağırlık.</param>
/// <param name="Average1">Birinci görüntünün ortalama parlaklığı (0–255).</param>
/// <param name="Average2">İkinci görüntünün ortalama parlaklığı (0–255).</param>
/// <param name="Minimum">Ağırlıklı toplamın kırpma / normalizasyon öncesi en küçük kanal değeri.</param>
/// <param name="Maximum">Ağırlıklı toplamın kırpma / normalizasyon öncesi en büyük kanal değeri.</param>
/// <param name="ClippedRatio">255'i aştığı için kırpılan kanal değerlerinin oranı (0–1).</param>
public sealed record AdditionResult(
    ImageData Image,
    double Alpha,
    double Beta,
    double Average1,
    double Average2,
    double Minimum,
    double Maximum,
    double ClippedRatio);

// =====================================================================
// Hareket algılama
// =====================================================================

public enum MotionView
{
    /// <summary>Ana görüntü üzerinde hedef işaretleri.</summary>
    Marked,

    /// <summary>Mutlak fark görüntüsü |P1 − P2|.</summary>
    Difference,

    /// <summary>Eşikleme ve temizlikten sonra kalan hedef pikselleri (siyah-beyaz).</summary>
    Mask,
}

/// <param name="Threshold">Farkı bundan büyük olan pikseller hareketlidir (0–255).</param>
/// <param name="MinArea">Bundan küçük bileşenler gürültü sayılır (px²).</param>
/// <param name="Opening">Etiketlemeden önceki açma işleminin şablonu; null: açma yapılmaz.</param>
/// <param name="DrawDeviation">Görüntü ortasından en büyük hedefe dx / dy çizgileri çizilir.</param>
public sealed record MotionOptions(
    int Threshold,
    int MinArea,
    StructuringElement? Opening,
    MotionView View = MotionView.Marked,
    bool DrawDeviation = true)
{
    /// <summary>
    /// Sallanan yaprak / dal gibi dağınık hareket elenir: değişen pikselleri sınır kutusunun %30'undan azını dolduran
    /// parçalar hedef sayılmaz.
    /// </summary>
    public bool IgnoreScattered { get; init; }
}

/// <summary>Algılanan hareketli nesne. Numaralar alana göre büyükten küçüğe verilir: 1 = ana hedef.</summary>
/// <param name="CenterX">Ağırlık merkezi (piksel indeksi cinsinden).</param>
/// <param name="DeltaX">Merkezin görüntü ortasından yatay sapması; pozitif = sağda.</param>
/// <param name="DeltaY">Merkezin görüntü ortasından dikey sapması; pozitif = aşağıda.</param>
public sealed record MotionTarget(
    int Number, int Area, int X1, int Y1, int X2, int Y2,
    double CenterX, double CenterY, double DeltaX, double DeltaY)
{
    public int Width => X2 - X1 + 1;
    public int Height => Y2 - Y1 + 1;
}

/// <param name="NoiseCount">Alanı alt sınırın altında kaldığı için elenen bileşen sayısı.</param>
/// <param name="ChangedRatio">Farkı eşiği aşan piksellerin oranı (temizlikten önce, 0–1).</param>
public sealed record MotionResult(
    ImageData Image,
    IReadOnlyList<MotionTarget> Targets,
    int NoiseCount,
    double ChangedRatio);

// =====================================================================
// Gölge temizleme
// =====================================================================

public enum ShadowOutput
{
    Color,
    Grayscale,
    BlackWhite,
}

/// <param name="WindowSize">Zemin ışığını tahmin eden ortalama filtresinin kenarı (tek sayı).</param>
/// <param name="StrengthenText">
/// false: Orijinal − Zemin + 255. true: zemin tahminine yazı karışmasın diye önce pencere boyunda kapama yapılır ve fark
/// yerel ışığa bölünür (255 / Zemin ile çarpılır); gölgede kalan yazı da aydınlıktaki kadar koyu çıkar.
/// </param>
/// <param name="Threshold">Siyah-beyaz çıktının eşiği (gri ≥ eşik → beyaz); null: Otsu ile otomatik.</param>
public sealed record ShadowRemovalOptions(
    int WindowSize,
    ShadowOutput Output,
    bool StrengthenText = false,
    int? Threshold = null)
{
    public const int MinWindow = 3, MaxWindow = 201;
}

// =====================================================================
// Filigran
// =====================================================================

public enum WatermarkLayout
{
    Centered,
    Tiled,
}

/// <param name="FontSize">Yazı boyutu (em), piksel.</param>
/// <param name="AngleDegrees">Saat yönünde derece: −45° yazıyı sol alttan sağ üste çapraz yerleştirir.</param>
/// <param name="Opacity">0 (görünmez) – 1 (opak).</param>
/// <param name="TileGap">Döşemede komşu yazılar arasındaki boşluk, yazı boyutunun katı.</param>
public sealed record WatermarkOptions(
    string Text,
    double FontSize,
    double AngleDegrees,
    double Opacity,
    (byte R, byte G, byte B) Color,
    WatermarkLayout Layout,
    double TileGap = 1.5)
{
    public const int MaxTextLength = 200;
}
