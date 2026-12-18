using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>"Filtre" kategorisinin kartları: bulanıklaştırma, netleştirme, fırçalar ve bölgesel işlem.</summary>
public static partial class OperationCatalog
{
    private const string SmFilter = "smFilter", SmKernel = "smKernel", SmSigma = "smSigma", SmModeBasis = "smModeBasis";
    private const string ShMethod = "shMethod", ShKernel = "shKernel", ShAmount = "shAmount", ShRange = "shRange";

    private static IReadOnlyList<ChoiceOption> KernelOptions() =>
        [new("3×3", 3), new("5×5", 5), new("7×7", 7), new("9×9", 9)];

    // =====================================================================
    // Bulanıklaştırma
    // =====================================================================

    /// <summary>
    /// "Bulanıklaştırma" ve "Bölgesel İşlem" kartlarında ortak kullanılan filtre ayarları
    /// (<see cref="OperationParameter.IsShared"/>): birinde değiştirilen değer diğerinde de geçerlidir.
    /// </summary>
    private static readonly OperationParameter[] SharedSmoothingParameters =
    [
        new ChoiceParameter(SmFilter, "Filtre",
        [
            new ChoiceOption("Ortalama", SmoothingFilter.Mean, "Mean: her piksel çevresinin ortalaması olur"),
            new ChoiceOption("Medyan", SmoothingFilter.Median, "Ortanca değer: tuz-biber gürültüsünü siler, kenarları korur"),
            new ChoiceOption("Gauss", SmoothingFilter.Gaussian, "Yakın pikseller daha etkilidir: doğal görünen bulanıklık"),
            new ChoiceOption("Konservatif", SmoothingFilter.Conservative, "Yalnızca çevresine uymayan tek pikselleri düzeltir, netlik bozulmaz"),
            new ChoiceOption("Mod", SmoothingFilter.Mode, "En sık geçen değer: suluboya benzeri sonuç"),
            new ChoiceOption("Piramit", SmoothingFilter.Pyramid, "Ağırlıklar kenardan merkeze basamak basamak artar"),
        ], DefaultIndex: 2) { IsShared = true, Columns = 3 },
        new ChoiceParameter(SmKernel, "Güç (filtre boyutu)", KernelOptions(), DefaultIndex: 1) { IsShared = true },
        new DoubleRangeParameter(SmSigma, "Yayılma", 0.5, 5.0, 1.0, 0.1, [0.5, 1.0, 1.5, 2.0, 3.0, 5.0])
        {
            IsShared = true,
            IsAdvanced = true,
            AllowTextInput = true,
            VisibleWhen = a => a.Get<SmoothingFilter>(SmFilter) == SmoothingFilter.Gaussian,
        },
        new ChoiceParameter(SmModeBasis, "Mod hesabı",
        [
            new ChoiceOption("Kanal kanal", ModeBasis.PerChannel),
            new ChoiceOption("Parlaklığa göre", ModeBasis.Luminance),
        ])
        {
            IsShared = true,
            IsAdvanced = true,
            VisibleWhen = a => a.Get<SmoothingFilter>(SmFilter) == SmoothingFilter.Mode,
        },
    ];

    private static SmoothingOptions SmoothOptions(OperationArguments a) => new(
        a.Get<SmoothingFilter>(SmFilter), a.GetInt(SmKernel), a.GetDouble(SmSigma), a.Get<ModeBasis>(SmModeBasis));

    private static ImageTool SmoothingTool(IImageProcessorService p) => new(
        "Bulanıklaştırma", "Yumuşat, gürültüyü temizle", "\uEB42",
        [.. SharedSmoothingParameters],
        [
            new ToolAction("Uygula", "Seçili filtreyi tüm görüntüye uygular",
                a => $"Bulanıklaştırma · {SmoothOptions(a)}",
                (img, a) => p.Smooth(img, SmoothOptions(a))),
            new ToolAction("Gürültü Ekle", "Filtreleri denemek için piksellerin %5'ini rastgele siyah veya beyaz yapar (tuz-biber)",
                _ => "Tuz-Biber Gürültüsü",
                (img, _) => p.AddSaltPepperNoise(img, 0.05, Environment.TickCount)),
        ])
    {
        LivePreview = true,
    };

    // =====================================================================
    // Netleştirme
    // =====================================================================

    /// <summary>"Netleştirme" ve "Bölgesel İşlem" kartlarında ortak netleştirme ayarları.</summary>
    private static readonly OperationParameter[] SharedSharpeningParameters =
    [
        SharpenMethodChoice(ShMethod) with { IsShared = true },
        new DoubleRangeParameter(ShAmount, "Güç", 0.5, 3.0, 1.0, 0.1, [0.5, 1.0, 1.5, 2.0, 3.0]) { IsShared = true, AllowTextInput = true },
        new ChoiceParameter(ShKernel, "Filtre boyutu", KernelOptions()) { IsShared = true },
        new ChoiceParameter(ShRange, "Sınırı aşan değerler",
        [
            new ChoiceOption("Kırp", RangeMode.Clamp, "0'dan küçükler siyah, 255'ten büyükler beyaz olur"),
            new ChoiceOption("Yeniden ölçekle", RangeMode.MinMaxNormalize, "Tüm değerler 0–255 arasına oranlanır, ayrıntı kaybolmaz"),
        ]) { IsShared = true, IsAdvanced = true },
    ];

    private static ChoiceParameter SharpenMethodChoice(string key) => new(key, "Yöntem",
    [
        new ChoiceOption("Gauss farkı", SharpenMethod.UnsharpGauss, "Görüntü ile Gauss bulanığı arasındaki fark geri eklenir"),
        new ChoiceOption("Ortalama farkı", SharpenMethod.UnsharpMean, "Görüntü ile ortalama bulanığı arasındaki fark geri eklenir"),
        new ChoiceOption("Medyan farkı", SharpenMethod.UnsharpMedian, "Görüntü ile medyan bulanığı arasındaki fark geri eklenir"),
        new ChoiceOption("Matris (4 komşu)", SharpenMethod.Laplacian4, "Üst, alt, sol ve sağ komşuya göre netleştirir"),
        new ChoiceOption("Matris (8 komşu)", SharpenMethod.Laplacian8, "Çaprazlar dahil tüm komşulara göre netleştirir; daha güçlüdür"),
    ]) { Columns = 2 };

    private static SharpeningOptions SharpenOptions(OperationArguments a) => new(
        a.Get<SharpenMethod>(ShMethod), a.GetInt(ShKernel), a.GetDouble(ShAmount), a.Get<RangeMode>(ShRange));

    private static ImageTool SharpeningTool(IImageProcessorService p) => new(
        "Netleştirme", "Ayrıntıları ve kenarları belirginleştir", "\uE890",
        [.. SharedSharpeningParameters],
        [
            new ToolAction("Uygula", "Seçili yöntemi tüm görüntüye uygular",
                a => $"Netleştirme · {SharpenOptions(a)}",
                (img, a) => p.Sharpen(img, SharpenOptions(a))),
        ])
    {
        LivePreview = true,
    };

    // =====================================================================
    // Fırçalar
    // =====================================================================

    private static IReadOnlyList<OperationParameter> BrushShapeParameters(string size, string shape, string edge) =>
    [
        new IntRangeParameter(size, "Fırça boyutu", 10, 150, 50, [20, 50, 100, 150], v => $"{v} px") { AllowTextInput = true },
        new ChoiceParameter(shape, "Fırça şekli",
        [
            new ChoiceOption("Daire", BrushShape.Circle),
            new ChoiceOption("Kare", BrushShape.Square),
        ]),
        new IntRangeParameter(edge, "Kenar yumuşaklığı", 0, 100, 50, [0, 25, 50, 75, 100], v => $"%{v}") { AllowTextInput = true },
    ];

    private static ImageTool BlurBrushTool()
    {
        const string Size = "brSize", Shape = "brShape", Edge = "brEdge", Kernel = "brKernel", Algorithm = "brAlgo";

        static BrushOptions Options(OperationArguments a)
        {
            int n = a.GetInt(Kernel);
            return new BrushOptions(a.GetInt(Size), a.Get<BrushShape>(Shape), a.GetInt(Edge),
                new SmoothFilter(new SmoothingOptions(a.Get<SmoothingFilter>(Algorithm), n, SharpeningKernels.BlurSigma(n))));
        }

        return new ImageTool(
            "Bulanıklaştırma Fırçası", "Fareyle boyadığın yer bulanıklaşır", "\uED63",
            [
                new BrushParameter("brBrush", "Fırça")
                {
                    ArmLabel = "Fırçayı Aç",
                    Hint = "Açıkken işlenmiş görüntü üzerinde sol tuşu basılı tutup sürükleyin.",
                    Options = Options,
                    HistoryName = a => $"Bulanıklaştırma Fırçası · {a.GetInt(Size)} px",
                },
                .. BrushShapeParameters(Size, Shape, Edge),
                new ChoiceParameter(Kernel, "Güç (filtre boyutu)", KernelOptions(), DefaultIndex: 2),
                new ChoiceParameter(Algorithm, "Filtre",
                [
                    new ChoiceOption("Ortalama", SmoothingFilter.Mean),
                    new ChoiceOption("Medyan", SmoothingFilter.Median),
                    new ChoiceOption("Gauss", SmoothingFilter.Gaussian),
                ], DefaultIndex: 2) { IsAdvanced = true },
            ],
            []);
    }

    private static ImageTool SharpenBrushTool()
    {
        const string Size = "sbSize", Shape = "sbShape", Edge = "sbEdge", Amount = "sbAmount", Kernel = "sbKernel", Method = "sbMethod";

        // Fırçada taşma her zaman kırpılır: min-max her damgada farklı aralık bulacağından darbeler tutarsız olurdu.
        static BrushOptions Options(OperationArguments a) => new(
            a.GetInt(Size), a.Get<BrushShape>(Shape), a.GetInt(Edge),
            new SharpenFilter(new SharpeningOptions(a.Get<SharpenMethod>(Method), a.GetInt(Kernel), a.GetDouble(Amount))));

        return new ImageTool(
            "Netleştirme Fırçası", "Fareyle boyadığın yer netleşir", "\uE76D",
            [
                new BrushParameter("sbBrush", "Fırça")
                {
                    ArmLabel = "Fırçayı Aç",
                    Hint = "Açıkken işlenmiş görüntü üzerinde sol tuşu basılı tutup sürükleyin.",
                    Options = Options,
                    HistoryName = a => $"Netleştirme Fırçası · {a.GetInt(Size)} px",
                },
                .. BrushShapeParameters(Size, Shape, Edge),
                new DoubleRangeParameter(Amount, "Güç", 0.5, 3.0, 1.0, 0.1, [0.5, 1.0, 1.5, 2.0, 3.0]) { AllowTextInput = true },
                new ChoiceParameter(Kernel, "Filtre boyutu", KernelOptions()) { IsAdvanced = true },
                SharpenMethodChoice(Method) with { IsAdvanced = true },
            ],
            []);
    }

    // =====================================================================
    // Bölgesel işlem (poligon)
    // =====================================================================

    private const string RoiKey = "roi", RoiInOp = "roiInOp", RoiOutOp = "roiOutOp";

    private static ChoiceParameter RegionOperationChoice(string key, string label, int defaultIndex) => new(key, label,
    [
        new ChoiceOption("Değişmesin", RegionOperation.None),
        new ChoiceOption("Bulanık", RegionOperation.Blur),
        new ChoiceOption("Net", RegionOperation.Sharpen),
    ], defaultIndex);

    private static LocalFilter? RegionFilter(OperationArguments a, string key) => a.Get<RegionOperation>(key) switch
    {
        RegionOperation.Blur => new SmoothFilter(SmoothOptions(a)),
        RegionOperation.Sharpen => new SharpenFilter(SharpenOptions(a)),
        _ => null,
    };

    private static ImageTool RegionTool(IImageProcessorService p)
    {
        const string ColorTab = "Renk ve Işık", BlurTab = "Bulanıklaştır", DualTab = "İç / Dış";

        static RegionAdjustment Adjustment(OperationArguments a) => new(
            a.GetInt("roiBright"), a.GetDouble("roiContrast"), a.GetInt("roiR"), a.GetInt("roiG"), a.GetInt("roiB"));

        static string Describe(OperationArguments a)
        {
            var adj = Adjustment(a);
            var parts = new List<string> { "Bölge Ayarı" };
            if (adj.Brightness != 0) parts.Add($"parlaklık {Signed(adj.Brightness)}");
            if (Math.Abs(adj.Contrast - 1) > 1e-9) parts.Add($"kontrast ×{adj.Contrast:0.00}");
            if (adj.RedShift != 0 || adj.GreenShift != 0 || adj.BlueShift != 0)
                parts.Add($"renk ({Signed(adj.RedShift)}, {Signed(adj.GreenShift)}, {Signed(adj.BlueShift)})");
            return string.Join(" · ", parts);
        }

        static string OpName(OperationArguments a, string key) => a.Get<RegionOperation>(key) switch
        {
            RegionOperation.Blur => "bulanık",
            RegionOperation.Sharpen => "net",
            _ => "aynı",
        };

        static IntRangeParameter Shift(string key, string label) =>
            new(key, label, -255, 255, 0, null, Signed) { AllowTextInput = true, Tab = ColorTab };

        return new ImageTool(
            "Bölgesel İşlem", "Yalnızca çizdiğin bölgeyi değiştir", "\uF407",
            [
                new RegionParameter(RoiKey, "Bölge"),
                new IntRangeParameter("roiBright", "Parlaklık", -255, 255, 0, [-50, 0, 50], Signed) { AllowTextInput = true, Tab = ColorTab },
                new DoubleRangeParameter("roiContrast", "Kontrast", 0.0, 3.0, 1.0, 0.05, [0.5, 1.0, 1.5, 2.0])
                    { AllowTextInput = true, Tab = ColorTab },
                Shift("roiR", "Kırmızı ekle / çıkar"),
                Shift("roiG", "Yeşil ekle / çıkar"),
                Shift("roiB", "Mavi ekle / çıkar"),
                // Ortak filtre ayarları burada tekrar gösterilmez; kendi kartlarından değiştirilir, sekmelerde özetlenir.
                .. SharedSmoothingParameters.Select(s => s with { IsDisplayed = false }),
                .. SharedSharpeningParameters.Select(s => s with { IsDisplayed = false }),
                new InfoParameter("roiBlurInfo", "Kullanılacak filtre")
                {
                    Tab = BlurTab,
                    Text = a => $"{SmoothOptions(a)}. Değiştirmek için “Bulanıklaştırma” kartını kullanın.",
                },
                RegionOperationChoice(RoiInOp, "Bölgenin içi", defaultIndex: 2) with { Tab = DualTab },
                RegionOperationChoice(RoiOutOp, "Bölgenin dışı", defaultIndex: 1) with { Tab = DualTab },
                new ButtonParameter("roiSwap", "İç ile Dışı Değiştir")
                {
                    Tab = DualTab,
                    Click = a => new Dictionary<string, object>
                    {
                        [RoiInOp] = a.Get<RegionOperation>(RoiOutOp),
                        [RoiOutOp] = a.Get<RegionOperation>(RoiInOp),
                    },
                },
                new InfoParameter("roiDualInfo", "Kullanılacak filtreler")
                {
                    Tab = DualTab,
                    Text = a => $"Bulanık: {SmoothOptions(a)}\nNet: {SharpenOptions(a)}\nDeğiştirmek için “Bulanıklaştırma” ve “Netleştirme” kartlarını kullanın.",
                },
            ],
            [
                new ToolAction("Bölgeye Uygula", "Ayarlar yalnızca bölgenin içine uygulanır", Describe,
                    (img, a) => p.AdjustRegion(img, a.Get<PolygonRegion>(RoiKey), Adjustment(a))) { Tab = ColorTab },
                new ToolAction("İçini Bulanıklaştır", "Sansür veya buzlu cam etkisi: yalnızca bölgenin içi bulanıklaşır",
                    a => $"Bölgesel Bulanıklaştırma · iç · {SmoothOptions(a)}",
                    (img, a) => p.SmoothRegion(img, a.Get<PolygonRegion>(RoiKey), SmoothOptions(a), inside: true)) { Tab = BlurTab },
                new ToolAction("Dışını Bulanıklaştır", "Portre etkisi: bölge net kalır, arka plan bulanıklaşır",
                    a => $"Bölgesel Bulanıklaştırma · dış · {SmoothOptions(a)}",
                    (img, a) => p.SmoothRegion(img, a.Get<PolygonRegion>(RoiKey), SmoothOptions(a), inside: false)) { Tab = BlurTab },
                new ToolAction("Uygula", "Bölgenin içine ve dışına seçilen işlemleri birlikte uygular",
                    a => $"İç / Dış İşlem · iç {OpName(a, RoiInOp)}, dış {OpName(a, RoiOutOp)}",
                    (img, a) => p.ProcessRegion(img, a.Get<PolygonRegion>(RoiKey), RegionFilter(a, RoiInOp), RegionFilter(a, RoiOutOp)))
                {
                    Tab = DualTab,
                    EnabledWhen = a => a.Get<RegionOperation>(RoiInOp) != RegionOperation.None ||
                                       a.Get<RegionOperation>(RoiOutOp) != RegionOperation.None,
                },
            ])
        {
            LivePreview = true,
            ActionColumns = 1,
            Tabs = [ColorTab, BlurTab, DualTab],
        };
    }
}
