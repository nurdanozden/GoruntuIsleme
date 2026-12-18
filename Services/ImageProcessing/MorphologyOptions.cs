using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>3×3 yapısal eleman (şablon).</summary>
public enum StructuringElement
{
    /// <summary>9'luk: merkez + 8 komşu.</summary>
    Square,

    /// <summary>5'lik: merkez + yatay/dikey 4 komşu.</summary>
    Cross,
}

public enum MorphologyOperation
{
    Erosion,
    Dilation,

    /// <summary>Önce aşındırma, sonra yayma.</summary>
    Opening,

    /// <summary>Önce yayma, sonra aşındırma.</summary>
    Closing,

    /// <summary>Orijinal − aşındırılmış.</summary>
    ErosionEdge,
}

/// <summary>Ön planı belirleyen RGB aralığı: üç kanalı da kendi aralığında olan pikseller aktiftir (beyaz).</summary>
public sealed record ColorRange(ChannelBounds Red, ChannelBounds Green, ChannelBounds Blue)
{
    public override string ToString() => $"R{Red} G{Green} B{Blue}";
}

/// <param name="Range">
/// null: işlem her renk kanalında komşuluk min/max'ı olarak uygulanır (siyah-beyaz görüntüde ikili morfolojiye eşittir).
/// Dolu: önce bu aralıktan siyah-beyaz maske çıkarılır, işlem maskeye uygulanır.
/// </param>
public sealed record MorphologyOptions(StructuringElement Element, MorphologyOperation Operation, ColorRange? Range = null);

// =====================================================================
// Nesne etiketleme ve sayma
// =====================================================================

public enum ObjectPolarity
{
    /// <summary>Zemin, görüntünün kenarlarındaki çoğunluktan anlaşılır.</summary>
    Auto,

    /// <summary>Açık zemin üzerinde koyu nesneler.</summary>
    DarkObjects,

    /// <summary>Koyu zemin üzerinde açık nesneler.</summary>
    LightObjects,
}

public enum ObjectClass
{
    Walnut,
    Hazelnut,
    Lira1,
    Kurus50,
    Kurus25,

    /// <summary>Para modunda dairesel olmayan veya çapı hiçbir paraya uymayan nesne (toplama katılmaz).</summary>
    Unknown,
}

/// <summary>Nesneleri sınıflandırma kuralı.</summary>
public abstract record ObjectClassifier;

/// <summary>Alanı <paramref name="SplitArea"/> ve üzeri olan nesneler ceviz, altındakiler fındıktır.</summary>
public sealed record NutClassifier(int SplitArea) : ObjectClassifier;

/// <summary>Piksel cinsinden elle verilen çap sınırları: çap ≥ sınır ise o para (25 Kr: 50 Kr sınırının altı).</summary>
public sealed record CoinDiameterClassifier(double Kurus50From, double Lira1From) : ObjectClassifier;

/// <summary>
/// Piksel/mm ölçeği görüntüdeki en büyük dairesel nesneden bulunur: o nesne <paramref name="Largest"/> kabul edilir,
/// diğerleri gerçek para çaplarının orta noktalarına göre ayrılır.
/// </summary>
public sealed record CoinRatioClassifier(ObjectClass Largest) : ObjectClassifier;

/// <param name="Threshold">Gri eşik: koyu nesne = gri &lt; eşik, açık nesne = gri ≥ eşik. null: Otsu ile otomatik.</param>
/// <param name="Opening">Etiketlemeden önce uygulanacak açma işleminin şablonu; null: açma yapılmaz.</param>
/// <param name="FillHoles">Nesne içindeki kapalı boşluklar (parlama, kabartma) nesneye katılır.</param>
/// <param name="MinArea">Bundan küçük bileşenler gürültü sayılır.</param>
/// <param name="BlackBackground">true: nesneler siyah zemine, false: orijinal görüntünün üzerine boyanır.</param>
public sealed record ObjectCountOptions(
    ObjectPolarity Polarity,
    int? Threshold,
    StructuringElement? Opening,
    bool FillHoles,
    int MinArea,
    bool BlackBackground,
    ObjectClassifier Classifier)
{
    /// <summary>Paraların yazı / tura yüzü kabartma yoğunluğundan tahmin edilir.</summary>
    public bool DetectFaces { get; init; }

    /// <summary>Tahmin edilen yüzler yer değiştirir (paranın basımına göre kabartma ters dağılabilir).</summary>
    public bool SwapFaces { get; init; }
}

public enum CoinFace
{
    /// <summary>Yazı.</summary>
    Tails,

    /// <summary>Tura.</summary>
    Heads,
}

/// <summary>Bağlı bileşen. Sınır kutusunun köşeleri nesneye dahil piksellerdir (x2, y2 dahil).</summary>
/// <param name="Circularity">Alan / (π · Rmax²): daire ≈ 1, kare ≈ 0,64.</param>
public sealed record DetectedObject(int Number, int Area, int X1, int Y1, int X2, int Y2, double Circularity, ObjectClass Class)
{
    /// <summary>Para yüzü tahmini; istenmediyse veya nesne para değilse null.</summary>
    public CoinFace? Face { get; init; }

    public int Width => X2 - X1 + 1;
    public int Height => Y2 - Y1 + 1;

    /// <summary>Sınır kutusunun genişlik ve yükseklik ortalaması (px).</summary>
    public double Diameter => (Width + Height) / 2.0;
}

/// <param name="Threshold">Kullanılan gri eşik (Otsu seçiliyse hesaplanan değer); görüntü tek renkse null.</param>
/// <param name="NoiseCount">Alanı alt sınırın altında kaldığı için elenen bileşen sayısı.</param>
/// <param name="CoinLimits">Para modunda kullanılan piksel sınırları (50 Kr ve 1 TL için alt çap).</param>
public sealed record ObjectCountResult(
    ImageData Image,
    IReadOnlyList<DetectedObject> Objects,
    int? Threshold,
    int NoiseCount,
    (double Kurus50From, double Lira1From)? CoinLimits)
{
    public int Count(ObjectClass type) => Objects.Count(o => o.Class == type);

    /// <summary>
    /// Alanları iki gruba en iyi ayıran değer (tek boyutlu Otsu, grupların komşu iki alanının ortası). Büyük grubun
    /// ortalaması küçüğünkinin 1,5 katından azsa nesneler tek tür kabul edilir ve null döner.
    /// </summary>
    public int? SuggestSplitArea()
    {
        double[] areas = Objects.Select(o => (double)o.Area).Order().ToArray();
        double total = areas.Sum(), lowSum = 0, best = 0;
        int? split = null;
        for (int k = 1; k < areas.Length; k++)
        {
            lowSum += areas[k - 1];
            double low = lowSum / k, high = (total - lowSum) / (areas.Length - k);
            double variance = k * (double)(areas.Length - k) * (high - low) * (high - low);
            if (variance > best)
            {
                best = variance;
                split = high >= 1.5 * low ? (int)Math.Round((areas[k - 1] + areas[k]) / 2) : null;
            }
        }
        return split;
    }
}

// =====================================================================
// Arka plan çıkarma
// =====================================================================

/// <summary>Arka plan rengi ve toleransı: renge Öklid uzaklığı ≤ tolerans olan pikseller arka plandır.</summary>
public sealed record BackgroundKey(byte R, byte G, byte B, int Tolerance);

public enum CompositeFit
{
    /// <summary>Çıktı mevcut görüntünün boyutundadır; yeni arka plan en-boy oranı korunarak kaplar (taşan kısım kırpılır).</summary>
    BackgroundToForeground,

    /// <summary>Çıktı yeni arka planın boyutundadır; ön plan en-boy oranı korunarak sığdırılır (alta, ortaya).</summary>
    ForegroundToBackground,
}
