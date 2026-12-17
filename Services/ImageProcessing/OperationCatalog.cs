using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Sol panelde listelenecek araçların tek kaynağı. Yeni bir algoritma eklemek için:
/// 1) <see cref="IImageProcessorService"/> / <see cref="ImageProcessorService"/>'e metodu ekleyin,
/// 2) burada uygun kategoriye bir <see cref="ImageTool"/> ekleyin. UI (kart, slider, butonlar) otomatik oluşur.
/// </summary>
public static partial class OperationCatalog
{
    private const string BlockSizeKey = "blockSize";
    private const string SamplingOutputKey = "samplingOutput";
    private const string QuantizeStepKey = "quantizeStep";
    private const string BitsKey = "bits";

    public static IReadOnlyList<ToolCategory> Create(IImageProcessorService p)
    {
        ArgumentNullException.ThrowIfNull(p);

        return
        [
            new ToolCategory("Temel & Renk İşlemleri",
            [
                BasicTool(p),
                SamplingTool(p),
                QuantizationTool(p),
                ChannelIsolationTool(p),
                BandGrayTool(p),
                ChannelSwapTool(p),
                BitDepthTool(p),
            ]),
            new ToolCategory("Histogram, Parlaklık & Kontrast",
            [
                BrightnessGammaTool(p),
                BandPassTool(p),
                CompressionTool(p),
                ContrastStretchTool(p),
            ]),
            new ToolCategory("Bölgesel Seçim (ROI)",
            [
                RegionTool(p),
            ]),
            new ToolCategory("Geometrik Dönüşümler",
            [
                TranslationTool(p),
                ReflectionTool(p),
                ShearTool(p),
                ScalingTool(p),
                CropTool(p),
                RotationTool(p),
            ]),
            new ToolCategory("Perspektif Düzeltme (Homografi)",
            [
                PerspectiveTool(p),
            ]),
            new ToolCategory("Bulanıklaştırma & Yumuşatma Filtreleri",
            [
                SmoothingTool(p),
                BlurBrushTool(),
            ]),
            new ToolCategory("Netleştirme (Sharpening)",
            [
                SharpeningTool(p),
                SharpenBrushTool(),
            ]),
            new ToolCategory("Kenar Bulma & Yön Analizi",
            [
                EdgeDetectionTool(p),
                CompassTool(p),
                AngleMapTool(p),
                LineAngleTool(p),
                SeamCarvingTool(p),
            ]),
            new ToolCategory("Morfolojik İşlemler & Nesne Analizi",
            [
                MorphologyTool(p),
                ObjectCountTool(p),
                BackgroundTool(p),
            ]),
            new ToolCategory("Aritmetik İşlemler, Hareket & Filigran",
            [
                AdditionTool(p),
                MotionTool(p),
                ShadowTool(p),
                WatermarkTool(p),
            ]),
            new ToolCategory("Mantıksal & Bit Düzlemi İşlemleri",
            [
                BitwiseTool(p),
                BitPlaneTool(p),
                BitShiftTool(p),
            ]),
        ];
    }

    private static ImageTool BasicTool(IImageProcessorService p) => new(
        "Temel Dönüşümler", "Gri tonlama ve negatif", "", [],
        [
            new ToolAction("Gri Tonlama", "Luminans: 0.299 R + 0.587 G + 0.114 B",
                _ => "Gri Tonlama", (img, _) => p.ToGrayscale(img)),
            new ToolAction("Negatif", "Her kanal için 255 − değer",
                _ => "Negatif", (img, _) => p.Invert(img)),
        ]);

    private static ImageTool SamplingTool(IImageProcessorService p)
    {
        static string Describe(string name, OperationArguments a) =>
            $"{name} · {a.GetInt(BlockSizeKey)} px" +
            (a.Get<SamplingOutput>(SamplingOutputKey) == SamplingOutput.Reduced ? " · küçültülmüş" : "");

        return new ImageTool(
            "Örnekleme & Mozaik", "Blok tabanlı uzamsal örnekleme", "",
            [
                new IntRangeParameter(BlockSizeKey, "Blok boyutu", 2, 100, 10, [2, 5, 10, 25, 50], v => $"{v} × {v} px"),
                new ChoiceParameter(SamplingOutputKey, "Çıktı",
                [
                    new ChoiceOption("Orijinal boyut", SamplingOutput.OriginalSize),
                    new ChoiceOption("Küçültülmüş", SamplingOutput.Reduced),
                ]),
            ],
            [
                new ToolAction("Noktasal", "Noktasal örnekleme: bloğun sol üst pikseli tüm bloğa uygulanır",
                    a => Describe("Noktasal Örnekleme", a),
                    (img, a) => p.NearestSample(img, a.GetInt(BlockSizeKey), a.Get<SamplingOutput>(SamplingOutputKey))),
                new ToolAction("Ortalama Mozaik", "Gri tona çevirir, blok içindeki ortalama gri değeri uygular",
                    a => Describe("Ortalama Mozaik", a),
                    (img, a) => p.AverageMosaic(img, a.GetInt(BlockSizeKey), a.Get<SamplingOutput>(SamplingOutputKey))),
            ]);
    }

    private static ImageTool QuantizationTool(IImageProcessorService p) => new(
        "Renk Nicemleme", "R, G, B değerlerini adımın katına yuvarlar", "",
        [
            new IntRangeParameter(QuantizeStepKey, "Adım", 2, 128, 10, [10, 32, 50, 64, 100], v => v.ToString()),
        ],
        [
            new ToolAction("Uygula", "Örn. adım = 10 iken 63 → 60, 65 → 70 (0–255 aralığında sıkıştırılır)",
                a => $"Renk Nicemleme · adım {a.GetInt(QuantizeStepKey)}",
                (img, a) => p.Quantize(img, a.GetInt(QuantizeStepKey))),
        ]);

    private static ImageTool ChannelIsolationTool(IImageProcessorService p) => new(
        "Kanal İzolasyonu", "Tek kanalı korur, diğerlerini sıfırlar", "", [],
        [
            new ToolAction("R00", "Yalnızca kırmızı: (R, 0, 0)",
                _ => "Kanal İzolasyonu · R00", (img, _) => p.IsolateChannel(img, ColorChannel.Red)),
            new ToolAction("0G0", "Yalnızca yeşil: (0, G, 0)",
                _ => "Kanal İzolasyonu · 0G0", (img, _) => p.IsolateChannel(img, ColorChannel.Green)),
            new ToolAction("00B", "Yalnızca mavi: (0, 0, B)",
                _ => "Kanal İzolasyonu · 00B", (img, _) => p.IsolateChannel(img, ColorChannel.Blue)),
        ]);

    private static ImageTool BandGrayTool(IImageProcessorService p) => new(
        "Bant Bazlı Gri", "Tek kanalın değeri üç kanala yazılır", "", [],
        [
            new ToolAction("R-Gray", "Kırmızı bant gri: (R, R, R)",
                _ => "Kırmızı Bant Gri · RRR", (img, _) => p.ChannelToGray(img, ColorChannel.Red)),
            new ToolAction("G-Gray", "Yeşil bant gri: (G, G, G)",
                _ => "Yeşil Bant Gri · GGG", (img, _) => p.ChannelToGray(img, ColorChannel.Green)),
            new ToolAction("B-Gray", "Mavi bant gri: (B, B, B)",
                _ => "Mavi Bant Gri · BBB", (img, _) => p.ChannelToGray(img, ColorChannel.Blue)),
        ]);

    private static ImageTool ChannelSwapTool(IImageProcessorService p) => new(
        "Kanal Sırası", "RGB kanallarının yerini değiştirir", "", [],
        Enum.GetValues<ChannelOrder>()
            .Select(order => new ToolAction(
                order.ToString(),
                $"(R, G, B) → ({string.Join(", ", order.ToString().ToCharArray())})",
                _ => $"Kanal Sırası · {order}",
                (img, _) => p.SwapChannels(img, order)))
            .ToList());

    private static ImageTool BitDepthTool(IImageProcessorService p) => new(
        "Bit Derinliği", "Seviye sayısını 2^bit'e düşürür", "",
        [
            new IntRangeParameter(BitsKey, "Bit derinliği", 1, 8, 4, [8, 6, 4, 3, 2, 1],
                v => $"{v} bit · {1 << v} seviye"),
        ],
        [
            new ToolAction("Gri Tonlu", "Önce gri tona çevirir, gri değerin bit derinliğini düşürür",
                a => $"Bit Derinliği · {a.GetInt(BitsKey)} bit · gri",
                (img, a) => p.ReduceBitDepth(img, a.GetInt(BitsKey), BitDepthMode.Grayscale)),
            new ToolAction("RGB Renkli", "Her renk kanalının bit derinliğini ayrı ayrı düşürür",
                a => $"Bit Derinliği · {a.GetInt(BitsKey)} bit · RGB",
                (img, a) => p.ReduceBitDepth(img, a.GetInt(BitsKey), BitDepthMode.Rgb)),
        ]);

    // =====================================================================
    // Histogram, Parlaklık & Kontrast
    // =====================================================================

    private const string BrightnessKey = "brightness";
    private const string GammaKey = "gamma";

    private static ImageTool BrightnessGammaTool(IImageProcessorService p) => new(
        "Parlaklık & Gamma", "Sabit ekleme ve gece görüşü düzeltmesi", "",
        [
            new IntRangeParameter(BrightnessKey, "Parlaklık", -255, 255, 0, [-100, -50, 0, 50, 100], Signed)
                { AllowTextInput = true },
            new DoubleRangeParameter(GammaKey, "Gamma (γ)", 0.1, 3.0, 1.0, 0.05, [0.5, 1.0, 1.5, 2.2, 3.0])
                { AllowTextInput = true },
        ],
        [
            new ToolAction("Uygula",
                "Parlaklık: yeni = eski + değer (0–255 kırpılır)\nGamma: yeni = 255 × (eski / 255)^(1/γ) — γ > 1 karanlıkları açar",
                a => $"Parlaklık {Signed(a.GetInt(BrightnessKey))} · γ {a.GetDouble(GammaKey):0.00}",
                (img, a) => p.AdjustBrightnessGamma(img, a.GetInt(BrightnessKey), a.GetDouble(GammaKey))),
        ])
    {
        LivePreview = true,
    };

    private const string ThresholdModeKey = "thrMode";

    private static ImageTool BandPassTool(IImageProcessorService p)
    {
        static bool IsGray(OperationArguments a) => a.Get<ThresholdMode>(ThresholdModeKey) == ThresholdMode.Grayscale;
        static bool IsRgb(OperationArguments a) => !IsGray(a);

        var (rgbParams, rgbRanges) = PerChannelBounds("thr", "Min", "Max", 50, 200, IsRgb);

        return new ImageTool(
            "Aralık Eşikleme", "Band-pass: [Min, Max] dışını sıfırlar", "",
            [
                new ChoiceParameter(ThresholdModeKey, "Mod",
                [
                    new ChoiceOption("Gri ton", ThresholdMode.Grayscale),
                    new ChoiceOption("RGB kanal", ThresholdMode.PerChannel),
                ]),
                Bound("thrMin", "Min (alt sınır)", 50, IsGray),
                Bound("thrMax", "Max (üst sınır)", 200, IsGray),
                .. rgbParams,
            ],
            [
                new ToolAction("Uygula",
                    "Gri: gri değer [Min, Max] içindeyse korunur, değilse 0\nRGB: her kanal kendi aralığı dışındaysa 0",
                    a => IsGray(a)
                        ? $"Aralık Eşikleme · gri {Bounds(a, "thrMin", "thrMax")}"
                        : $"Aralık Eşikleme · R{Bounds(a, "thrRMin", "thrRMax")} G{Bounds(a, "thrGMin", "thrGMax")} B{Bounds(a, "thrBMin", "thrBMax")}",
                    (img, a) => IsGray(a)
                        ? p.BandPassGray(img, Bounds(a, "thrMin", "thrMax"))
                        : p.BandPassRgb(img, Bounds(a, "thrRMin", "thrRMax"), Bounds(a, "thrGMin", "thrGMax"), Bounds(a, "thrBMin", "thrBMax"))),
            ])
        {
            LivePreview = true,
            HistogramRanges = [new HistogramRange(HistogramChannel.Luminance, "thrMin", "thrMax", "Min", "Max"), .. rgbRanges],
        };
    }

    private static ImageTool CompressionTool(IImageProcessorService p) => new(
        "Histogram Sıkıştırma", "[0, 255] aralığını hedef aralığa ölçekler", "",
        [
            new IntRangeParameter("cmpMin", "Hedef min", 0, 255, 50, [0, 50, 100]) { AllowTextInput = true },
            new IntRangeParameter("cmpMax", "Hedef max", 0, 255, 200, [150, 180, 200, 255]) { AllowTextInput = true },
        ],
        [
            new ToolAction("Uygula", "yeni = HedefMin + (eski / 255) × (HedefMax − HedefMin)",
                a => $"Histogram Sıkıştırma · [{a.GetInt("cmpMin")}, {a.GetInt("cmpMax")}]",
                (img, a) => p.CompressHistogram(img, a.GetInt("cmpMin"), a.GetInt("cmpMax"))),
        ])
    {
        LivePreview = true,
    };

    private const string ContrastModeKey = "csMode";

    private static ImageTool ContrastStretchTool(IImageProcessorService p)
    {
        static ContrastMode Mode(OperationArguments a) => a.Get<ContrastMode>(ContrastModeKey);
        static bool IsCommon(OperationArguments a) => Mode(a) != ContrastMode.PerChannel;
        static bool IsPerChannel(OperationArguments a) => Mode(a) == ContrastMode.PerChannel;

        var (rgbParams, rgbRanges) = PerChannelBounds("cs", "X1", "X2", 50, 200, IsPerChannel);

        return new ImageTool(
            "Kontrast Germe", "[X1, X2] aralığını [0, 255]'e gerer", "",
            [
                new ChoiceParameter(ContrastModeKey, "Mod",
                [
                    new ChoiceOption("Gri", ContrastMode.Grayscale),
                    new ChoiceOption("RGB ortak", ContrastMode.RgbCommon),
                    new ChoiceOption("Kanal bazlı", ContrastMode.PerChannel),
                ]),
                Bound("csX1", "X1 (alt sınır)", 50, IsCommon),
                Bound("csX2", "X2 (üst sınır)", 200, IsCommon),
                .. rgbParams,
            ],
            [
                new ToolAction("Uygula", "yeni = (eski − X1) / (X2 − X1) × 255, 0–255 aralığına kırpılır",
                    a => Mode(a) switch
                    {
                        ContrastMode.Grayscale => $"Kontrast Germe · gri {Bounds(a, "csX1", "csX2")}",
                        ContrastMode.RgbCommon => $"Kontrast Germe · RGB {Bounds(a, "csX1", "csX2")}",
                        _ => $"Kontrast Germe · R{Bounds(a, "csRX1", "csRX2")} G{Bounds(a, "csGX1", "csGX2")} B{Bounds(a, "csBX1", "csBX2")}",
                    },
                    (img, a) => Mode(a) switch
                    {
                        ContrastMode.Grayscale => p.ContrastStretchGray(img, Bounds(a, "csX1", "csX2")),
                        ContrastMode.RgbCommon => p.ContrastStretchRgb(img, Bounds(a, "csX1", "csX2"), Bounds(a, "csX1", "csX2"), Bounds(a, "csX1", "csX2")),
                        _ => p.ContrastStretchRgb(img, Bounds(a, "csRX1", "csRX2"), Bounds(a, "csGX1", "csGX2"), Bounds(a, "csBX1", "csBX2")),
                    }),
            ])
        {
            LivePreview = true,
            HistogramRanges = [new HistogramRange(HistogramChannel.Luminance, "csX1", "csX2", "X1", "X2"), .. rgbRanges],
        };
    }

    // =====================================================================
    // Bölgesel Seçim (ROI)
    // =====================================================================

    private const string RoiKey = "roi";

    private static ImageTool RegionTool(IImageProcessorService p)
    {
        static RegionAdjustment Adjustment(OperationArguments a) => new(
            a.GetInt("roiBright"), a.GetDouble("roiContrast"), a.GetInt("roiR"), a.GetInt("roiG"), a.GetInt("roiB"));

        static string Describe(OperationArguments a)
        {
            var adj = Adjustment(a);
            var parts = new List<string> { $"ROI ({a.Get<PolygonRegion>(RoiKey).Vertices.Count} köşe)" };
            if (adj.Brightness != 0) parts.Add($"parlaklık {Signed(adj.Brightness)}");
            if (Math.Abs(adj.Contrast - 1) > 1e-9) parts.Add($"kontrast ×{adj.Contrast:0.00}");
            if (adj.RedShift != 0 || adj.GreenShift != 0 || adj.BlueShift != 0)
                parts.Add($"RGB ({Signed(adj.RedShift)}, {Signed(adj.GreenShift)}, {Signed(adj.BlueShift)})");
            return string.Join(" · ", parts);
        }

        return new ImageTool(
            "Poligon Bölge Ayarı", "Yalnızca seçili alana uygular", "",
            [
                new RegionParameter(RoiKey, "Poligon seçimi"),
                new IntRangeParameter("roiBright", "Parlaklık", -255, 255, 0, [-50, 0, 50], Signed) { AllowTextInput = true },
                new DoubleRangeParameter("roiContrast", "Kontrast (×)", 0.0, 3.0, 1.0, 0.05, [0.5, 1.0, 1.5, 2.0])
                    { AllowTextInput = true },
                new IntRangeParameter("roiR", "R kaydırma", -255, 255, 0, null, Signed) { AllowTextInput = true },
                new IntRangeParameter("roiG", "G kaydırma", -255, 255, 0, null, Signed) { AllowTextInput = true },
                new IntRangeParameter("roiB", "B kaydırma", -255, 255, 0, null, Signed) { AllowTextInput = true },
                new InfoParameter("roiBlurHeader", "Bulanıklaştırma ayarları")
                {
                    Text = _ => "“Yumuşatma Filtreleri” kartıyla ortaktır.",
                },
                .. SharedSmoothingParameters,
                new InfoParameter("roiSharpHeader", "Netleştirme ayarları")
                {
                    Text = _ => "“Netleştirme Filtreleri” kartıyla ortaktır.",
                },
                .. SharedSharpeningParameters,
                new InfoParameter("roiDualHeader", "Çift yönlü bölgesel işlem")
                {
                    Text = _ => "Poligonun içine ve dışına ayrı işlem uygulanır; algoritmalar yukarıdaki ayarlardan alınır.",
                },
                RegionOperationChoice(RoiInOp, "İç bölge", defaultIndex: 2),
                RegionOperationChoice(RoiOutOp, "Dış bölge", defaultIndex: 1),
                new ButtonParameter("roiSwap", "İç / Dış İşlemleri Değiştir")
                {
                    ToolTip = "İç net / dış bulanık ↔ iç bulanık / dış net",
                    Click = a => new Dictionary<string, object>
                    {
                        [RoiInOp] = a.Get<RegionOperation>(RoiOutOp),
                        [RoiOutOp] = a.Get<RegionOperation>(RoiInOp),
                    },
                },
            ],
            [
                new ToolAction("Bölgeye Uygula (ayarlar)",
                    "Poligon içi (Ray Casting): yeni = (eski − 128) × kontrast + 128 + parlaklık + kanal kaydırma",
                    Describe,
                    (img, a) => p.AdjustRegion(img, a.Get<PolygonRegion>(RoiKey), Adjustment(a))),
                new ToolAction("Seçili Alanın İçini Bulanıklaştır",
                    "Yalnızca çokgenin içi seçili filtreyle bulanıklaşır (sansür / buzlu cam efekti)",
                    a => $"Bölgesel Bulanıklaştırma · iç · {SmoothOptions(a)} · {a.Get<PolygonRegion>(RoiKey).Vertices.Count} köşe",
                    (img, a) => p.SmoothRegion(img, a.Get<PolygonRegion>(RoiKey), SmoothOptions(a), inside: true)),
                new ToolAction("Seçili Alanın Dışını Bulanıklaştır",
                    "Arka plan odak: çokgenin içi net kalır, dışındaki tüm arka plan bulanıklaşır",
                    a => $"Bölgesel Bulanıklaştırma · dış (arka plan) · {SmoothOptions(a)} · {a.Get<PolygonRegion>(RoiKey).Vertices.Count} köşe",
                    (img, a) => p.SmoothRegion(img, a.Get<PolygonRegion>(RoiKey), SmoothOptions(a), inside: false)),
                new ToolAction("İç / Dış İşlemlerini Uygula",
                    "Poligonun içine “İç bölge”, dışına “Dış bölge” işlemi uygulanır (ikisi de orijinal görüntüden hesaplanır)",
                    a => $"Çift Yönlü Bölge · iç: {RegionOpName(a, RoiInOp)} · dış: {RegionOpName(a, RoiOutOp)}",
                    (img, a) => p.ProcessRegion(img, a.Get<PolygonRegion>(RoiKey), RegionFilter(a, RoiInOp), RegionFilter(a, RoiOutOp)))
                {
                    EnabledWhen = a => a.Get<RegionOperation>(RoiInOp) != RegionOperation.None ||
                                       a.Get<RegionOperation>(RoiOutOp) != RegionOperation.None,
                },
            ])
        {
            LivePreview = true,
            ActionColumns = 1,
        };
    }

    // =====================================================================
    // Geometrik Dönüşümler
    // =====================================================================

    private static ImageTool TranslationTool(IImageProcessorService p)
    {
        const string Dx = "trDx", Dy = "trDy";

        return new ImageTool(
            "Görüntü Taşıma", "Translation: x' = x + dx, y' = y + dy", "",
            [
                new IntRangeParameter(Dx, "Yatay kaydırma (dx)", -2000, 2000, 0, [-100, -50, 0, 50, 100], v => $"{Signed(v)} px")
                    { AllowTextInput = true },
                new IntRangeParameter(Dy, "Dikey kaydırma (dy)", -2000, 2000, 0, [-100, -50, 0, 50, 100], v => $"{Signed(v)} px")
                    { AllowTextInput = true },
                new CanvasPickParameter("trPick", "İnteraktif taşıma", CanvasPickMode.Vector)
                {
                    ArmLabel = "İnteraktif Taşıma",
                    Hint = "1. noktaya, sonra 2. noktaya tıklayın ya da görüntüyü sürükleyin; dx, dy otomatik dolar.",
                    WriteBack = pick => new Dictionary<string, object>
                    {
                        [Dx] = (int)Math.Round(pick.End.X - pick.Start.X),
                        [Dy] = (int)Math.Round(pick.End.Y - pick.Start.Y),
                    },
                },
            ],
            [
                new ToolAction("Taşı", "Görüntüyü (dx, dy) kadar kaydırır; boyut korunur, açılan alan şeffaf kalır",
                    a => $"Taşıma · dx {Signed(a.GetInt(Dx))}, dy {Signed(a.GetInt(Dy))}",
                    (img, a) => p.Translate(img, a.GetInt(Dx), a.GetInt(Dy))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool ReflectionTool(IImageProcessorService p)
    {
        const string Axis = "mirAxis";

        return new ImageTool(
            "Aynalama", "Yatay, dikey veya iki nokta eksenine göre", "",
            [
                new CanvasPickParameter(Axis, "Eksen (A → B)", CanvasPickMode.Axis)
                {
                    ArmLabel = "Eksen Seç",
                    Hint = "Görüntü üzerinde A ve B noktalarına tıklayın (veya sürükleyin); eksen önizlemesi çizilir.",
                },
            ],
            [
                new ToolAction("Yatay", "Yatay aynalama (sol ↔ sağ): x' = W − 1 − x",
                    _ => "Yatay Aynalama", (img, _) => p.FlipHorizontal(img)),
                new ToolAction("Dikey", "Dikey aynalama (üst ↔ alt): y' = H − 1 − y",
                    _ => "Dikey Aynalama", (img, _) => p.FlipVertical(img)),
                new ToolAction("Eksen (A–B)",
                    "θ = atan2(y2 − y1, x2 − x1)\nδ = (x − x1)·sin θ − (y − y1)·cos θ\nx' = x + 2δ·(−sin θ),  y' = y + 2δ·cos θ",
                    a =>
                    {
                        var axis = a.Get<CanvasPick>(Axis);
                        return $"Eksene Göre Aynalama · A({axis.Start.X:0}, {axis.Start.Y:0}) B({axis.End.X:0}, {axis.End.Y:0})";
                    },
                    (img, a) =>
                    {
                        var axis = a.Get<CanvasPick>(Axis);
                        return p.ReflectAcrossLine(img, axis.Start, axis.End);
                    })
                {
                    EnabledWhen = a => a.Find<CanvasPick>(Axis) is not null,
                },
            ]);
    }

    private static ImageTool ShearTool(IImageProcessorService p)
    {
        const string ShX = "shX", ShY = "shY", Expand = "shExpand", Interp = "shInterp";

        return new ImageTool(
            "Eğme (Shearing)", "x' = x + shX·y,  y' = y + shY·x", "",
            [
                new DoubleRangeParameter(ShX, "Yatay eğme (shX)", -2.0, 2.0, 0.0, 0.05, [-0.5, -0.2, 0, 0.2, 0.5])
                    { AllowTextInput = true },
                new DoubleRangeParameter(ShY, "Dikey eğme (shY)", -2.0, 2.0, 0.0, 0.05, [-0.5, -0.2, 0, 0.2, 0.5])
                    { AllowTextInput = true },
                InterpolationChoice(Interp),
                new BoolParameter(Expand, "Tuvali otomatik genişlet", true)
                    { ToolTip = "Eğilen görüntünün dışarı taşan pikselleri kesilmesin diye tuval büyütülür" },
            ],
            [
                new ToolAction("Uygula",
                    "Eğmeyi uygular. Ardışık eğmeler için tekrar uygulayabilirsiniz (her biri son görüntüye eklenir).",
                    a => $"Eğme · shX {a.GetDouble(ShX):0.00}, shY {a.GetDouble(ShY):0.00}" +
                         (a.GetBool(Expand) ? " · tuval genişletildi" : ""),
                    (img, a) => p.Shear(img, a.GetDouble(ShX), a.GetDouble(ShY), a.GetBool(Expand), a.Get<Interpolation>(Interp))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool ScalingTool(IImageProcessorService p)
    {
        const string Mode = "scMode", Percent = "scPercent", Sx = "scX", Sy = "scY", Lock = "scLock";

        static bool IsPercent(OperationArguments a) => a.Get<ScaleMode>(Mode) == ScaleMode.Percent;

        static (double X, double Y) Factors(OperationArguments a)
        {
            if (IsPercent(a))
            {
                double f = a.GetInt(Percent) / 100.0;
                return (f, f);
            }

            double sx = a.GetDouble(Sx);
            return (sx, a.GetBool(Lock) ? sx : a.GetDouble(Sy));
        }

        static string Describe(OperationArguments a, string method)
        {
            var (sx, sy) = Factors(a);
            string factor = IsPercent(a)
                ? $"%{a.GetInt(Percent)}"
                : Math.Abs(sx - sy) < 1e-9 ? $"×{sx:0.00}" : $"×{sx:0.00} / ×{sy:0.00}";
            return $"Ölçekleme · {factor} · {method}";
        }

        return new ImageTool(
            "Ölçekleme", "Büyütme / küçültme ve interpolasyon", "",
            [
                new ChoiceParameter(Mode, "Oran",
                [
                    new ChoiceOption("Yüzde (%)", ScaleMode.Percent),
                    new ChoiceOption("Ayrı X / Y", ScaleMode.Separate),
                ]),
                new IntRangeParameter(Percent, "Ölçek", 10, 400, 150, [30, 50, 70, 150, 200], v => $"%{v}")
                    { AllowTextInput = true, VisibleWhen = IsPercent },
                new DoubleRangeParameter(Sx, "Yatay çarpan (scaleX)", 0.1, 4.0, 1.5, 0.05, [0.5, 1.5, 2.0])
                    { AllowTextInput = true, VisibleWhen = a => !IsPercent(a) },
                new BoolParameter(Lock, "En-boy oranını kilitle (scaleY = scaleX)", true)
                    { VisibleWhen = a => !IsPercent(a) },
                new DoubleRangeParameter(Sy, "Dikey çarpan (scaleY)", 0.1, 4.0, 1.0, 0.05, [0.5, 1.5, 2.0])
                    { AllowTextInput = true, VisibleWhen = a => !IsPercent(a) && !a.GetBool(Lock) },
            ],
            [
                new ToolAction("En Yakın Komşu",
                    "Piksel tekrarı: hedef pikselin düştüğü kaynak piksel kopyalanır.\nBüyütmede bloklu (alias / merdiven) görünüm oluşur.",
                    a => Describe(a, "En yakın komşu"),
                    (img, a) =>
                    {
                        var (sx, sy) = Factors(a);
                        return p.Scale(img, sx, sy, Interpolation.NearestNeighbor);
                    }),
                new ToolAction("Bilinear",
                    "En yakın 4 pikselin uzaklığa göre ağırlıklı ortalaması:\nf = (1−fx)(1−fy)·P00 + fx(1−fy)·P10 + (1−fx)fy·P01 + fx·fy·P11",
                    a => Describe(a, "Bilinear"),
                    (img, a) =>
                    {
                        var (sx, sy) = Factors(a);
                        return p.Scale(img, sx, sy, Interpolation.Bilinear);
                    }),
            ]);
    }

    private static ImageTool CropTool(IImageProcessorService p)
    {
        const string Rect = "cropRect", Confirm = "cropConfirm";

        static string Describe(OperationArguments a)
        {
            var (x, y, w, h) = a.Get<CanvasPick>(Rect).ToPixelRect();
            return $"Kırpma · ({x}, {y}) · {w} × {h} px";
        }

        return new ImageTool(
            "Kırpma Aracı", "Fareyle dikdörtgen seçip keser", "",
            [
                new CanvasPickParameter(Rect, "Kırpma alanı", CanvasPickMode.Rectangle)
                {
                    IsRequired = true,
                    ArmLabel = "Alan Seç",
                    Hint = "Sol tuşu basılı tutup sürükleyerek alanı çizin. Esc: seçimi iptal.",
                    ConfirmApplyKey = Confirm,
                },
                new BoolParameter(Confirm, "Fare bırakılınca onay sorup kırp", true),
            ],
            [
                new ToolAction("Kırp", "Yalnızca seçili dikdörtgenin içi yeni görüntü olarak kalır",
                    Describe,
                    (img, a) =>
                    {
                        var (x, y, w, h) = a.Get<CanvasPick>(Rect).ToPixelRect();
                        return p.Crop(img, x, y, w, h);
                    }),
            ]);
    }

    private static ImageTool RotationTool(IImageProcessorService p)
    {
        const string Center = "rotCenter", Angle = "rotAngle", Method = "rotMethod", Fill = "rotFill", Fit = "rotFit";

        static RotationOptions Options(OperationArguments a, double sign) => new(
            sign * a.GetDouble(Angle),
            a.Find<CanvasPick>(Center)?.Center,
            a.Get<RotationMethod>(Method),
            a.GetBool(Fit),
            a.GetBool(Fill));

        static string Describe(OperationArguments a, double sign)
        {
            var o = Options(a, sign);
            string method = o.Method switch
            {
                RotationMethod.ForwardMapping => o.FillHoles ? "İleri eşleme + doldurma" : "İleri eşleme (ham)",
                RotationMethod.InverseBilinear => "Ters eşleme + bilinear",
                _ => "3-Shear",
            };
            string direction = o.AngleDegrees >= 0 ? "↺" : "↻";
            string center = o.Center is { } c ? $" · merkez ({c.X:0}, {c.Y:0})" : "";
            return $"Döndürme · {Math.Abs(o.AngleDegrees):0.#}° {direction} · {method}{center}" + (o.FitCanvas ? " · tuval genişletildi" : "");
        }

        return new ImageTool(
            "Döndürme", "Merkez seçimli · ileri / ters / 3-shear", "",
            [
                new CanvasPickParameter(Center, "Döndürme merkezi", CanvasPickMode.Center)
                {
                    ArmLabel = "Merkez / Sürükle",
                    Hint = "Açıkken: tıklayarak merkez (+) seçin; sürükleyerek açıyı ayarlayın (çerçeve önizlemesi).",
                    DragAngleKey = Angle,
                },
                new DoubleRangeParameter(Angle, "Açı θ (+ ↺ · − ↻)", -360, 360, 30, 0.5,
                    [-90, -45, 15, 30, 45, 90, 180], v => $"{v:0.#}°")
                    { AllowTextInput = true },
                new ChoiceParameter(Method, "Yöntem",
                [
                    new ChoiceOption("İleri Eşleme", RotationMethod.ForwardMapping),
                    new ChoiceOption("Ters Eşleme", RotationMethod.InverseBilinear),
                    new ChoiceOption("3-Shear", RotationMethod.ThreeShear),
                ], DefaultIndex: 1),
                new BoolParameter(Fill, "Alias boşluklarını komşu ortalamasıyla doldur", true)
                {
                    ToolTip = "Kapatırsanız ileri eşlemenin bıraktığı boşluklar siyah görünür",
                    VisibleWhen = a => a.Get<RotationMethod>(Method) == RotationMethod.ForwardMapping,
                },
                new BoolParameter(Fit, "Tuvali Genişlet (Fit Canvas)", true)
                    { ToolTip = "Köşeler kesilmesin diye tuval, dönen görüntüyü tamamen içine alacak kadar büyütülür" },
            ],
            [
                new ToolAction("Döndür (θ)",
                    "İleri eşleme: kaynak pikseller hedefe taşınır, boşluklar komşu ortalamasıyla doldurulur.\n" +
                    "Ters eşleme: her hedef piksel kaynaktan bilinear okunur (boşluk yok).\n" +
                    "3-Shear: x' = x + tan(θ/2)·y → y' = y − sin θ·x → x' = x + tan(θ/2)·y",
                    a => Describe(a, 1), (img, a) => p.Rotate(img, Options(a, 1))),
                new ToolAction("Ters Yön (−θ)", "Aynı açıyla ters yönde döndürür",
                    a => Describe(a, -1), (img, a) => p.Rotate(img, Options(a, -1))),
            ]);
    }

    // =====================================================================
    // Perspektif Düzeltme (Homografi)
    // =====================================================================

    private static ImageTool PerspectiveTool(IImageProcessorService p)
    {
        const string Mode = "perMode", Points = "perPoints", Method = "perMethod", Fill = "perFill", Crop = "perCrop";

        static bool IsFour(OperationArguments a) => a.Get<PerspectiveMode>(Mode) == PerspectiveMode.FourPoint;

        // Kaynak dörtgen (1–4) ve hedefi: 8 nokta modunda tıklanan a–d, 4 nokta modunda otomatik dikdörtgen.
        static (PointD[] Source, PointD[] Target, int RectWidth, int RectHeight) Quads(IReadOnlyList<PointD> pts, OperationArguments a)
        {
            var source = pts.Take(4).ToArray();
            if (!IsFour(a))
            {
                return (source, pts.Skip(4).Take(4).ToArray(), 0, 0);
            }

            // Kırpılmış çıktıda dikdörtgen (0, 0)'dan başlar; tam görüntüde nesnenin sol üst köşesine yerleşir.
            var origin = a.GetBool(Crop) ? new PointD(0, 0) : new PointD(source.Min(q => q.X), source.Min(q => q.Y));
            var (target, w, h) = Homography.RectifiedTarget(source, origin);
            return (source, target, w, h);
        }

        static string MethodName(OperationArguments a) => a.Get<PerspectiveMethod>(Method) == PerspectiveMethod.InverseBilinear
            ? "ters eşleme + bilinear"
            : a.GetBool(Fill) ? "ileri eşleme + 3×3 alias doldurma" : "ileri eşleme (ham)";

        return new ImageTool(
            "Perspektif Düzeltme", "4 / 8 nokta · homografi (3×3)", "",
            [
                new ChoiceParameter(Mode, "Nokta modu",
                [
                    new ChoiceOption("8 Nokta (Ödev)", PerspectiveMode.EightPoint),
                    new ChoiceOption("4 Nokta (Hızlı)", PerspectiveMode.FourPoint),
                ]),
                new PointSetParameter(Points, "Noktalar", ["1", "2", "3", "4", "a", "b", "c", "d"])
                {
                    RequiredCount = a => IsFour(a) ? 4 : 8,
                    PointNames = ["Sol Üst", "Sağ Üst", "Sağ Alt", "Sol Alt", "1'in hedefi", "2'nin hedefi", "3'ün hedefi", "4'ün hedefi"],
                    Hint = a => IsFour(a)
                        ? "Eğik nesnenin köşelerine sırayla tıklayın: Sol Üst → Sağ Üst → Sağ Alt → Sol Alt. Hedef dikdörtgen otomatik hesaplanır."
                        : "Önce kaynak dörtgenin 4 köşesini (1–4), sonra her birinin gideceği hedef köşeleri (a–d) tıklayın.",
                    Details = (pts, a) =>
                    {
                        try
                        {
                            var (source, target, w, h) = Quads(pts, a);
                            Homography.ValidateQuad(source, "Kaynak");
                            Homography.ValidateQuad(target, "Hedef");
                            string matrix = Homography.FromCorrespondences(source, target).ToMatrixString();
                            return IsFour(a) ? $"Hedef dikdörtgen: {w} × {h} px\n{matrix}" : matrix;
                        }
                        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
                        {
                            return "⚠ " + ex.Message;
                        }
                    },
                    SceneLabel = (pts, a) =>
                    {
                        if (!IsFour(a)) return null;
                        var (_, _, w, h) = Quads(pts, a);
                        return $"→ {w} × {h} px";
                    },
                },
                new ChoiceParameter(Method, "Dönüşüm yöntemi",
                [
                    new ChoiceOption("İleri Eşleme", PerspectiveMethod.ForwardMapping),
                    new ChoiceOption("Ters + Bilinear", PerspectiveMethod.InverseBilinear),
                ]),
                new BoolParameter(Fill, "Alias Doldurmayı Uygula (3×3 komşu ortalaması)", true)
                {
                    ToolTip = "Kapatırsanız ileri eşlemenin bıraktığı boş pikseller siyah kalır (öncesi / sonrası karşılaştırması)",
                    VisibleWhen = a => a.Get<PerspectiveMethod>(Method) == PerspectiveMethod.ForwardMapping,
                },
                new BoolParameter(Crop, "Yalnızca düzeltilen bölgeyi çıktı al", true)
                {
                    ToolTip = "Açık: çıktı yalnızca düzeltilmiş dikdörtgendir. Kapalı: tüm görüntü dönüştürülür, boyut korunur.",
                    VisibleWhen = IsFour,
                },
            ],
            [
                new ToolAction("Perspektifi Düzelt",
                    "H: 8 × 8 doğrusal sistem Gauss eliminasyonuyla çözülür (h33 = 1).\n" +
                    "İleri eşleme: (u, v) = H·(x, y); boş pikseller 3×3 komşu ortalamasıyla doldurulur.\n" +
                    "Ters eşleme: (x, y) = H⁻¹·(u, v); kaynak bilinear interpolasyonla okunur.",
                    a => $"Perspektif · {(IsFour(a) ? "4 nokta" : "8 nokta")} · {MethodName(a)}",
                    (img, a) =>
                    {
                        var (source, target, w, h) = Quads(a.Get<PointD[]>(Points), a);
                        bool cropped = IsFour(a) && a.GetBool(Crop);
                        return p.PerspectiveTransform(img, new PerspectiveOptions(
                            source, target,
                            cropped ? w : img.Width, cropped ? h : img.Height,
                            a.Get<PerspectiveMethod>(Method), a.GetBool(Fill)));
                    }),
            ]);
    }

    // =====================================================================
    // Bulanıklaştırma & Yumuşatma
    // =====================================================================

    private const string SmFilter = "smFilter", SmKernel = "smKernel", SmSigma = "smSigma", SmModeBasis = "smModeBasis";

    /// <summary>
    /// "Yumuşatma Filtreleri" ve "Poligon Bölge Ayarı" kartlarında ortak kullanılan filtre ayarları
    /// (<see cref="OperationParameter.IsShared"/>): birinde değiştirilen değer diğerinde de görünür.
    /// </summary>
    private static readonly OperationParameter[] SharedSmoothingParameters =
    [
        new ChoiceParameter(SmFilter, "Filtre",
        [
            new ChoiceOption("Mean", SmoothingFilter.Mean),
            new ChoiceOption("Median", SmoothingFilter.Median),
            new ChoiceOption("Gauss", SmoothingFilter.Gaussian),
            new ChoiceOption("Konservatif", SmoothingFilter.Conservative),
            new ChoiceOption("Mod", SmoothingFilter.Mode),
            new ChoiceOption("Piramit", SmoothingFilter.Pyramid),
        ], DefaultIndex: 2) { IsShared = true, Columns = 3 },
        new ChoiceParameter(SmKernel, "Çekirdek boyutu", KernelOptions(), DefaultIndex: 1) { IsShared = true },
        new DoubleRangeParameter(SmSigma, "Standart sapma (σ)", 0.5, 5.0, 1.0, 0.1, [0.5, 1.0, 1.5, 2.0, 3.0, 5.0])
        {
            IsShared = true,
            AllowTextInput = true,
            VisibleWhen = a => a.Get<SmoothingFilter>(SmFilter) == SmoothingFilter.Gaussian,
        },
        new ChoiceParameter(SmModeBasis, "Mod hesaplama",
        [
            new ChoiceOption("Kanal bazında", ModeBasis.PerChannel),
            new ChoiceOption("Parlaklık", ModeBasis.Luminance),
        ])
        {
            IsShared = true,
            VisibleWhen = a => a.Get<SmoothingFilter>(SmFilter) == SmoothingFilter.Mode,
        },
    ];

    private static SmoothingOptions SmoothOptions(OperationArguments a) => new(
        a.Get<SmoothingFilter>(SmFilter), a.GetInt(SmKernel), a.GetDouble(SmSigma), a.Get<ModeBasis>(SmModeBasis));

    private static IReadOnlyList<ChoiceOption> KernelOptions() =>
        [new("3×3", 3), new("5×5", 5), new("7×7", 7), new("9×9", 9)];

    private static ImageTool SmoothingTool(IImageProcessorService p) => new(
        "Yumuşatma Filtreleri", "Mean · Median · Gauss · Konservatif · Mod · Piramit", "\uEB9F",
        [
            .. SharedSmoothingParameters,
            new InfoParameter("smInfo", "Çekirdek / kural")
            {
                Text = a => SmoothingKernels.Describe(SmoothOptions(a)),
                Monospace = true,
            },
        ],
        [
            new ToolAction("Uygula",
                "Mean: N×N ortalama · Median: sıralanınca ortadaki değer · Gauss: 2D Gauss çekirdeği (σ)\n" +
                "Konservatif: merkez komşuların [min, max] aralığına kırpılır · Mod: en sık değer\n" +
                "Piramit: halkadan merkeze doğrusal artan ağırlıklar (1×1, 3×3, 5×5 … karelerin üst üste toplamı)",
                a => $"Yumuşatma · {SmoothOptions(a)}",
                (img, a) => p.Smooth(img, SmoothOptions(a))),
            new ToolAction("Tuz-Biber Ekle",
                "Median filtresini denemek için piksellerin %5'ini rastgele siyah/beyaz yapar",
                _ => "Tuz-Biber Gürültüsü · %5",
                (img, _) => p.AddSaltPepperNoise(img, 0.05, Environment.TickCount)),
        ])
    {
        LivePreview = true,
    };

    private static ImageTool BlurBrushTool()
    {
        const string Size = "brSize", Shape = "brShape", Edge = "brEdge", Kernel = "brKernel", Algorithm = "brAlgo";

        static BrushOptions Options(OperationArguments a)
        {
            int n = a.GetInt(Kernel);
            // Fırçada σ ayrıca sorulmaz; çekirdek boyutuna göre seçilir (3×3 → 0.8 … 9×9 → 1.7).
            double sigma = 0.3 * ((n - 1) * 0.5 - 1) + 0.8;
            return new BrushOptions(a.GetInt(Size), a.Get<BrushShape>(Shape), a.GetInt(Edge),
                new SmoothFilter(new SmoothingOptions(a.Get<SmoothingFilter>(Algorithm), n, sigma)));
        }

        return new ImageTool(
            "Blur Fırçası", "Sürükleyerek bölgesel bulanıklaştırma", "\uE7E6",
            [
                new BrushParameter("brBrush", "Fırça")
                {
                    Hint = "Açıkken işlenmiş görüntü üzerinde sol tuşu basılı tutup sürükleyin. Her darbe tek işlem olarak kaydedilir (Ctrl+Z ile geri alınır).",
                    Options = Options,
                    HistoryName = a =>
                    {
                        var o = Options(a);
                        return $"Blur Fırçası · {(o.Shape == BrushShape.Circle ? "daire" : "kare")} {o.Size} px · kenar %{o.EdgePercent} · " +
                               $"{o.Filter.Name.Split(" · ")[0]}";
                    },
                },
                new IntRangeParameter(Size, "Boyut (Size)", 10, 150, 50, [20, 50, 100, 150], v => $"{v} px") { AllowTextInput = true },
                new ChoiceParameter(Shape, "Şekil (Shape)",
                [
                    new ChoiceOption("Daire", BrushShape.Circle),
                    new ChoiceOption("Kare", BrushShape.Square),
                ]),
                new IntRangeParameter(Edge, "Kenar yumuşatma (Edge)", 0, 100, 50, [0, 25, 50, 75, 100], v => $"%{v}") { AllowTextInput = true },
                new ChoiceParameter(Kernel, "Yoğunluk / çekirdek (Intensity)", KernelOptions(), DefaultIndex: 2),
                new ChoiceParameter(Algorithm, "Algoritma",
                [
                    new ChoiceOption("Mean", SmoothingFilter.Mean),
                    new ChoiceOption("Median", SmoothingFilter.Median),
                    new ChoiceOption("Gauss", SmoothingFilter.Gaussian),
                ], DefaultIndex: 2),
            ],
            []);
    }

    // =====================================================================
    // Netleştirme (Sharpening)
    // =====================================================================

    private const string ShMethod = "shMethod", ShKernel = "shKernel", ShAmount = "shAmount", ShRange = "shRange";
    private const string RoiInOp = "roiInOp", RoiOutOp = "roiOutOp";

    /// <summary>"Netleştirme Filtreleri" ve "Poligon Bölge Ayarı" kartlarında ortak netleştirme ayarları.</summary>
    private static readonly OperationParameter[] SharedSharpeningParameters =
    [
        SharpenMethodChoice(ShMethod) with { IsShared = true },
        new ChoiceParameter(ShKernel, "Çekirdek boyutu", KernelOptions()) { IsShared = true },
        new DoubleRangeParameter(ShAmount, "Netleştirme şiddeti (k)", 0.5, 3.0, 1.0, 0.1, [0.5, 1.0, 1.5, 2.0, 3.0])
            { IsShared = true, AllowTextInput = true },
        new ChoiceParameter(ShRange, "Sınır taşması",
        [
            new ChoiceOption("Kırp (0–255)", RangeMode.Clamp),
            new ChoiceOption("Min-Max Normalize", RangeMode.MinMaxNormalize),
        ]) { IsShared = true },
    ];

    private static ChoiceParameter SharpenMethodChoice(string key) => new(key, "Algoritma",
    [
        new ChoiceOption("Matris (4 komşu)", SharpenMethod.Laplacian4),
        new ChoiceOption("Matris (8 komşu)", SharpenMethod.Laplacian8),
        new ChoiceOption("Unsharp · Mean", SharpenMethod.UnsharpMean),
        new ChoiceOption("Unsharp · Median", SharpenMethod.UnsharpMedian),
        new ChoiceOption("Unsharp · Gauss", SharpenMethod.UnsharpGauss),
    ], DefaultIndex: 4) { Columns = 2 };

    private static SharpeningOptions SharpenOptions(OperationArguments a) => new(
        a.Get<SharpenMethod>(ShMethod), a.GetInt(ShKernel), a.GetDouble(ShAmount), a.Get<RangeMode>(ShRange));

    private static ChoiceParameter RegionOperationChoice(string key, string label, int defaultIndex) => new(key, label,
    [
        new ChoiceOption("Yok", RegionOperation.None),
        new ChoiceOption("Bulanıklaştır", RegionOperation.Blur),
        new ChoiceOption("Netleştir", RegionOperation.Sharpen),
    ], defaultIndex);

    private static LocalFilter? RegionFilter(OperationArguments a, string key) => a.Get<RegionOperation>(key) switch
    {
        RegionOperation.Blur => new SmoothFilter(SmoothOptions(a)),
        RegionOperation.Sharpen => new SharpenFilter(SharpenOptions(a)),
        _ => null,
    };

    private static string RegionOpName(OperationArguments a, string key) => RegionFilter(a, key) switch
    {
        SmoothFilter f => $"bulanık ({f.Name})",
        SharpenFilter f => $"net ({f.Name})",
        _ => "yok",
    };

    private static ImageTool SharpeningTool(IImageProcessorService p) => new(
        "Netleştirme Filtreleri", "Unsharp masking · Laplacian · normalizasyon", "\uE890",
        [
            .. SharedSharpeningParameters,
            new InfoParameter("shInfo", "Formül / çekirdek")
            {
                Text = a => SharpeningKernels.Describe(SharpenOptions(a)),
                Monospace = true,
            },
        ],
        [
            new ToolAction("Uygula",
                "Unsharp masking: g = f + k · (f − bulanık), bulanık = Mean / Median / Gauss\n" +
                "Matris: K = δ + k · Laplacian (3×3, k = 1 → klasik 5'li ve 9'lu çekirdekler)\n" +
                "Taşma: clamp veya ((v − min) / (max − min)) · 255",
                a => $"Netleştirme · {SharpenOptions(a)}",
                (img, a) => p.Sharpen(img, SharpenOptions(a))),
        ])
    {
        LivePreview = true,
    };

    private static ImageTool SharpenBrushTool()
    {
        const string Size = "sbSize", Shape = "sbShape", Edge = "sbEdge", Amount = "sbAmount", Kernel = "sbKernel", Method = "sbMethod";

        // Fırçada taşma her zaman kırpılır: min-max her damgada farklı aralık bulacağından darbeler tutarsız olurdu.
        static BrushOptions Options(OperationArguments a) => new(
            a.GetInt(Size), a.Get<BrushShape>(Shape), a.GetInt(Edge),
            new SharpenFilter(new SharpeningOptions(a.Get<SharpenMethod>(Method), a.GetInt(Kernel), a.GetDouble(Amount))));

        return new ImageTool(
            "Sharpen Fırçası", "Sürükleyerek bölgesel netleştirme", "\uE76D",
            [
                new BrushParameter("sbBrush", "Fırça")
                {
                    Hint = "Açıkken işlenmiş görüntü üzerinde sol tuşu basılı tutup sürükleyin; yalnızca fırçanın altı netleşir. Her darbe tek işlem olarak kaydedilir.",
                    Options = Options,
                    HistoryName = a =>
                    {
                        var o = Options(a);
                        return $"Sharpen Fırçası · {(o.Shape == BrushShape.Circle ? "daire" : "kare")} {o.Size} px · kenar %{o.EdgePercent} · {o.Filter.Name}";
                    },
                },
                new IntRangeParameter(Size, "Boyut (Size)", 10, 150, 50, [20, 50, 100, 150], v => $"{v} px") { AllowTextInput = true },
                new ChoiceParameter(Shape, "Şekil (Shape)",
                [
                    new ChoiceOption("Daire", BrushShape.Circle),
                    new ChoiceOption("Kare", BrushShape.Square),
                ]),
                new IntRangeParameter(Edge, "Kenar yumuşatma (Edge)", 0, 100, 50, [0, 25, 50, 75, 100], v => $"%{v}") { AllowTextInput = true },
                new DoubleRangeParameter(Amount, "Yoğunluk · netleştirme katsayısı (k)", 0.5, 3.0, 1.0, 0.1, [0.5, 1.0, 1.5, 2.0, 3.0])
                    { AllowTextInput = true },
                new ChoiceParameter(Kernel, "Yoğunluk · çekirdek boyutu", KernelOptions()),
                SharpenMethodChoice(Method),
            ],
            []);
    }

    // =====================================================================
    // Kenar Bulma & Yön Analizi
    // =====================================================================

    private const string CpSet = "cpSet";

    /// <summary>Pusula çekirdek seti; pusula, açı renklendirme ve çizgi açısı kartlarında ortaktır.</summary>
    private static ChoiceParameter CompassSetChoice() => new(CpSet, "Pusula çekirdek seti",
    [
        new ChoiceOption("Kirsch", CompassSet.Kirsch),
        new ChoiceOption("Robinson", CompassSet.Robinson),
        new ChoiceOption("Sobel (8 yön)", CompassSet.Sobel),
        new ChoiceOption("Prewitt (8 yön)", CompassSet.Prewitt),
    ]) { Columns = 2, IsShared = true };

    private static ChoiceParameter EdgeColorChoice(string key) => new(key, "Çıktı rengi",
    [
        new ChoiceOption("Beyaz / Siyah", EdgeColor.WhiteOnBlack),
        new ChoiceOption("Sarı / Siyah", EdgeColor.YellowOnBlack),
    ]);

    private static IntRangeParameter EdgeThreshold(string key, int defaultValue, string label = "Eşik değeri (Threshold)") =>
        new(key, label, 0, 255, defaultValue, [20, 40, 60, 100, 150]) { AllowTextInput = true };

    private static ImageTool EdgeDetectionTool(IImageProcessorService p)
    {
        const string Method = "edMethod", Thr = "edThr", BlurThr = "edBlurThr", Sigma = "edSigma", Low = "edLow", High = "edHigh",
            Base = "edBase", Kernel = "edKernel", Color = "edColor", Strength = "edStrength";

        static EdgeMethod M(OperationArguments a) => a.Get<EdgeMethod>(Method);
        static bool IsGradient(OperationArguments a) => M(a) is EdgeMethod.Sobel or EdgeMethod.Prewitt;
        static bool IsCanny(OperationArguments a) => M(a) == EdgeMethod.Canny;
        static bool IsBlur(OperationArguments a) => M(a) == EdgeMethod.BlurDifference;

        static EdgeOptions Options(OperationArguments a) => new(
            M(a), IsBlur(a) ? a.GetInt(BlurThr) : a.GetInt(Thr), a.Get<EdgeColor>(Color), !IsCanny(a) && a.GetBool(Strength))
        {
            CannySigma = a.GetDouble(Sigma),
            CannyLow = a.GetInt(Low),
            CannyHigh = a.GetInt(High),
            BlurBase = a.Get<BlurBase>(Base),
            BlurKernel = a.GetInt(Kernel),
        };

        return new ImageTool(
            "Kenar Bulma", "Sobel · Prewitt · Canny · bulanık farkı", "",
            [
                new ChoiceParameter(Method, "Yöntem",
                [
                    new ChoiceOption("Sobel", EdgeMethod.Sobel),
                    new ChoiceOption("Prewitt", EdgeMethod.Prewitt),
                    new ChoiceOption("Canny", EdgeMethod.Canny),
                    new ChoiceOption("Bulanık Farkı", EdgeMethod.BlurDifference),
                ]) { Columns = 2 },
                EdgeThreshold(Thr, 50) with { VisibleWhen = IsGradient },
                new DoubleRangeParameter(Sigma, "Gauss yumuşatma (σ)", 0.5, 5.0, 1.4, 0.1, [1.0, 1.4, 2.0, 3.0])
                    { AllowTextInput = true, VisibleWhen = IsCanny },
                // Gauss yumuşatma kenar eğimini düşürdüğünden (σ 1.4'te basamak yüksekliğinin ~%55'i) Canny eşikleri
                // Sobel eşiğinden düşük başlar.
                EdgeThreshold(Low, 20, "Alt eşik (zayıf kenar)") with { VisibleWhen = IsCanny },
                EdgeThreshold(High, 50, "Üst eşik (güçlü kenar)") with { VisibleWhen = IsCanny },
                new ChoiceParameter(Base, "Bulanıklaştırma",
                [
                    new ChoiceOption("Mean", BlurBase.Mean),
                    new ChoiceOption("Gauss", BlurBase.Gauss),
                ], DefaultIndex: 1) { VisibleWhen = IsBlur },
                new ChoiceParameter(Kernel, "Çekirdek boyutu", KernelOptions(), DefaultIndex: 1) { VisibleWhen = IsBlur },
                new IntRangeParameter(BlurThr, "Eşik değeri (Threshold)", 0, 255, 12, [5, 10, 15, 25, 40])
                    { AllowTextInput = true, VisibleWhen = IsBlur },
                EdgeColorChoice(Color),
                new BoolParameter(Strength, "Kenar şiddetini koru (gri seviyeli)")
                {
                    ToolTip = "Kenar pikselleri tek renk yerine büyüklük / en büyük büyüklük oranında parlaklıkla çizilir",
                    VisibleWhen = a => !IsCanny(a),
                },
                new InfoParameter("edInfo", "Matris / adımlar")
                {
                    Text = a => EdgeKernels.Describe(Options(a)),
                    Monospace = true,
                },
            ],
            [
                new ToolAction("Kenarları Bul",
                    "Sobel / Prewitt: |G| = √(Gx² + Gy²) eşikten büyükse kenar\n" +
                    "Canny: Gauss → Sobel → non-maximum suppression → histerezis (alt / üst eşik)\n" +
                    "Bulanık farkı: |f − bulanık| eşikten büyükse kenar",
                    a => $"Kenar Bulma · {Options(a)}",
                    (img, a) => p.DetectEdges(img, Options(a))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool CompassTool(IImageProcessorService p)
    {
        const string Thr = "cpThr", Color = "cpColor", Strength = "cpStrength";

        static CompassOptions Options(OperationArguments a) =>
            new(a.Get<CompassSet>(CpSet), a.GetInt(Thr), a.Get<EdgeColor>(Color), a.GetBool(Strength));

        return new ImageTool(
            "Pusula (Compass) Kenar Bulma", "8 yön · Kirsch · Robinson · Sobel · Prewitt", "",
            [
                CompassSetChoice(),
                EdgeThreshold(Thr, 50),
                EdgeColorChoice(Color),
                new BoolParameter(Strength, "Kenar şiddetini koru (gri seviyeli)")
                    { ToolTip = "Kenar pikselleri GM / en büyük GM oranında parlaklıkla çizilir" },
                new InfoParameter("cpInfo", "8 yön matrisi · 0° = doğu")
                {
                    Text = a => EdgeKernels.Describe(a.Get<CompassSet>(CpSet)),
                    Monospace = true,
                },
            ],
            [
                new ToolAction("Uygula",
                    "Her piksele 8 yön matrisi uygulanır: GM = max(|G₀|, …, |G₇|).\nGM eşikten büyükse kenar.",
                    a => $"Pusula Kenar · {EdgeKernels.CompassName(a.Get<CompassSet>(CpSet))} · eşik {a.GetInt(Thr)}",
                    (img, a) => p.CompassEdges(img, Options(a))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool AngleMapTool(IImageProcessorService p)
    {
        const string Source = "anSource", Set = "anSet", Thr = "anThr", Legend = "anLegend";

        static bool IsCompass(OperationArguments a) => a.Get<AngleSource>(Source) == AngleSource.Compass;

        static AngleMapOptions Options(OperationArguments a) =>
            new(a.Get<AngleSource>(Source), a.Get<CompassSet>(Set), a.GetInt(Thr), a.GetBool(Legend));

        var entries = Enumerable.Range(0, 36)
            .Select(b =>
            {
                var (r, g, bl) = EdgeKernels.AngleColor(b);
                return new LegendEntry(r, g, bl, $"{b * 10}°", $"{b * 10}° – {b * 10 + 10}°");
            })
            .ToList();

        return new ImageTool(
            "Kenar Açısı Renklendirme", "Her 10°'lik açı dilimi farklı renk", "",
            [
                new ChoiceParameter(Source, "Açı kaynağı",
                [
                    new ChoiceOption("Sobel · atan2", AngleSource.Sobel),
                    new ChoiceOption("8-Yönlü Compass", AngleSource.Compass),
                ]),
                // Bu kartta set yalnızca Compass seçiliyken görünür ve diğer kartlardan bağımsız seçilir (ayrı anahtar).
                CompassSetChoice() with { Key = Set, IsShared = false, VisibleWhen = IsCompass },
                EdgeThreshold(Thr, 40, "Kenar eşiği"),
                new BoolParameter(Legend, "Açı-renk skalasını görüntünün altına ekle", true)
                    { ToolTip = "Görüntünün altına 36 renk bloğu ve derece etiketlerinden oluşan bir şerit eklenir (yükseklik artar)" },
                new InfoParameter("anInfo", "Kural")
                {
                    Text = a => IsCompass(a)
                        ? "θ = 45° · k (en güçlü çekirdek)\nrenk = HSV(⌊θ / 10⌋ · 10°, 1, 1)\nGM < eşik → siyah"
                        : "θ = atan2(Gy, Gx) → [0°, 360°)\nrenk = HSV(⌊θ / 10⌋ · 10°, 1, 1)\n|G| < eşik → siyah",
                    Monospace = true,
                },
                new LegendParameter("anScale", "Açı-Renk Skalası", entries)
                {
                    Caption = "θ, parlaklığın arttığı yöndür: 0° = sağ, 90° = yukarı, 180° = sol, 270° = aşağı.",
                },
            ],
            [
                new ToolAction("Renklendir",
                    "Kenar pikselinin yön açısı 10°'lik dilime yuvarlanır ve dilimin HSV rengiyle boyanır; kenar olmayan pikseller siyah kalır.",
                    a => $"Kenar Açısı Renklendirme · {(IsCompass(a) ? EdgeKernels.CompassName(a.Get<CompassSet>(Set)) : "Sobel atan2")} · eşik {a.GetInt(Thr)}" +
                         (a.GetBool(Legend) ? " · skala" : ""),
                    (img, a) => p.EdgeAngleMap(img, Options(a))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool LineAngleTool(IImageProcessorService p)
    {
        const string Thr = "laThr", Brush = "laBrush", Mode = "laMode", Width = "laWidth", Canvas = "laCanvas";

        static string Deg(double v) => double.IsNaN(v) ? "—" : $"{v:0.0}°";

        // Eksenel fark: 179° ile 1° arasındaki fark 2°'dir.
        static double AxialDiff(double a, double b)
        {
            double d = Math.Abs(a - b) % 180;
            return Math.Min(d, 180 - d);
        }

        static string SignedEquivalent(double v) => double.IsNaN(v) ? "kenar yok" : v > 90 ? $"≙ −{180 - v:0.0}°" : "";

        static string Caption(double angle, double coherence)
        {
            string signed = SignedEquivalent(angle);
            string coh = double.IsNaN(angle) ? "" : $"tutarlılık %{coherence * 100:0}";
            return string.Join(" · ", new[] { signed, coh }.Where(s => s.Length > 0));
        }

        static double LineAngle(CanvasPick line)
        {
            double angle = Math.Atan2(-(line.End.Y - line.Start.Y), line.End.X - line.Start.X) * 180 / Math.PI;
            angle %= 180;
            return angle < 0 ? angle + 180 : angle;
        }

        AnalysisResult Analyze(ImageData img, OperationArguments a)
        {
            var set = a.Get<CompassSet>(CpSet);
            int threshold = a.GetInt(Thr);
            var r = p.MeasureLineAngle(img, set, threshold);

            var cells = new List<AnalysisCell>
            {
                new("Sobel", Deg(r.SobelAngle), Caption(r.SobelAngle, r.SobelCoherence)),
                new("Compass", Deg(r.CompassAngle), $"{EdgeKernels.CompassName(set)} · {Caption(r.CompassAngle, r.CompassCoherence)}"),
            };

            var lines = new List<string>();
            if (!double.IsNaN(r.SobelAngle) && !double.IsNaN(r.CompassAngle))
            {
                lines.Add($"Fark (Sobel ↔ Compass): {AxialDiff(r.SobelAngle, r.CompassAngle):0.0}°");
            }

            if (a.Find<CanvasPick>(Brush) is { } line)
            {
                double reference = LineAngle(line);
                cells.Add(new AnalysisCell("Referans", Deg(reference), "çizilen düz çizgi"));
                if (!double.IsNaN(r.SobelAngle))
                {
                    lines.Add($"Hata: Sobel {AxialDiff(r.SobelAngle, reference):0.0}° · Compass " +
                              (double.IsNaN(r.CompassAngle) ? "—" : $"{AxialDiff(r.CompassAngle, reference):0.0}°"));
                }
            }

            lines.Add($"Kenar pikseli: Sobel {r.SobelPixels:N0} · Compass {r.CompassPixels:N0} (eşik {threshold})");
            lines.Add("Compass yön payı: " + string.Join(" · ",
                r.CompassShares.Select((s, i) => $"{i * 45}° %{s * 100:0}")));
            lines.Add("Sobel açısı süreklidir; Compass yalnızca 45°'lik 8 yönden birini verir.");
            return new AnalysisResult(cells, string.Join("\n", lines));
        }

        static BrushOptions TestBrush(OperationArguments a)
        {
            int width = a.GetInt(Width);
            int edge = (int)Math.Round(100 * Math.Min(1, 2.0 / width)); // ≈ 1 px yumuşak kenar (kenar yumuşatma)
            return new BrushOptions(width, BrushShape.Circle, edge, new SolidColorFilter(255, 255, 255));
        }

        static (int W, int H) CanvasSize(ImageData img, OperationArguments a) => a.GetInt(Canvas) switch
        {
            1 => (800, 600),
            2 => (img.Width, img.Height),
            _ => (512, 512),
        };

        return new ImageTool(
            "Çizgi Açısı Hesaplama", "Sobel ve Compass karşılaştırması · test çizgisi", "",
            [
                EdgeThreshold(Thr, 50, "Kenar eşiği"),
                CompassSetChoice(),
                new AnalysisParameter("laResult", "Ortalama çizgi açısı")
                {
                    ButtonLabel = "Çizgi Açısını Hesapla",
                    Hint = "0° = yatay, açı saat yönünün tersine artar (45° = sol alttan sağ üste). Görüntü değişmez; " +
                           "hesaplandıktan sonra her yeni test çizgisinde kendiliğinden yenilenir.",
                    OperationName = _ => "Çizgi Açısı · Sobel vs Compass",
                    Compute = Analyze,
                },
                new InfoParameter("laTestHeader", "Test çizgisi")
                {
                    Text = _ => "Siyah tuval oluşturun, “Test Çizgisi Çiz”i açıp görüntü üzerinde sürükleyin.",
                },
                new BrushParameter(Brush, "Çizim")
                {
                    ArmLabel = "Test Çizgisi Çiz",
                    Hint = "Düz çizgi: basılan noktadan bırakılan noktaya. Serbest: fareyi izleyen (dalgalı) çizgi. Her çizgi tek işlem olarak kaydedilir.",
                    Options = TestBrush,
                    StraightLine = a => a.GetInt(Mode) == 0,
                    HistoryName = a => $"Test Çizgisi · {(a.GetInt(Mode) == 0 ? "düz" : "serbest")} · {a.GetInt(Width)} px",
                },
                new ChoiceParameter(Mode, "Çizim modu",
                [
                    new ChoiceOption("Düz çizgi", 0),
                    new ChoiceOption("Serbest (dalgalı)", 1),
                ]),
                new IntRangeParameter(Width, "Çizgi kalınlığı", 1, 30, 4, [2, 4, 8, 16], v => $"{v} px") { AllowTextInput = true },
                new ChoiceParameter(Canvas, "Tuval boyutu",
                [
                    new ChoiceOption("512 × 512", 0),
                    new ChoiceOption("800 × 600", 1),
                    new ChoiceOption("Mevcut", 2),
                ]),
            ],
            [
                new ToolAction("Siyah Tuval Oluştur",
                    "Mevcut görüntünün yerine siyah bir tuval koyar (Geri Al ile dönülebilir); üzerine test çizgisi çizin.",
                    a => a.GetInt(Canvas) switch
                    {
                        1 => "Siyah Tuval · 800 × 600 px",
                        2 => "Siyah Tuval · mevcut boyut",
                        _ => "Siyah Tuval · 512 × 512 px",
                    },
                    (img, a) =>
                    {
                        var (w, h) = CanvasSize(img, a);
                        return p.CreateCanvas(w, h, 0);
                    }),
            ])
        {
            ActionColumns = 1,
        };
    }

    private static ImageTool SeamCarvingTool(IImageProcessorService p)
    {
        const string Mode = "scvMode", Percent = "scvPercent", Pixels = "scvPixels";

        static bool IsPercent(OperationArguments a) => a.GetInt(Mode) == 0;

        static int Seams(ImageData img, OperationArguments a)
        {
            int n = IsPercent(a) ? (int)Math.Round(img.Width * a.GetInt(Percent) / 100.0) : a.GetInt(Pixels);
            return Math.Clamp(n, 1, Math.Max(1, img.Width - 1));
        }

        static string Amount(OperationArguments a) => IsPercent(a) ? $"%{a.GetInt(Percent)}" : $"{a.GetInt(Pixels)} px";

        return new ImageTool(
            "İçerik Tabanlı Daraltma", "Seam carving · Sobel enerjisi", "",
            [
                new ChoiceParameter(Mode, "Daraltma miktarı",
                [
                    new ChoiceOption("Yüzde (%)", 0),
                    new ChoiceOption("Piksel", 1),
                ]),
                new IntRangeParameter(Percent, "Genişlikten kaldırılacak oran", 1, 50, 10, [5, 10, 20, 30], v => $"%{v}")
                    { AllowTextInput = true, VisibleWhen = IsPercent },
                new IntRangeParameter(Pixels, "Kaldırılacak dikiş sayısı", 1, 4000, 50, [10, 50, 100, 200], v => $"{v} px")
                    { AllowTextInput = true, VisibleWhen = a => !IsPercent(a) },
                new InfoParameter("scvInfo", "Yöntem")
                {
                    Text = _ => "E = √(Gx² + Gy²) / 4  (Sobel)\n" +
                                "M(x,y) = E(x,y) + min(M(x−1,y−1),\n         M(x,y−1), M(x+1,y−1))\n" +
                                "En küçük M'den geri izlenen dikiş\nkaldırılır; işlem tekrarlanır.",
                    Monospace = true,
                },
            ],
            [
                new ToolAction("İçerik Tabanlı Daralt (Seam Carving)",
                    "En düşük enerjili dikey dikişler tek tek kaldırılır: düz / dokusuz alanlar daralır, nesneler korunur.",
                    a => $"Seam Carving · {Amount(a)} daraltma",
                    (img, a) => p.SeamCarve(img, Seams(img, a))),
                new ToolAction("Kaldırılacak Dikişleri Göster",
                    "Aynı dikişleri kaldırmadan orijinal görüntü üzerinde kırmızıyla işaretler (boyut değişmez).",
                    a => $"Seam Carving · {Amount(a)} dikiş işaretlendi",
                    (img, a) => p.MarkSeams(img, Seams(img, a))),
                new ToolAction("Enerji Haritası",
                    "Dikiş seçiminde kullanılan Sobel enerji haritası (parlak = yüksek enerji, korunur).",
                    _ => "Seam Carving · Sobel enerji haritası",
                    (img, _) => p.SeamEnergyMap(img)),
            ])
        {
            ActionColumns = 1,
        };
    }

    private static ChoiceParameter InterpolationChoice(string key) => new(key, "İnterpolasyon",
    [
        new ChoiceOption("Bilinear", Interpolation.Bilinear),
        new ChoiceOption("En yakın komşu", Interpolation.NearestNeighbor),
    ]);

    // =====================================================================
    // Yardımcılar
    // =====================================================================

    private static string Signed(int v) => v > 0 ? $"+{v}" : v.ToString();

    private static ChannelBounds Bounds(OperationArguments a, string lowKey, string highKey) =>
        new(a.GetInt(lowKey), a.GetInt(highKey));

    private static IntRangeParameter Bound(string key, string label, int defaultValue, Func<OperationArguments, bool> visibleWhen) =>
        new(key, label, 0, 255, defaultValue) { AllowTextInput = true, VisibleWhen = visibleWhen };

    /// <summary>
    /// R, G, B için alt/üst sınır parametreleri ve bunlara karşılık gelen histogram aralıkları üretir.
    /// Anahtarlar: {prefix}{R|G|B}{lowName|highName}, ör. "csRX1", "thrGMax".
    /// </summary>
    private static (IReadOnlyList<OperationParameter> Parameters, IReadOnlyList<HistogramRange> Ranges) PerChannelBounds(
        string prefix, string lowName, string highName, int lowDefault, int highDefault, Func<OperationArguments, bool> visibleWhen)
    {
        var parameters = new List<OperationParameter>();
        var ranges = new List<HistogramRange>();
        foreach (var (letter, channel) in new[] { ("R", HistogramChannel.Red), ("G", HistogramChannel.Green), ("B", HistogramChannel.Blue) })
        {
            string low = $"{prefix}{letter}{lowName}";
            string high = $"{prefix}{letter}{highName}";
            parameters.Add(Bound(low, $"{letter} · {lowName}", lowDefault, visibleWhen));
            parameters.Add(Bound(high, $"{letter} · {highName}", highDefault, visibleWhen));
            ranges.Add(new HistogramRange(channel, low, high, $"{letter} {lowName}", $"{letter} {highName}"));
        }
        return (parameters, ranges);
    }
}
