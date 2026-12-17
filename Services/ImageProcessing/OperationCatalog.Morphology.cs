using System.Runtime.CompilerServices;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>"Morfolojik İşlemler &amp; Nesne Analizi" kartları.</summary>
public static partial class OperationCatalog
{
    private static ChoiceParameter StructuringElementChoice(string key, string label) => new(key, label,
    [
        new ChoiceOption("3×3 Kare (9'luk)", StructuringElement.Square),
        new ChoiceOption("3×3 Artı (5'lik)", StructuringElement.Cross),
    ]);

    private static string ElementName(StructuringElement element) =>
        element == StructuringElement.Square ? "3×3 kare" : "3×3 artı";

    // =====================================================================
    // Morfolojik filtreler
    // =====================================================================

    private static ImageTool MorphologyTool(IImageProcessorService p)
    {
        const string Element = "mfElement", Operation = "mfOperation", Input = "mfInput";

        static bool IsRange(OperationArguments a) => a.GetInt(Input) == 1;

        static MorphologyOptions Options(OperationArguments a) => new(
            a.Get<StructuringElement>(Element),
            a.Get<MorphologyOperation>(Operation),
            IsRange(a)
                ? new ColorRange(Bounds(a, "mfRMin", "mfRMax"), Bounds(a, "mfGMin", "mfGMax"), Bounds(a, "mfBMin", "mfBMax"))
                : null);

        static string OperationName(MorphologyOperation operation) => operation switch
        {
            MorphologyOperation.Erosion => "Aşındırma",
            MorphologyOperation.Dilation => "Yayma",
            MorphologyOperation.Opening => "Açma",
            MorphologyOperation.Closing => "Kapama",
            _ => "Morfolojik Kenar",
        };

        static string Describe(OperationArguments a)
        {
            string matrix = a.Get<StructuringElement>(Element) == StructuringElement.Square
                ? "1 1 1\n1 1 1   B (9 eleman)\n1 1 1"
                : "0 1 0\n1 1 1   B (5 eleman)\n0 1 0";
            string rule = a.Get<MorphologyOperation>(Operation) switch
            {
                MorphologyOperation.Erosion => "f ⊖ B = min(B altındaki pikseller)",
                MorphologyOperation.Dilation => "f ⊕ B = max(B altındaki pikseller)",
                MorphologyOperation.Opening => "f ∘ B = (f ⊖ B) ⊕ B\nküçük beyaz noktaları siler",
                MorphologyOperation.Closing => "f • B = (f ⊕ B) ⊖ B\nküçük siyah boşlukları kapatır",
                _ => "kenar = f − (f ⊖ B)",
            };
            return $"{matrix}\n{rule}";
        }

        var (rangeParams, histogramRanges) = PerChannelBounds("mf", "Min", "Max", 0, 255, IsRange);

        return new ImageTool(
            "Morfolojik Filtreler", "Aşındırma · yayma · açma · kapama · kenar", "\uE80A",
            [
                StructuringElementChoice(Element, "Yapısal eleman (şablon)"),
                new ChoiceParameter(Operation, "Algoritma",
                [
                    new ChoiceOption("Aşındırma", MorphologyOperation.Erosion),
                    new ChoiceOption("Yayma", MorphologyOperation.Dilation),
                    new ChoiceOption("Açma", MorphologyOperation.Opening),
                    new ChoiceOption("Kapama", MorphologyOperation.Closing),
                    new ChoiceOption("Kenar (f − aşındırma)", MorphologyOperation.ErosionEdge),
                ]) { Columns = 2 },
                new ChoiceParameter(Input, "Ön plan",
                [
                    new ChoiceOption("Parlak pikseller", 0),
                    new ChoiceOption("RGB aralığı", 1),
                ]),
                new InfoParameter("mfRangeInfo", "RGB renk aralığı")
                {
                    Text = _ => "R, G ve B değerlerinin üçü de aralıkta olan pikseller beyaz, diğerleri siyah yapılır; işlem bu maskeye uygulanır.",
                    VisibleWhen = IsRange,
                },
                .. rangeParams,
                new InfoParameter("mfInfo", "Şablon / formül") { Text = Describe, Monospace = true },
            ],
            [
                new ToolAction("Uygula",
                    "Beyaz (parlak) pikseller ön plandır. Siyah-beyaz, gri ve renkli görüntüde çalışır (renklide kanal başına).\n" +
                    "Aşındırma: beyaz alan daralır · Yayma: beyaz alan genişler\n" +
                    "Açma: aşındırma + yayma · Kapama: yayma + aşındırma",
                    a =>
                    {
                        var o = Options(a);
                        return $"{OperationName(o.Operation)} · {ElementName(o.Element)}" + (o.Range is { } r ? $" · {r}" : "");
                    },
                    (img, a) => p.Morphology(img, Options(a))),
            ])
        {
            LivePreview = true,
            HistogramRanges = histogramRanges,
        };
    }

    // =====================================================================
    // Nesne etiketleme ve sayma
    // =====================================================================

    private static ImageTool ObjectCountTool(IImageProcessorService p)
    {
        const string Mode = "ocMode", Polarity = "ocPolarity", AutoThreshold = "ocAuto", Threshold = "ocThreshold",
            Opening = "ocOpening", Element = "ocElement", Fill = "ocFill", MinArea = "ocMinArea", SplitArea = "ocSplitArea",
            CoinRule = "ocCoinRule", Largest = "ocLargest", From50 = "ocFrom50", From1 = "ocFrom1", Canvas = "ocCanvas",
            Result = "ocResult";
        const int MaxListed = 200;

        static bool IsNuts(OperationArguments a) => a.GetInt(Mode) == 0;
        static bool IsCoins(OperationArguments a) => !IsNuts(a);
        static bool IsCoinRatio(OperationArguments a) => IsCoins(a) && a.GetInt(CoinRule) == 0;
        static bool IsCoinManual(OperationArguments a) => IsCoins(a) && a.GetInt(CoinRule) == 1;

        static ObjectCountOptions Options(OperationArguments a) => new(
            a.Get<ObjectPolarity>(Polarity),
            a.GetBool(AutoThreshold) ? null : a.GetInt(Threshold),
            a.GetBool(Opening) ? a.Get<StructuringElement>(Element) : null,
            a.GetBool(Fill),
            a.GetInt(MinArea),
            a.GetBool(Canvas),
            IsNuts(a) ? new NutClassifier(a.GetInt(SplitArea))
            : IsCoinRatio(a) ? new CoinRatioClassifier(a.Get<ObjectClass>(Largest))
            : new CoinDiameterClassifier(a.GetInt(From50), a.GetInt(From1)));

        static string ClassName(ObjectClass type) => type switch
        {
            ObjectClass.Walnut => "Ceviz",
            ObjectClass.Hazelnut => "Fındık",
            ObjectClass.Lira1 => "1 TL",
            ObjectClass.Kurus50 => "50 Kr",
            ObjectClass.Kurus25 => "25 Kr",
            _ => "Para değil",
        };

        static AnalysisResult Report(ObjectCountResult r, OperationArguments a, int? suggestedSplit)
        {
            var lines = new List<string>
            {
                r.Threshold is { } t
                    ? $"Eşik {t}{(a.GetBool(AutoThreshold) ? " (Otsu)" : "")} · {r.NoiseCount} küçük parça elendi"
                    : "Görüntü tek renk: nesne yok",
            };

            AnalysisCell[] cells;
            if (IsNuts(a))
            {
                cells =
                [
                    new("Toplam", r.Objects.Count.ToString(), "nesne"),
                    new("Ceviz", r.Count(ObjectClass.Walnut).ToString(), "turuncu çerçeve"),
                    new("Fındık", r.Count(ObjectClass.Hazelnut).ToString(), "yeşil çerçeve"),
                ];
                lines.Add(suggestedSplit is { } split
                    ? $"Önerilen ayırıcı alan: {split:N0} px²"
                    : "Alanlar iki belirgin gruba ayrılmıyor");
            }
            else
            {
                int lira = r.Count(ObjectClass.Lira1), fifty = r.Count(ObjectClass.Kurus50), twentyFive = r.Count(ObjectClass.Kurus25);
                int other = r.Count(ObjectClass.Unknown);
                decimal total = lira + fifty * 0.50m + twentyFive * 0.25m;
                cells =
                [
                    new("1 TL", lira.ToString(), $"{lira:0.00} TL · mavi"),
                    new("50 Kuruş", fifty.ToString(), $"{fifty * 0.50m:0.00} TL · turuncu"),
                    new("25 Kuruş", twentyFive.ToString(), $"{twentyFive * 0.25m:0.00} TL · yeşil"),
                    new("Toplam Tutar", $"{total:0.00} TL", $"{lira + fifty + twentyFive} para"),
                ];
                if (r.CoinLimits is { } limits)
                {
                    lines.Add($"50 Kr: Ø ≥ {limits.Kurus50From:0.0} px · 1 TL: Ø ≥ {limits.Lira1From:0.0} px");
                }
                if (other > 0)
                {
                    lines.Add($"{other} nesne para sayılmadı (daire değil veya çapı küçük; gri çerçeve)");
                }
            }

            foreach (var o in r.Objects.Take(MaxListed))
            {
                lines.Add($"#{o.Number} {ClassName(o.Class)} · {o.Area:N0} px² · Ø {o.Diameter:0.0}\n   ({o.X1}, {o.Y1}) – ({o.X2}, {o.Y2})");
            }
            if (r.Objects.Count > MaxListed)
            {
                lines.Add($"… ve {r.Objects.Count - MaxListed} nesne daha");
            }
            return new AnalysisResult(cells, string.Join("\n", lines));
        }

        // Sayımdan sonra mevcut görüntü boyanmış olur; ayar değiştirilip yeniden sayılırsa boyalı görüntü değil,
        // onun üretildiği görüntü kullanılır.
        var sources = new ConditionalWeakTable<ImageData, ImageData>();
        int? lastSuggestion = null;

        (ImageData, AnalysisResult) Run(ImageData img, OperationArguments a)
        {
            var source = sources.TryGetValue(img, out var original) ? original : img;
            var result = p.CountObjects(source, Options(a));
            sources.Add(result.Image, source);
            lastSuggestion = result.SuggestSplitArea();
            return (result.Image, Report(result, a, lastSuggestion));
        }

        return new ImageTool(
            "Nesne Etiketleme ve Sayma", "Ceviz / fındık · madeni para", "\uE8EF",
            [
                new ChoiceParameter(Mode, "Sınıflandırma",
                [
                    new ChoiceOption("Ceviz / Fındık", 0),
                    new ChoiceOption("Madeni Para", 1),
                ]),
                new ChoiceParameter(Polarity, "Nesne / zemin",
                [
                    new ChoiceOption("Koyu nesne", ObjectPolarity.DarkObjects),
                    new ChoiceOption("Açık nesne", ObjectPolarity.LightObjects),
                ]),
                new BoolParameter(AutoThreshold, "Eşiği otomatik bul (Otsu)", true),
                new IntRangeParameter(Threshold, "Eşik değeri", 1, 255, 128, [64, 100, 128, 160, 200])
                    { AllowTextInput = true, VisibleWhen = a => !a.GetBool(AutoThreshold) },
                new BoolParameter(Opening, "Gürültüyü Açma (Opening) ile temizle", true)
                    { ToolTip = "Etiketlemeden önce maskeye aşındırma + yayma uygulanır" },
                StructuringElementChoice(Element, "Açma şablonu") with { VisibleWhen = a => a.GetBool(Opening) },
                new BoolParameter(Fill, "Nesne içindeki boşlukları doldur", true)
                    { ToolTip = "Parlama veya kabartma yüzünden nesnenin içinde kalan zemin parçaları nesneye katılır" },
                new IntRangeParameter(MinArea, "Minimum alan (gürültü eşiği)", 0, 20000, 50, [20, 50, 200, 1000], v => $"{v} px²")
                    { AllowTextInput = true },

                new IntRangeParameter(SplitArea, "Ayırıcı alan (üstü ceviz)", 10, 500000, 5000, [1000, 5000, 20000, 100000], v => $"{v} px²")
                    { AllowTextInput = true, VisibleWhen = IsNuts },
                new ButtonParameter("ocSuggest", "Önerilen Alanı Kullan")
                {
                    ToolTip = "Son sayımda bulunan alanları iki gruba ayıran değeri yazar (önce bir kez sayım yapın)",
                    Click = _ => lastSuggestion is { } split
                        ? new Dictionary<string, object> { [SplitArea] = split }
                        : new Dictionary<string, object>(),
                    VisibleWhen = IsNuts,
                },

                new ChoiceParameter(CoinRule, "Çap sınırları",
                [
                    new ChoiceOption("Otomatik oran", 0),
                    new ChoiceOption("Elle (px)", 1),
                ]) { VisibleWhen = IsCoins },
                new ChoiceParameter(Largest, "Görseldeki en büyük para",
                [
                    new ChoiceOption("1 TL", ObjectClass.Lira1),
                    new ChoiceOption("50 Kr", ObjectClass.Kurus50),
                    new ChoiceOption("25 Kr", ObjectClass.Kurus25),
                ]) { VisibleWhen = IsCoinRatio },
                new InfoParameter("ocCoinInfo", "Gerçek çaplar")
                {
                    Text = _ => "1 TL 26,15 mm · 50 Kr 23,85 mm · 25 Kr 20,5 mm. Ölçek, en büyük paranın çapından bulunur.",
                    VisibleWhen = IsCoinRatio,
                },
                new IntRangeParameter(From50, "50 Kr için en küçük çap", 1, 2000, 90, [50, 90, 150, 300], v => $"{v} px")
                    { AllowTextInput = true, VisibleWhen = IsCoinManual },
                new IntRangeParameter(From1, "1 TL için en küçük çap", 1, 2000, 100, [60, 100, 170, 340], v => $"{v} px")
                    { AllowTextInput = true, VisibleWhen = IsCoinManual },

                new BoolParameter(Canvas, "Nesneleri siyah zemine çiz")
                    { ToolTip = "Kapalıyken nesneler orijinal görüntünün üzerine boyanır" },
                new ResultParameter(Result, "Sonuç")
                {
                    Hint = "Birbirine değen nesneler tek nesne sayılır.",
                },
            ],
            [
                ToolAction.WithResult("Etiketle ve Say",
                    "Eşikleme → (boşluk doldurma) → (açma) → 8-komşulu BFS ile bağlı bileşen etiketleme.\n" +
                    "Her nesne farklı renge boyanır; sınır kutusu ve numarası çizilir.",
                    a => IsNuts(a)
                        ? $"Ceviz / Fındık Sayımı · ayırıcı {a.GetInt(SplitArea)} px²"
                        : "Madeni Para Sayımı · " + (IsCoinRatio(a)
                            ? $"en büyük {ClassName(a.Get<ObjectClass>(Largest))}"
                            : $"50 Kr ≥ {a.GetInt(From50)} px, 1 TL ≥ {a.GetInt(From1)} px"),
                    Result,
                    Run),
            ])
        {
            LivePreview = true,
        };
    }

    // =====================================================================
    // Arka plan çıkarma ve birleştirme
    // =====================================================================

    private static ImageTool BackgroundTool(IImageProcessorService p)
    {
        const string Color = "bgColor", Tolerance = "bgTolerance", File = "bgFile", Fit = "bgFit";

        static BackgroundKey? Key(OperationArguments a) =>
            a.Find<PickedColor>(Color) is { } c ? new BackgroundKey(c.R, c.G, c.B, a.GetInt(Tolerance)) : null;

        static bool HasFile(OperationArguments a) => a.Find<LoadedImage>(File) is not null;

        return new ImageTool(
            "Arka Plan Değiştirme", "Chroma key · yeni zeminle birleştirme", "\uE91B",
            [
                new ColorPickParameter(Color, "Arka plan rengi")
                {
                    ArmLabel = "Arka Plan Rengi Seç",
                    Hint = "Butona basıp işlenmiş görüntüdeki düz arka plana tıklayın (3×3 ortalama renk alınır).",
                },
                new IntRangeParameter(Tolerance, "Tolerans", 0, 150, 40, [20, 40, 60, 90, 120]) { AllowTextInput = true },
                new InfoParameter("bgRule", "Kural")
                {
                    Text = _ => "√(ΔR² + ΔG² + ΔB²) ≤ tolerans olan pikseller saydam olur. Ön planda aynı renk varsa o da silinir.",
                },
                new ImageFileParameter(File, "Yeni arka plan")
                {
                    ButtonLabel = "Yeni Arka Plan Yükle",
                    Hint = "Yüklenince birleşik görüntü önizlenir; kalıcı yapmak için “Birleştir”e basın.",
                },
                new ChoiceParameter(Fit, "Otomatik boyutlandırma",
                [
                    new ChoiceOption("Zemini görsele", CompositeFit.BackgroundToForeground),
                    new ChoiceOption("Görseli zemine", CompositeFit.ForegroundToBackground),
                ]) { VisibleWhen = HasFile },
            ],
            [
                new ToolAction("Arka Planı Kaldır", "Seçilen renge yakın pikselleri saydam yapar",
                    a => $"Arka Plan Kaldırma · tolerans {a.GetInt(Tolerance)}",
                    (img, a) => p.RemoveBackground(img, Key(a)!))
                {
                    EnabledWhen = a => Key(a) is not null,
                },
                new ToolAction("Birleştir",
                    "Arka planı kaldırır ve ön planı yüklenen görüntüyle birleştirir.\n" +
                    "Arka planı önceden kaldırdıysanız renk seçmeniz gerekmez.",
                    a => $"Arka Plan Değiştirme · {a.Get<LoadedImage>(File).FileName}",
                    (img, a) => p.ReplaceBackground(img, Key(a), a.Get<LoadedImage>(File).Image, a.Get<CompositeFit>(Fit)))
                {
                    EnabledWhen = HasFile,
                },
            ])
        {
            LivePreview = true,
            PreviewAction = a => HasFile(a) ? 1 : 0,
        };
    }
}
