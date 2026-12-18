using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Saf C# görüntü işleme algoritmaları. Tüm metotlar girdiyi değiştirmez, yeni bir görüntü döndürür
/// ve UI iş parçacığından bağımsızdır (arka planda çalıştırılabilir).
/// </summary>
public interface IImageProcessorService
{
    // ---------- Temel dönüşümler ----------

    /// <summary>ITU-R BT.601 luminans katsayılarıyla gri tonlamaya dönüştürür.</summary>
    ImageData ToGrayscale(ImageData source);

    /// <summary>Her renk kanalını 255 - değer olarak tersine çevirir (alfa korunur).</summary>
    ImageData Invert(ImageData source);

    // ---------- Uzamsal örnekleme ----------

    /// <summary>
    /// Noktasal örnekleme: görüntü <paramref name="blockSize"/> × <paramref name="blockSize"/> bloklara
    /// bölünür ve her bloğun sol üst pikseli tüm bloğa uygulanır.
    /// </summary>
    ImageData NearestSample(ImageData source, int blockSize, SamplingOutput output);

    /// <summary>
    /// Ortalama mozaik: görüntü önce gri tona çevrilir, her bloğun ortalama gri değeri bloğa uygulanır.
    /// </summary>
    ImageData AverageMosaic(ImageData source, int blockSize, SamplingOutput output);

    // ---------- Renk işlemleri ----------

    /// <summary>R, G, B değerlerini <paramref name="step"/>'in en yakın katına yuvarlar (0–255 aralığına sıkıştırılır).</summary>
    ImageData Quantize(ImageData source, int step);

    /// <summary>Yalnızca seçilen kanalı korur, diğerlerini sıfırlar: (R,0,0), (0,G,0), (0,0,B).</summary>
    ImageData IsolateChannel(ImageData source, ColorChannel channel);

    /// <summary>Seçilen kanalın değerini üç kanala da yazar: (R,R,R), (G,G,G), (B,B,B).</summary>
    ImageData ChannelToGray(ImageData source, ColorChannel channel);

    /// <summary>RGB kanallarının sırasını değiştirir (ör. GRB → (G, R, B)).</summary>
    ImageData SwapChannels(ImageData source, ChannelOrder order);

    /// <summary>
    /// Bit derinliğini <paramref name="bits"/> bite (2^bits seviye) düşürür. Seviyeler 0–255 aralığına
    /// eşit aralıklı yayılır (ör. 1 bit → 0 ve 255).
    /// </summary>
    ImageData ReduceBitDepth(ImageData source, int bits, BitDepthMode mode);

    // ---------- Histogram, parlaklık & kontrast ----------

    /// <summary>Gri (luminans), R, G, B kanallarının 256 kutulu histogramını hesaplar.</summary>
    HistogramData ComputeHistogram(ImageData source);

    /// <summary>
    /// Önce parlaklık: yeni = clamp(eski + <paramref name="brightness"/>, 0, 255),
    /// ardından gamma: yeni = 255 × (değer / 255)^(1 / γ). γ &gt; 1 karanlık bölgeleri açar.
    /// </summary>
    ImageData AdjustBrightnessGamma(ImageData source, int brightness, double gamma);

    /// <summary>Gri değer [Min, Max] içindeyse korunur, değilse 0 yapılır (çıktı gri tonludur).</summary>
    ImageData BandPassGray(ImageData source, ChannelBounds bounds);

    /// <summary>Her kanal kendi [Min, Max] aralığındaysa korunur, değilse o kanal 0 yapılır.</summary>
    ImageData BandPassRgb(ImageData source, ChannelBounds red, ChannelBounds green, ChannelBounds blue);

    /// <summary>[0, 255] aralığını [hedefMin, hedefMax] aralığına doğrusal sıkıştırır (her kanal).</summary>
    ImageData CompressHistogram(ImageData source, int targetMin, int targetMax);

    /// <summary>Görüntünün gerçek en küçük–en büyük değer aralığını [hedefMin, hedefMax] aralığına taşır.</summary>
    ImageData NormalizeRange(ImageData source, int targetMin, int targetMax);

    /// <summary>Kontrast germe sınırlarını histogramın iki ucundan (%0,5 pay ile) kendisi bulur.</summary>
    ImageData AutoContrast(ImageData source);

    /// <summary>Hazır kontrast formülü; <paramref name="level"/> −255 (düz gri) … 255 (siyah-beyaz).</summary>
    ImageData AdjustContrast(ImageData source, int level);

    /// <summary>Karanlık fotoğrafı, karanlık bölgeleri daha çok açarak aydınlatır.</summary>
    ImageData EnhanceNight(ImageData source, NightVisionOptions options);

    /// <summary>Siyah-beyaz fotoğrafı, rengi verilen birkaç noktadan yola çıkarak renklendirir.</summary>
    ImageData Colorize(ImageData source, IReadOnlyList<ColorHint> hints);

    /// <summary>Gri tona çevirip [X1, X2] aralığını [0, 255]'e gerer.</summary>
    ImageData ContrastStretchGray(ImageData source, ChannelBounds bounds);

    /// <summary>R, G, B kanallarının her birini kendi [X1, X2] aralığından [0, 255]'e gerer.</summary>
    ImageData ContrastStretchRgb(ImageData source, ChannelBounds red, ChannelBounds green, ChannelBounds blue);

    // ---------- Bölgesel işlem (ROI) ----------

    /// <summary>
    /// Ayarları yalnızca kapalı çokgenin içindeki piksellere uygular (Ray Casting ile tespit edilir);
    /// çokgen dışı pikseller aynen kalır.
    /// </summary>
    ImageData AdjustRegion(ImageData source, PolygonRegion region, RegionAdjustment adjustment);

    // ---------- Geometrik dönüşümler ----------

    /// <summary>x' = x + dx, y' = y + dy. Boyut korunur; açılan alan şeffaf kalır.</summary>
    ImageData Translate(ImageData source, int dx, int dy);

    /// <summary>Dikey eksene göre (soldan sağa) aynalama: x' = W − 1 − x.</summary>
    ImageData FlipHorizontal(ImageData source);

    /// <summary>Yatay eksene göre (yukarıdan aşağı) aynalama: y' = H − 1 − y.</summary>
    ImageData FlipVertical(ImageData source);

    /// <summary>A ve B noktalarından geçen doğruya göre yansıtma.</summary>
    ImageData ReflectAcrossLine(ImageData source, PointD a, PointD b);

    /// <summary>x' = x + shX·y, y' = y + shY·x. <paramref name="expandCanvas"/> ise tuval, taşan pikseller kesilmeyecek kadar büyür.</summary>
    ImageData Shear(ImageData source, double shX, double shY, bool expandCanvas, Interpolation interpolation);

    /// <summary>Yeni boyut = (W · scaleX, H · scaleY); boşluklar seçilen interpolasyonla doldurulur.</summary>
    ImageData Scale(ImageData source, double scaleX, double scaleY, Interpolation interpolation);

    /// <summary>Dikdörtgen bölgeyi yeni görüntü olarak keser (görüntü sınırlarına kırpılır).</summary>
    ImageData Crop(ImageData source, int x, int y, int width, int height);

    /// <summary>Seçilen yöntem, merkez ve tuval ayarıyla döndürür (pozitif açı saat yönünün tersi).</summary>
    ImageData Rotate(ImageData source, RotationOptions options);

    // ---------- Perspektif düzeltme ----------

    /// <summary>
    /// 4 kaynak → 4 hedef noktadan homografiyi hesaplar ve görüntüyü seçilen yöntemle (ileri eşleme +
    /// alias doldurma veya ters eşleme + bilinear) dönüştürür.
    /// </summary>
    ImageData PerspectiveTransform(ImageData source, PerspectiveOptions options);

    // ---------- Bulanıklaştırma & yumuşatma ----------

    /// <summary>Tüm görüntüye seçilen yumuşatma filtresini uygular (kenarlar: en yakın kenar pikseli).</summary>
    ImageData Smooth(ImageData source, SmoothingOptions options);

    /// <summary>
    /// Filtreyi yalnızca çokgenin içine (<paramref name="inside"/> = true, sansür / buzlu cam) veya yalnızca
    /// dışına (arka plan odak) uygular.
    /// </summary>
    ImageData SmoothRegion(ImageData source, PolygonRegion region, SmoothingOptions options, bool inside);

    /// <summary>Pikselleri <paramref name="density"/> olasılıkla siyah/beyaz yapar (median filtresini denemek için).</summary>
    ImageData AddSaltPepperNoise(ImageData source, double density, int seed);

    /// <summary>Bir fırça darbesi (blur veya sharpen) başlatır; <paramref name="source"/> değiştirilmez.</summary>
    BrushStroke BeginBrush(ImageData source, BrushOptions options);

    // ---------- Netleştirme ----------

    /// <summary>Unsharp masking veya netleştirme matrisi; taşan değerler clamp ya da min-max ile 0–255'e getirilir.</summary>
    ImageData Sharpen(ImageData source, SharpeningOptions options);

    /// <summary>
    /// Çokgenin içine <paramref name="inside"/>, dışına <paramref name="outside"/> filtresini uygular (null: o taraf
    /// değişmez). Örn. iç net / dış bulanık veya tersi.
    /// </summary>
    ImageData ProcessRegion(ImageData source, PolygonRegion region, LocalFilter? inside, LocalFilter? outside);

    // ---------- Kenar bulma & yön analizi ----------

    /// <summary>Sobel, Prewitt, Canny veya bulanık farkıyla kenar görüntüsü (kenar rengi / siyah).</summary>
    ImageData DetectEdges(ImageData source, EdgeOptions options);

    /// <summary>8 yönlü pusula: GM = max |G₀ … G₇|, eşiklenmiş kenar görüntüsü.</summary>
    ImageData CompassEdges(ImageData source, CompassOptions options);

    /// <summary>Kenar piksellerini yön açısının 10°'lik dilimine göre HSV renkleriyle boyar (isteğe bağlı skala şeridi).</summary>
    ImageData EdgeAngleMap(ImageData source, AngleMapOptions options);

    /// <summary>Baskın çizginin ortalama eğim açısı: Sobel gradyan yönlerinden ve pusula baskın yönlerinden.</summary>
    LineAngleResult MeasureLineAngle(ImageData source, CompassSet set, int threshold);

    /// <summary>İçerik tabanlı daraltma: en düşük Sobel enerjili <paramref name="seams"/> dikey dikiş kaldırılır.</summary>
    ImageData SeamCarve(ImageData source, int seams);

    /// <summary>Kaldırılacak dikişleri orijinal görüntü üzerinde kırmızıyla işaretler (boyut değişmez).</summary>
    ImageData MarkSeams(ImageData source, int seams);

    /// <summary>Seam carving'in enerji haritası (Sobel büyüklüğü, 0–255'e ölçekli gri).</summary>
    ImageData SeamEnergyMap(ImageData source);

    /// <summary>Düz renkli (opak) yeni tuval.</summary>
    ImageData CreateCanvas(int width, int height, byte gray);

    /// <summary>Her satırı siyahtan (0) <paramref name="maximum"/> değerine giden kare görüntü.</summary>
    ImageData CreateGradient(int size, int maximum);

    /// <summary>Siyah kare zeminin ortasında beyaz daire.</summary>
    ImageData CreateDisk(int size, int radius);

    /// <summary>Hough dönüşümü ile doğruları bulur ve görüntünün üzerine çizer.</summary>
    HoughLineResult DetectLines(ImageData source, HoughOptions options);

    /// <summary>Hough dönüşümü ile daireleri bulur ve görüntünün üzerine çizer.</summary>
    HoughCircleResult DetectCircles(ImageData source, HoughOptions options);

    /// <summary>Doğru aramasındaki oy (parametre) uzayının görüntüsü: yatay eksen açı, dikey eksen uzaklık.</summary>
    ImageData HoughSpace(ImageData source, int threshold);

    // ---------- Morfolojik işlemler & nesne analizi ----------

    /// <summary>3×3 şablonla aşındırma, yayma, açma, kapama veya morfolojik kenar (beyaz / parlak = ön plan).</summary>
    ImageData Morphology(ImageData source, MorphologyOptions options);

    /// <summary>
    /// Eşikler, bağlı bileşenleri BFS ile etiketler, her nesneyi ölçüp sınıflandırır. Sonuç görüntüsünde nesneler
    /// farklı renklerle boyanmış, sınır kutuları ve numaraları çizilmiştir.
    /// </summary>
    ObjectCountResult CountObjects(ImageData source, ObjectCountOptions options);

    /// <summary>Anahtar renge toleransı kadar yakın pikselleri saydam yapar.</summary>
    ImageData RemoveBackground(ImageData source, BackgroundKey key);

    /// <summary>
    /// Anahtar renkteki arka planı kaldırıp (null: görüntünün mevcut saydamlığı kullanılır) ön planı otomatik
    /// boyutlandırarak yeni arka planla birleştirir.
    /// </summary>
    ImageData ReplaceBackground(ImageData source, BackgroundKey? key, ImageData background, CompositeFit fit);

    // ---------- Aritmetik işlemler, hareket & filigran ----------

    /// <summary>Görüntüyü tam olarak verilen boyuta ölçekler; boyut zaten aynıysa girdinin kendisini döndürür.</summary>
    ImageData ResizeTo(ImageData source, int width, int height);

    /// <summary>
    /// α·P1 + β·P2: elle verilen ağırlıklarla, parlaklık dengeli otomatik ağırlıklarla veya kırpmadan toplayıp min-max
    /// normalizasyonla. <paramref name="second"/> gerekirse <paramref name="first"/>'ün boyutuna ölçeklenir.
    /// </summary>
    AdditionResult AddImages(ImageData first, ImageData second, AdditionOptions options);

    /// <summary>Çıkarma, mutlak fark, çarpma veya bölme; 0–255 dışına taşan sonuçlar seçilen yöntemle toplanır.</summary>
    ImageData CombineImages(ImageData first, ImageData second, ArithmeticOperation operation, OverflowMode overflow);

    /// <summary>Tüm renk değerlerini <paramref name="factor"/> ile çarpar.</summary>
    ImageData ScalePixels(ImageData source, double factor, OverflowMode overflow);

    /// <summary>İç ışık açık ve kapalı çekilen iki fotoğraftan camdaki yansımayı giderir.</summary>
    ImageData RemoveReflection(ImageData lit, ImageData dark, ReflectionOptions options);

    /// <summary>
    /// |P1 − P2| farkını eşikler, küçük parçaları eler ve kalan nesnelerin ağırlık merkezini, sınır kutusunu ve görüntü
    /// ortasından sapmasını bulur.
    /// </summary>
    MotionResult DetectMotion(ImageData source, ImageData reference, MotionOptions options);

    /// <summary>
    /// Hedefin sınır kutusunu (her yanda boyutunun <paramref name="margin"/> katı payla) kırpar ve en fazla ana
    /// görüntünün boyutuna kadar büyütür.
    /// </summary>
    (ImageData Image, double Zoom) ZoomToTarget(ImageData source, MotionTarget target, double margin);

    /// <summary>Gölgeyi temizler: Orijinal − ZeminTahmini + 255, ardından kontrast germe ve isteğe bağlı eşikleme.</summary>
    ImageData RemoveShadow(ImageData source, ShadowRemovalOptions options);

    /// <summary>Yazıyı verilen açı ve saydamlıkla görüntünün ortasına veya döşeli olarak işler.</summary>
    ImageData AddWatermark(ImageData source, WatermarkOptions options);

    // ---------- Mantıksal & bit düzlemi işlemleri ----------

    /// <summary>
    /// Piksel piksel AND, OR, XOR, NAND veya NOR. <paramref name="second"/> gerekirse <paramref name="first"/>'ün
    /// boyutuna ölçeklenir; saydam pikseller siyah sayılır, çıktı opaktır.
    /// </summary>
    ImageData Bitwise(ImageData first, ImageData second, BitwiseOperator operation);

    /// <summary>Her kanalın bitlerini ters çevirir: ~v (alfa korunur).</summary>
    ImageData BitwiseNot(ImageData source);

    /// <summary>Siyah zemin üzerinde beyaz daire veya dikdörtgen maskesi.</summary>
    ImageData CreateMask(int width, int height, MaskOptions options);

    /// <summary>
    /// Yalnızca <paramref name="mask"/>'te 1 olan bitleri korur: v &amp; mask. <paramref name="normalize"/> ise sonuç
    /// [0, 255]'e gerilir.
    /// </summary>
    ImageData FilterBits(ImageData source, int mask, bool normalize, BitDepthMode mode);

    /// <summary>İki bit düzlemini çıkarıp toplar (255'e kırpılır) veya mutlak farkını alır.</summary>
    ImageData CombineBitPlanes(
        ImageData source, int bitA, int bitB, BitPlaneOperation operation, BitPlaneScale scale, BitDepthMode mode);

    /// <summary>R, G ve B değerlerini <paramref name="amount"/> bit kaydırır; 255'i aşan sonuç 255'e kırpılır.</summary>
    ImageData ShiftBits(ImageData source, ShiftDirection direction, int amount);
}
