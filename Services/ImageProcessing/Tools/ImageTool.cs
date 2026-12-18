using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing.Tools;

/// <summary>Sol menüdeki kategori ve araçları.</summary>
/// <param name="Glyph">Segoe Fluent Icons / MDL2 Assets karakter kodu.</param>
public sealed record ToolCategory(string Title, string Glyph, IReadOnlyList<ImageTool> Tools);

/// <summary>
/// Sol paneldeki açılır bir araç kartı: ortak parametreler + bu parametrelerle çalışan bir veya daha
/// fazla aksiyon butonu (ör. "Döndürme" kartı: açı parametresi, "Döndür" ve "Ters Yöne" aksiyonları).
/// </summary>
/// <param name="Glyph">Segoe Fluent Icons / MDL2 Assets karakter kodu.</param>
public sealed record ImageTool(
    string Name,
    string Description,
    string Glyph,
    IReadOnlyList<OperationParameter> Parameters,
    IReadOnlyList<ToolAction> Actions)
{
    /// <summary>
    /// true ise kart açıkken parametre her değiştiğinde ilk aksiyon önizleme olarak uygulanır
    /// (geçmişe yazılmaz); "Uygula" ile kalıcı hale gelir.
    /// </summary>
    public bool LivePreview { get; init; }

    /// <summary>
    /// Histogram grafiğinde dikey çizgiyle gösterilen ve grafiğe tıklayarak seçilebilen alt/üst sınır
    /// parametre çiftleri (ör. kontrast germe X1/X2).
    /// </summary>
    public IReadOnlyList<HistogramRange> HistogramRanges { get; init; } = [];

    /// <summary>true ise araç yüklü görüntü gerektirmez (ör. matristen görüntü üretme); görüntü yokken de çalışır.</summary>
    public bool WorksWithoutImage { get; init; }

    /// <summary>Aksiyon butonlarının sütun sayısı; null ise buton sayısına göre otomatik.</summary>
    public int? ActionColumns { get; init; }

    /// <summary>true ise butonlar eşdeğer seçeneklerdir (ör. kanallar); hiçbiri öne çıkarılmaz.</summary>
    public bool HasEqualActions { get; init; }

    /// <summary>
    /// Kartın sekmeleri; boşsa tüm parametre ve aksiyonlar alt alta gösterilir. Sekme yalnızca görünümü değiştirir:
    /// gizli sekmelerdeki parametreler değerini korur ve algoritmalara iletilir.
    /// </summary>
    public IReadOnlyList<string> Tabs { get; init; } = [];

    /// <summary>Canlı önizlemede kullanılacak aksiyonun sırası; null ise ilk aksiyon.</summary>
    public Func<OperationArguments, int>? PreviewAction { get; init; }
}

/// <summary>Histogramdan seçilebilen bir [alt, üst] sınır çifti.</summary>
/// <param name="Channel">Sınırın ait olduğu kanal; <see cref="HistogramChannel.Luminance"/> ortak sınır demektir.</param>
/// <param name="LowKey">Alt sınır parametresinin anahtarı (IntRangeParameter).</param>
/// <param name="HighKey">Üst sınır parametresinin anahtarı (IntRangeParameter).</param>
public sealed record HistogramRange(
    HistogramChannel Channel,
    string LowKey,
    string HighKey,
    string LowLabel,
    string HighLabel);

/// <summary>Bir araç kartındaki uygulama butonu.</summary>
/// <param name="Label">Buton metni (kısa).</param>
/// <param name="ToolTip">Butonun ne yaptığına dair açıklama.</param>
/// <param name="HistoryName">Geçmiş ve durum çubuğunda görünecek ad (parametreler dahil).</param>
/// <param name="Apply">Algoritma. Arka plan iş parçacığında çağrılır.</param>
public sealed record ToolAction(
    string Label,
    string ToolTip,
    Func<OperationArguments, string> HistoryName,
    Func<ImageData, OperationArguments, ImageData> Apply)
{
    /// <summary>
    /// Bu aksiyona özgü ek çalıştırma koşulu (ör. "Eksene Göre Aynala" yalnızca eksen seçiliyken).
    /// null ise yalnızca aracın genel hazır olma durumu dikkate alınır.
    /// </summary>
    public Func<OperationArguments, bool>? EnabledWhen { get; init; }

    /// <summary>Butonun gösterileceği sekme (<see cref="ImageTool.Tabs"/> içinden); null ise her zaman görünür.</summary>
    public string? Tab { get; init; }

    /// <summary>Görüntünün yanında kartta gösterilecek bir sonuç da üreten algoritma (bkz. <see cref="WithResult"/>).</summary>
    public Func<ImageData, OperationArguments, (ImageData Image, AnalysisResult Result)>? ApplyWithResult { get; private init; }

    /// <summary>Sonucun yazılacağı <see cref="ResultParameter"/>'ın anahtarı.</summary>
    public string? ResultKey { get; private init; }

    /// <summary>Hem görüntüyü değiştiren hem de kartta sonuç gösteren aksiyon (ör. nesne sayma).</summary>
    public static ToolAction WithResult(
        string label,
        string toolTip,
        Func<OperationArguments, string> historyName,
        string resultKey,
        Func<ImageData, OperationArguments, (ImageData Image, AnalysisResult Result)> apply) =>
        new(label, toolTip, historyName, (image, args) => apply(image, args).Image)
        {
            ApplyWithResult = apply,
            ResultKey = resultKey,
        };
}
