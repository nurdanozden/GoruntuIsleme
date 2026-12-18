namespace GoruntuIsleme.Services.ImageProcessing.Tools;

/// <summary>Bir aracın kullanıcı tarafından ayarlanabilen parametresi (UI'dan bağımsız tanım).</summary>
public abstract record OperationParameter(string Key, string Label)
{
    /// <summary>
    /// Parametrenin ne zaman gösterileceği (ör. yalnızca "RGB" modu seçiliyken).
    /// null ise her zaman görünür. Diğer parametrelerin anlık değerleriyle değerlendirilir.
    /// </summary>
    public Func<OperationArguments, bool>? VisibleWhen { get; init; }

    /// <summary>
    /// true ise aynı anahtarlı parametre birden fazla araçta tek bir ortak değer olarak kullanılır
    /// (ör. bulanıklaştırma filtresi hem "Bulanıklaştırma" hem "Poligon" kartında aynı seçimdir).
    /// </summary>
    public bool IsShared { get; init; }

    /// <summary>
    /// Parametrenin gösterileceği sekme (<see cref="ImageTool.Tabs"/> içinden). null ise sekmelerin üstünde,
    /// her zaman görünür. Sekmesiz kartlarda kullanılmaz.
    /// </summary>
    public string? Tab { get; init; }

    /// <summary>
    /// false ise değer algoritmaya iletilir ama bu kartta gösterilmez (ör. başka bir karttan ayarlanan ortak filtre).
    /// </summary>
    public bool IsDisplayed { get; init; } = true;

    /// <summary>true ise kartın varsayılan olarak kapalı "Gelişmiş ayarlar" bölümünde gösterilir.</summary>
    public bool IsAdvanced { get; init; }
}

/// <summary>Slider ile seçilen tamsayı parametre; isteğe bağlı hızlı seçim (preset) değerleri vardır.</summary>
/// <param name="Format">Seçili değerin gösterim metni (ör. v => $"{v} px"). null ise sayı gösterilir.</param>
public sealed record IntRangeParameter(
    string Key,
    string Label,
    int Minimum,
    int Maximum,
    int Default,
    IReadOnlyList<int>? Presets = null,
    Func<int, string>? Format = null) : OperationParameter(Key, Label)
{
    /// <summary>Değerin yanında elle yazılabilen sayısal kutu gösterilir.</summary>
    public bool AllowTextInput { get; init; }
}

/// <summary>Slider ile seçilen ondalıklı parametre (ör. gamma 0.1–3.0).</summary>
public sealed record DoubleRangeParameter(
    string Key,
    string Label,
    double Minimum,
    double Maximum,
    double Default,
    double Step,
    IReadOnlyList<double>? Presets = null,
    Func<double, string>? Format = null) : OperationParameter(Key, Label)
{
    public bool AllowTextInput { get; init; }
}

/// <summary>Sabit seçenekler arasından seçim (segment butonlar olarak gösterilir).</summary>
public sealed record ChoiceParameter(
    string Key,
    string Label,
    IReadOnlyList<ChoiceOption> Options,
    int DefaultIndex = 0) : OperationParameter(Key, Label)
{
    /// <summary>Satır başına seçenek sayısı; 0 ise hepsi tek satırda.</summary>
    public int Columns { get; init; }
}

public sealed record ChoiceOption(string Label, object Value, string? ToolTip = null);

/// <summary>
/// Görüntü üzerinde çizilen poligon seçimi (ROI). Değeri <see cref="Models.PolygonRegion"/>'dır;
/// seçim yapılmadıkça aracın aksiyonları devre dışıdır.
/// </summary>
public sealed record RegionParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    /// <summary>true ise seçim yapılmadan da aracın aksiyonları çalışır.</summary>
    public bool IsOptional { get; init; }
}

/// <summary>
/// Değer taşımayan, yalnızca bilgi gösteren satır: başlık ve isteğe bağlı olarak diğer parametrelere göre
/// hesaplanan metin (ör. kullanım ipucu).
/// </summary>
public sealed record InfoParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public Func<OperationArguments, string?>? Text { get; init; }
}

/// <summary>
/// Görüntü üzerinde fareyle boyama (blur fırçası). Fare basılıp bırakılana kadar yapılan her darbe tek bir
/// işlem olarak geçmişe yazılır.
/// </summary>
public sealed record BrushParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string ArmLabel { get; init; } = "Fırçayı Etkinleştir";

    public string Hint { get; init; } = string.Empty;

    /// <summary>Diğer parametrelerden fırça ayarları (boyut, şekil, kenar, filtre).</summary>
    public required Func<OperationArguments, BrushOptions> Options { get; init; }

    /// <summary>Geçmişte ve durum çubuğunda görünecek ad.</summary>
    public required Func<OperationArguments, string> HistoryName { get; init; }

    /// <summary>
    /// true döndüğünde darbe düz çizgi olarak çizilir: fare basılan noktadan imlecin bulunduğu noktaya tek doğru
    /// parçası (sürükledikçe güncellenir). Son çizilen düz çizgi parametrenin değeri olarak okunabilir
    /// (<see cref="CanvasPick"/>; serbest darbede null).
    /// </summary>
    public Func<OperationArguments, bool>? StraightLine { get; init; }
}

/// <summary>Kartta gösterilen renk skalası (ör. açı → renk eşlemesi).</summary>
public sealed record LegendParameter(string Key, string Label, IReadOnlyList<LegendEntry> Entries) : OperationParameter(Key, Label)
{
    /// <summary>Satır başına renk kutusu sayısı.</summary>
    public int Columns { get; init; } = 6;

    public string? Caption { get; init; }
}

/// <summary>Skaladaki tek renk ve etiketi.</summary>
public sealed record LegendEntry(byte R, byte G, byte B, string Text, string? ToolTip = null);

/// <summary>
/// Görüntüyü değiştirmeden ölçüm yapan buton ve sonuç kutusu (ör. çizgi açısı). Hesap arka planda mevcut
/// görüntü üzerinde yapılır; süre durum çubuğuna yazılır, geçmişe kayıt eklenmez.
/// </summary>
public sealed record AnalysisParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string ButtonLabel { get; init; } = "Hesapla";

    public string Hint { get; init; } = string.Empty;

    /// <summary>Durum çubuğunda görünecek işlem adı.</summary>
    public required Func<OperationArguments, string> OperationName { get; init; }

    /// <summary>Ölçüm. Arka plan iş parçacığında çağrılır.</summary>
    public required Func<Models.ImageData, OperationArguments, AnalysisResult> Compute { get; init; }
}

/// <summary>
/// Bir aksiyonun ürettiği sonucun gösterildiği kutu (ör. ceviz / fındık sayıları). Önizlemede ve uygulamada
/// <see cref="ToolAction.ResultKey"/> ile doldurulur, mevcut görüntü değişince temizlenir.
/// </summary>
public sealed record ResultParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string Hint { get; init; } = string.Empty;
}

/// <summary>
/// Görüntüye tıklayarak seçilen renk (damlalık). Değeri <see cref="PickedColor"/> veya seçilmediyse null'dır.
/// Seçim modu açıkken önizleme gizlenir; renk her zaman geçmişteki mevcut görüntüden okunur.
/// </summary>
public sealed record ColorPickParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string ArmLabel { get; init; } = "Renk Seç";

    public string Hint { get; init; } = string.Empty;
}

/// <summary>Renk paletinden seçilen renk (ör. filigran rengi). Değeri <see cref="Rgb"/>'dir.</summary>
public sealed record ColorParameter(string Key, string Label, Rgb Default) : OperationParameter(Key, Label);

public readonly record struct Rgb(byte R, byte G, byte B);

/// <summary>
/// Görüntüye tıklanarak yerleştirilen renkli noktalar (siyah-beyaz fotoğraf renklendirme). Değeri
/// <see cref="ColorHint"/> dizisidir; en az bir nokta konmadıkça aracın aksiyonları devre dışıdır.
/// </summary>
public sealed record ColorHintsParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string Hint { get; init; } = string.Empty;

    /// <summary>Tek tıkla seçilebilen hazır renkler.</summary>
    public IReadOnlyList<(string Name, Rgb Color)> Swatches { get; init; } = [];
}

/// <param name="Position">Tıklanan nokta (görüntü piksel koordinatı).</param>
public sealed record PickedColor(byte R, byte G, byte B, Models.PointD Position);

/// <summary>
/// Dosyadan yüklenen ikinci görüntü (ör. yeni arka plan). Değeri <see cref="LoadedImage"/> veya null'dır.
/// </summary>
public sealed record ImageFileParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string ButtonLabel { get; init; } = "Görsel Yükle";

    public string Hint { get; init; } = string.Empty;
}

/// <summary>Tek satırlık metin kutusu (ör. filigran yazısı). Değeri string'dir (hiçbir zaman null olmaz).</summary>
public sealed record TextParameter(string Key, string Label, string Default = "") : OperationParameter(Key, Label)
{
    public int MaxLength { get; init; } = 200;
}

public sealed record LoadedImage(string FileName, Models.ImageData Image);

/// <summary>Ölçüm sonucu: yan yana kutucuklar ve altında ayrıntı metni.</summary>
public sealed record AnalysisResult(IReadOnlyList<AnalysisCell> Cells, string? Details = null);

/// <param name="Title">Kutucuk başlığı (ör. "Sobel").</param>
/// <param name="Value">Büyük yazılan değer (ör. "30.0°").</param>
/// <param name="Caption">Değerin altındaki küçük açıklama.</param>
public sealed record AnalysisCell(string Title, string Value, string? Caption = null);

/// <summary>
/// Görüntüyü değiştirmeyen, yalnızca diğer parametrelerin değerlerini değiştiren buton
/// (ör. "İç / Dış İşlemleri Değiştir").
/// </summary>
public sealed record ButtonParameter(string Key, string Label) : OperationParameter(Key, Label)
{
    public string? ToolTip { get; init; }

    /// <summary>Tıklanınca yazılacak yeni parametre değerleri (anahtar → değer).</summary>
    public required Func<OperationArguments, IReadOnlyDictionary<string, object>> Click { get; init; }
}

/// <summary>Onay kutusu ile açılıp kapatılan seçenek (ör. "Tuvali genişlet").</summary>
public sealed record BoolParameter(string Key, string Label, bool Default = false) : OperationParameter(Key, Label)
{
    public string? ToolTip { get; init; }
}

/// <summary>
/// 8 bitin ayrı onay kutularıyla açılıp kapatıldığı maske. Değeri 0–255 arası int'tir; bit n, ağırlığı 2ⁿ olan
/// basamaktır (0 = LSB, 7 = MSB).
/// </summary>
public sealed record BitMaskParameter(string Key, string Label, int Default = 0xFF) : OperationParameter(Key, Label);

/// <summary>Görüntü üzerinde fareyle yapılan seçimin türü.</summary>
public enum CanvasPickMode
{
    /// <summary>1. nokta → 2. nokta (tıkla-tıkla veya sürükle): taşıma vektörü, ok olarak çizilir.</summary>
    Vector,

    /// <summary>İki nokta A, B: bu noktalardan geçen sonsuz doğru (aynalama ekseni).</summary>
    Axis,

    /// <summary>Sürükleyerek dikdörtgen (kırpma alanı), kesikli çerçeve ve G × Y bilgisiyle.</summary>
    Rectangle,

    /// <summary>Tıkla: döndürme merkezi (+ işareti). Sürükle: merkez etrafında açı değiştirme.</summary>
    Center,

    /// <summary>Görüntünün bir kenarını sürükle: karşı kenar sabit kalacak biçimde eğme.</summary>
    ShearEdges,

    /// <summary>Köşeden sürükle: orantılı, kenardan sürükle: tek eksende ölçekleme.</summary>
    ScaleHandles,
}

/// <summary>
/// Görüntü üzerinde fareyle seçilen geometri (görüntü piksel koordinatlarında). Değeri <see cref="CanvasPick"/>
/// veya seçim yapılmadıysa null'dır.
/// </summary>
public sealed record CanvasPickParameter(string Key, string Label, CanvasPickMode Mode) : OperationParameter(Key, Label)
{
    /// <summary>true ise seçim yapılmadan aracın aksiyonları çalıştırılamaz.</summary>
    public bool IsRequired { get; init; }

    /// <summary>Kartta gösterilen kısa kullanım ipucu.</summary>
    public string Hint { get; init; } = string.Empty;

    /// <summary>Seçimi açıp kapatan butonun metni.</summary>
    public string ArmLabel { get; init; } = "Fareyle Seç";

    /// <summary>
    /// Seçim değiştikçe (sürükleme sırasında da) diğer parametrelere yazılacak değerler
    /// (ör. taşıma vektörü → dx, dy sürgüleri).
    /// </summary>
    public Func<CanvasPick, IReadOnlyDictionary<string, object>>? WriteBack { get; init; }

    /// <summary>
    /// <see cref="CanvasPickMode.ShearEdges"/> / <see cref="CanvasPickMode.ScaleHandles"/>: fare bırakılınca yatay ve
    /// dikey çarpandan diğer parametrelere yazılacak değerler; ardından aracın ilk aksiyonu uygulanır.
    /// </summary>
    public Func<double, double, IReadOnlyDictionary<string, object>>? FactorWriteBack { get; init; }

    /// <summary>Sürükleyip bırakma uygulandıktan sonra parametrelere yazılacak değerler (ör. eğme sıfırlanır).</summary>
    public IReadOnlyDictionary<string, object>? ResetAfterDrag { get; init; }

    /// <summary><see cref="CanvasPickMode.Center"/> modunda sürüklemeyle değiştirilecek açı parametresinin anahtarı.</summary>
    public string? DragAngleKey { get; init; }

    /// <summary>
    /// Bu anahtardaki <see cref="BoolParameter"/> işaretliyse, seçim fare bırakılarak tamamlandığında onay
    /// sorulur ve aracın ilk aksiyonu uygulanır (ör. kırpma).
    /// </summary>
    public string? ConfirmApplyKey { get; init; }
}

/// <summary>
/// Görüntü üzerinde sırayla tıklanan N nokta (ör. perspektif düzeltmede 1–4 kaynak ve a–d hedef köşeleri).
/// Değeri tıklanan noktaların dizisidir (<see cref="Models.PointD"/>[]); gereken sayıda nokta seçilene kadar
/// aracın aksiyonları devre dışıdır. Noktalar sonradan sürüklenerek düzeltilebilir.
/// </summary>
/// <param name="PointLabels">Her noktanın işaretçi etiketi; uzunluğu en fazla nokta sayısıdır.</param>
public sealed record PointSetParameter(string Key, string Label, IReadOnlyList<string> PointLabels) : OperationParameter(Key, Label)
{
    /// <summary>Diğer parametrelere göre gereken nokta sayısı (ör. mod 4 / 8). null ise etiket sayısı kadar.</summary>
    public Func<OperationArguments, int>? RequiredCount { get; init; }

    /// <summary>Her noktanın açıklaması (durum metninde "sıradaki: 2 · Sağ Üst" gibi gösterilir).</summary>
    public IReadOnlyList<string>? PointNames { get; init; }

    /// <summary>Kaç noktada bir yeni dörtgen (ve yeni renk) başlar: 1–4 kaynak, 5–8 hedef.</summary>
    public int GroupSize { get; init; } = 4;

    public Func<OperationArguments, string>? Hint { get; init; }

    public string ArmLabel { get; init; } = "Nokta Seç";

    public string ClearLabel { get; init; } = "Noktaları Temizle";

    /// <summary>Noktalar tamamlandığında kartta gösterilecek bilgi (ör. hedef dikdörtgenin boyutu).</summary>
    public Func<IReadOnlyList<Models.PointD>, OperationArguments, string?>? Details { get; init; }

    /// <summary>Noktalar tamamlandığında ilk dörtgenin ortasına çizilecek etiket (ör. "→ 320 × 450 px").</summary>
    public Func<IReadOnlyList<Models.PointD>, OperationArguments, string?>? SceneLabel { get; init; }
}

/// <summary>Fareyle seçilen iki nokta. <see cref="CanvasPickMode.Center"/> modunda Start = End = merkez.</summary>
public sealed record CanvasPick(Models.PointD Start, Models.PointD End)
{
    public Models.PointD Center => Start;

    /// <summary>İki köşeden tamsayı piksel dikdörtgeni (sol, üst, genişlik, yükseklik).</summary>
    public (int X, int Y, int Width, int Height) ToPixelRect()
    {
        int x0 = (int)Math.Round(Math.Min(Start.X, End.X));
        int y0 = (int)Math.Round(Math.Min(Start.Y, End.Y));
        int x1 = (int)Math.Round(Math.Max(Start.X, End.X));
        int y1 = (int)Math.Round(Math.Max(Start.Y, End.Y));
        return (x0, y0, x1 - x0, y1 - y0);
    }
}

/// <summary>Bir aksiyon tetiklendiği anda parametrelerin değerlerinin anlık görüntüsü.</summary>
public sealed class OperationArguments(IReadOnlyDictionary<string, object?> values)
{
    public T Get<T>(string key) =>
        values.TryGetValue(key, out var value) && value is T typed
            ? typed
            : throw new KeyNotFoundException($"'{key}' parametresi bulunamadı veya {typeof(T).Name} türünde değil.");

    /// <summary>Değer yoksa veya null ise null döner (isteğe bağlı parametreler için).</summary>
    public T? Find<T>(string key) where T : class =>
        values.TryGetValue(key, out var value) ? value as T : null;

    public int GetInt(string key) => Get<int>(key);

    public double GetDouble(string key) => Get<double>(key);

    public bool GetBool(string key) => Get<bool>(key);
}
