using System.Runtime.CompilerServices;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>İkinci görüntüyle çalışan kartlar (aritmetik, hareket, yansıma), belge temizleme ve filigran.</summary>
public static partial class OperationCatalog
{
    private const string SecondImageKey = "arSecond";

    /// <summary>İki görüntüyle çalışan tüm kartların ortak ikinci görüntüsü: bir kez yüklenir.</summary>
    private static readonly ImageFileParameter SecondImage = new(SecondImageKey, "İkinci görüntü")
    {
        IsShared = true,
        ButtonLabel = "İkinci Görüntüyü Yükle",
        Hint = "Boyutu farklıysa ana görüntünün boyutuna getirilir.",
    };

    private static bool HasSecond(OperationArguments a) => a.Find<LoadedImage>(SecondImageKey) is not null;

    private static string SecondName(OperationArguments a) => a.Get<LoadedImage>(SecondImageKey).FileName;

    /// <summary>
    /// İkinci görseli ana görselin boyutuna getiren, son sonucu saklayan fonksiyon: sürgü oynatılırken ölçekleme
    /// yinelenmez.
    /// </summary>
    private static Func<ImageData, OperationArguments, ImageData> SecondImageFitter(IImageProcessorService p)
    {
        Tuple<ImageData, ImageData>? last = null; // (yüklenen, ölçeklenmiş)
        return (first, a) =>
        {
            var loaded = a.Get<LoadedImage>(SecondImageKey).Image;
            if (last is { } c && ReferenceEquals(c.Item1, loaded) && c.Item2.Width == first.Width && c.Item2.Height == first.Height)
            {
                return c.Item2;
            }
            var fitted = p.ResizeTo(loaded, first.Width, first.Height);
            last = Tuple.Create(loaded, fitted);
            return fitted;
        };
    }

    private static string? ScalingNote(ImageData first, OperationArguments a)
    {
        var second = a.Get<LoadedImage>(SecondImageKey).Image;
        return second.Width == first.Width && second.Height == first.Height
            ? null
            : $"İkinci görüntü {second.Width}×{second.Height} boyutundan ölçeklendi.";
    }

    private static string Lines(params string?[] lines) => string.Join("\n", lines.Where(l => l is not null));

    // =====================================================================
    // İki görüntüyle aritmetik
    // =====================================================================

    private enum TwoImageOperation
    {
        Add,
        Subtract,
        Difference,
        Multiply,
        Divide,
    }

    private static ChoiceParameter OverflowChoice(string key) => new(key, "0–255 dışına taşan değerler",
    [
        new ChoiceOption("Kırp", OverflowMode.Clamp, "Sınırda sabitlenir"),
        new ChoiceOption("Başa sar", OverflowMode.Wrap, "255'ten sonra yeniden 0'dan başlar"),
        new ChoiceOption("Ölçekle", OverflowMode.Normalize, "Tüm sonuçlar 0–255 arasına oranlanır, ayrıntı kaybolmaz"),
    ]);

    private static ImageTool ArithmeticTool(IImageProcessorService p)
    {
        const string Operation = "arOperation", Mode = "adMode", Alpha = "adAlpha", Beta = "adBeta", Overflow = "arOverflow";

        static TwoImageOperation Op(OperationArguments a) => a.Get<TwoImageOperation>(Operation);
        static bool IsAdd(OperationArguments a) => Op(a) == TwoImageOperation.Add;
        static bool IsWeighted(OperationArguments a) => IsAdd(a) && a.Get<AdditionMode>(Mode) == AdditionMode.Weighted;

        var fit = SecondImageFitter(p);

        return new ImageTool(
            "İki Görüntüyle İşlem", "Topla, çıkar, çarp, böl", "\uE8EF",
            [
                SecondImage,
                new ChoiceParameter(Operation, "İşlem",
                [
                    new ChoiceOption("Topla", TwoImageOperation.Add, "İki görüntüyü üst üste bindirir"),
                    new ChoiceOption("Çıkar", TwoImageOperation.Subtract, "Ana görüntüden ikinciyi çıkarır"),
                    new ChoiceOption("Fark", TwoImageOperation.Difference, "Mutlak fark: değişen yerler parlak görünür"),
                    new ChoiceOption("Çarp", TwoImageOperation.Multiply, "İkinci görüntü maske gibi davranır: beyaz yerler kalır, siyah yerler kararır"),
                    new ChoiceOption("Böl", TwoImageOperation.Divide, "Ana görüntüyü ikinciye böler; düzensiz ışığı dengelemek için kullanılır"),
                ]) { Columns = 5 },
                new ChoiceParameter(Mode, "Toplama biçimi",
                [
                    new ChoiceOption("Oranları ben seçeyim", AdditionMode.Weighted),
                    new ChoiceOption("Parlaklıkları dengele", AdditionMode.BrightnessBalanced, "Koyu görüntüye daha büyük ağırlık verilir"),
                    new ChoiceOption("Doğrudan topla ve ölçekle", AdditionMode.Normalized, "Kırpılmadan toplanır, sonuç 0–255 arasına oranlanır"),
                ]) { Columns = 1, VisibleWhen = IsAdd },
                new DoubleRangeParameter(Alpha, "Ana görüntünün oranı", 0, 2, 0.5, 0.05, [0, 0.5, 1, 1.5, 2])
                    { AllowTextInput = true, VisibleWhen = IsWeighted },
                new DoubleRangeParameter(Beta, "İkinci görüntünün oranı", 0, 2, 0.5, 0.05, [0, 0.5, 1, 1.5, 2])
                    { AllowTextInput = true, VisibleWhen = IsWeighted },
                OverflowChoice(Overflow) with { VisibleWhen = a => !IsAdd(a) },
            ],
            [
                new ToolAction("Uygula", "Seçili işlemi ana görüntü ile ikinci görüntü arasında yapar",
                    a => Op(a) switch
                    {
                        TwoImageOperation.Add => "Toplama",
                        TwoImageOperation.Subtract => "Çıkarma",
                        TwoImageOperation.Difference => "Mutlak Fark",
                        TwoImageOperation.Multiply => "Çarpma",
                        _ => "Bölme",
                    } + $" · {SecondName(a)}",
                    (img, a) => Op(a) == TwoImageOperation.Add
                        ? p.AddImages(img, fit(img, a), new AdditionOptions(a.Get<AdditionMode>(Mode), a.GetDouble(Alpha), a.GetDouble(Beta))).Image
                        : p.CombineImages(img, fit(img, a), Op(a) switch
                        {
                            TwoImageOperation.Subtract => ArithmeticOperation.Subtract,
                            TwoImageOperation.Difference => ArithmeticOperation.AbsoluteDifference,
                            TwoImageOperation.Multiply => ArithmeticOperation.Multiply,
                            _ => ArithmeticOperation.Divide,
                        }, a.Get<OverflowMode>(Overflow)))
                {
                    EnabledWhen = HasSecond,
                },
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool ScalePixelsTool(IImageProcessorService p)
    {
        const string Factor = "spFactor", Overflow = "spOverflow";

        return new ImageTool(
            "Sabit Sayıyla Çarpma", "Tüm renk değerlerini bir sayıyla çarp", "\uE8EC",
            [
                new DoubleRangeParameter(Factor, "Çarpan", 0, 5, 1.5, 0.05, [0.5, 1.5, 2, 3]) { AllowTextInput = true },
                OverflowChoice(Overflow),
            ],
            [
                new ToolAction("Uygula", "1'den büyük sayılar aydınlatır, küçük sayılar karartır",
                    a => $"Çarpma · ×{a.GetDouble(Factor):0.00}",
                    (img, a) => p.ScalePixels(img, a.GetDouble(Factor), a.Get<OverflowMode>(Overflow))),
            ])
        {
            LivePreview = true,
        };
    }

    // =====================================================================
    // Cam yansıması giderme
    // =====================================================================

    private static ImageTool ReflectionRemovalTool(IImageProcessorService p)
    {
        const string Area = "rfArea", Threshold = "rfThreshold", Feather = "rfFeather";

        static bool IsDrawn(OperationArguments a) => a.GetBool(Area);

        var fit = SecondImageFitter(p);

        return new ImageTool(
            "Cam Yansımasını Giderme", "Işık açık ve kapalı iki fotoğrafı birleştir", "\uE91B",
            [
                new InfoParameter("rfInfo", "Nasıl kullanılır?")
                {
                    Text = _ => "Ana görüntü oda ışığı açıkken, ikinci görüntü aynı yerden ışık kapalıyken çekilmiş olmalı. " +
                                "Cam bölgesi ışıksız, oda ışıklı fotoğraftan alınır.",
                },
                SecondImage,
                new ChoiceParameter(Area, "Cam bölgesi",
                [
                    new ChoiceOption("Otomatik bul", false, "Işıksız fotoğrafta parlak kalan yerler cam kabul edilir"),
                    new ChoiceOption("Ben çizeyim", true),
                ]),
                new IntRangeParameter(Threshold, "Parlaklık eşiği", 1, 255, 50, [30, 50, 80, 120])
                    { AllowTextInput = true, VisibleWhen = a => !IsDrawn(a) },
                new RegionParameter(RoiKey, "Bölge") { IsOptional = true, VisibleWhen = IsDrawn },
                new IntRangeParameter(Feather, "Geçiş yumuşaklığı", 0, 60, 8, [0, 8, 20, 40], v => $"{v} px"),
            ],
            [
                new ToolAction("Yansımayı Gider", "İki fotoğrafın temiz kısımlarını birleştirir",
                    _ => "Cam Yansıması Giderme",
                    (img, a) => p.RemoveReflection(img, fit(img, a), new ReflectionOptions(
                        a.GetInt(Threshold), a.GetInt(Feather), IsDrawn(a) ? a.Get<PolygonRegion>(RoiKey) : null)))
                {
                    EnabledWhen = a => HasSecond(a) && (!IsDrawn(a) || a.Find<PolygonRegion>(RoiKey) is not null),
                },
            ])
        {
            LivePreview = true,
        };
    }

    // =====================================================================
    // Hareket algılama (fotokapan)
    // =====================================================================

    private static ImageTool MotionTool(IImageProcessorService p)
    {
        const string Threshold = "mtThreshold", MinArea = "mtMinArea", Opening = "mtOpening", Element = "mtElement",
            View = "mtView", Deviation = "mtDeviation", Scattered = "mtScattered", Target = "mtTarget", Margin = "mtMargin", Result = "mtResult";
        const int MaxListed = 100;

        static MotionOptions Options(OperationArguments a) => new(
            a.GetInt(Threshold),
            a.GetInt(MinArea),
            a.GetBool(Opening) ? a.Get<StructuringElement>(Element) : null,
            a.Get<MotionView>(View),
            a.GetBool(Deviation))
        {
            IgnoreScattered = a.GetBool(Scattered),
        };

        static string Pixels(double v) => $"{v:+0.0;−0.0;0.0} px";

        static AnalysisResult Report(MotionResult r, MotionTarget? focus, params string?[] notes)
        {
            AnalysisCell[] cells = focus is null
                ? [new("Hedef", "0", "hareket yok")]
                :
                [
                    new("Hedef", r.Targets.Count.ToString(), $"gösterilen: {focus.Number}."),
                    new("Büyüklük", $"{focus.Area:N0}", "piksel"),
                    new("Yatay sapma", Pixels(focus.DeltaX), focus.DeltaX >= 0 ? "ortanın sağında" : "ortanın solunda"),
                    new("Dikey sapma", Pixels(focus.DeltaY), focus.DeltaY >= 0 ? "ortanın altında" : "ortanın üstünde"),
                ];

            var lines = new List<string?> { $"Görüntünün %{r.ChangedRatio * 100:0.0} kadarı değişti, {r.NoiseCount} küçük parça elendi." };
            lines.AddRange(notes);
            lines.AddRange(r.Targets.Take(MaxListed).Select(t =>
                $"{t.Number}. hedef · merkez ({t.CenterX:0}, {t.CenterY:0})\n" +
                $"   yatay {Pixels(t.DeltaX)}, dikey {Pixels(t.DeltaY)}"));
            if (r.Targets.Count > MaxListed)
            {
                lines.Add($"… ve {r.Targets.Count - MaxListed} hedef daha");
            }
            return new AnalysisResult(cells, Lines([.. lines]));
        }

        // Uygulandıktan sonra mevcut görüntü işaretlenmiş veya kırpılmış olur; kart yeniden çalıştırılırsa onun üretildiği
        // görüntü kullanılır. Böylece kırmızı çizgiler hareket sanılmaz ve yakınlaştırma işaretsiz görüntüden yapılır.
        var sources = new ConditionalWeakTable<ImageData, ImageData>();
        var fit = SecondImageFitter(p);

        ImageData SourceOf(ImageData img) => sources.TryGetValue(img, out var original) ? original : img;

        (ImageData, AnalysisResult) Detect(ImageData img, OperationArguments a)
        {
            var source = SourceOf(img);
            var r = p.DetectMotion(source, fit(source, a), Options(a));
            sources.Add(r.Image, source);
            return (r.Image, Report(r, r.Targets.FirstOrDefault(), ScalingNote(source, a)));
        }

        (ImageData, AnalysisResult) Zoom(ImageData img, OperationArguments a)
        {
            var source = SourceOf(img);
            var r = p.DetectMotion(source, fit(source, a), Options(a) with { View = MotionView.Mask });
            int number = a.GetInt(Target);
            if (r.Targets.Count == 0)
            {
                throw new InvalidOperationException("Hareketli nesne bulunamadı. Fark eşiğini veya en küçük hedef boyutunu düşürün.");
            }
            if (number > r.Targets.Count)
            {
                throw new InvalidOperationException($"{number}. hedef yok; {r.Targets.Count} hedef bulundu.");
            }

            var target = r.Targets[number - 1];
            var (image, zoom) = p.ZoomToTarget(source, target, a.GetInt(Margin) / 100.0);
            sources.Add(image, source);
            return (image, Report(r, target, $"{number}. hedef {zoom:0.0} kat yakınlaştırıldı.", ScalingNote(source, a)));
        }

        return new ImageTool(
            "Hareket Algılama (Fotokapan)", "İki kare arasında hareket edeni bul", "\uE722",
            [
                new InfoParameter("mtInfo", "Nasıl kullanılır?")
                {
                    Text = _ => "Ana görüntü incelenecek kare, ikinci görüntü boş sahne veya önceki karedir. Kamera iki karede de aynı yerde durmalıdır.",
                },
                SecondImage,
                new IntRangeParameter(Threshold, "Fark eşiği (küçüldükçe daha duyarlı)", 0, 255, 40, [15, 25, 40, 60, 100]) { AllowTextInput = true },
                new IntRangeParameter(MinArea, "En küçük hedef", 0, 50000, 200, [0, 50, 200, 1000, 5000], v => $"{v} piksel") { AllowTextInput = true },
                new ChoiceParameter(View, "Gösterim",
                [
                    new ChoiceOption("İşaretli", MotionView.Marked),
                    new ChoiceOption("Fark", MotionView.Difference),
                    new ChoiceOption("Siyah-beyaz", MotionView.Mask),
                ]),
                new IntRangeParameter(Target, "Yakınlaştırılacak hedef", 1, 20, 1, [1, 2, 3, 4, 5], v => $"{v}. hedef"),
                new BoolParameter(Scattered, "Yaprak ve dal kıpırtısını yok say")
                    { ToolTip = "Dağınık, seyrek değişimler hedef sayılmaz" },
                new BoolParameter(Opening, "Küçük gürültüleri temizle", true) { IsAdvanced = true },
                StructuringElementChoice(Element, "Temizleme şablonu") with { IsAdvanced = true, VisibleWhen = a => a.GetBool(Opening) },
                new BoolParameter(Deviation, "Merkezden hedefe sapma çizgisi çiz", true)
                    { IsAdvanced = true, VisibleWhen = a => a.Get<MotionView>(View) == MotionView.Marked },
                new IntRangeParameter(Margin, "Yakınlaştırmada kenar payı", 0, 100, 10, [0, 10, 25, 50], v => $"%{v}") { IsAdvanced = true },
                new ResultParameter(Result, "Sonuç"),
            ],
            [
                ToolAction.WithResult("Hareketi Bul ve İşaretle", "Değişen nesneleri çerçeveler; en büyük hedef 1 numaradır",
                    a => "Hareket Algılama" + a.Get<MotionView>(View) switch
                    {
                        MotionView.Difference => " · fark",
                        MotionView.Mask => " · siyah-beyaz",
                        _ => "",
                    },
                    Result, Detect) with { EnabledWhen = HasSecond },
                ToolAction.WithResult("Hedefi Yakınlaştır", "Seçili hedefi işaretsiz görüntüden keser ve büyütür",
                    a => $"Yakınlaştırma · {a.GetInt(Target)}. hedef",
                    Result, Zoom) with { EnabledWhen = HasSecond },
            ])
        {
            LivePreview = true,
            ActionColumns = 1,
        };
    }

    // =====================================================================
    // Gölgeli belge temizleme
    // =====================================================================

    private static ImageTool ShadowTool(IImageProcessorService p)
    {
        const string Window = "sdWindow", Strengthen = "sdStrengthen", Output = "sdOutput", Auto = "sdAuto", Threshold = "sdThreshold";

        static bool IsBlackWhite(OperationArguments a) => a.Get<ShadowOutput>(Output) == ShadowOutput.BlackWhite;
        static int WindowSize(int value) => value | 1; // çift değer bir üst tek sayıya tamamlanır

        static ShadowRemovalOptions Options(OperationArguments a) => new(
            WindowSize(a.GetInt(Window)),
            a.Get<ShadowOutput>(Output),
            a.GetBool(Strengthen),
            a.GetBool(Auto) ? null : a.GetInt(Threshold));

        return new ImageTool(
            "Belge Gölgesini Temizleme", "Gölgeli kâğıdı düz beyaz yap", "\uE8A5",
            [
                new IntRangeParameter(Window, "Pencere (yazı kalınlığından büyük olmalı)", ShadowRemovalOptions.MinWindow, ShadowRemovalOptions.MaxWindow, 21,
                    [11, 21, 35, 51, 101], v => $"{WindowSize(v)} × {WindowSize(v)}"),
                new BoolParameter(Strengthen, "Gölgede kalan yazıyı koyulaştır")
                    { ToolTip = "Koyu gölgedeki yazı da aydınlıktaki kadar koyu çıkar" },
                new ChoiceParameter(Output, "Çıktı",
                [
                    new ChoiceOption("Renkli", ShadowOutput.Color),
                    new ChoiceOption("Gri", ShadowOutput.Grayscale),
                    new ChoiceOption("Siyah-beyaz", ShadowOutput.BlackWhite),
                ], DefaultIndex: 1),
                new BoolParameter(Auto, "Eşiği kendisi bulsun", true) { VisibleWhen = IsBlackWhite },
                new IntRangeParameter(Threshold, "Eşik değeri", 1, 255, 160, [100, 130, 160, 190, 220])
                    { AllowTextInput = true, VisibleWhen = a => IsBlackWhite(a) && !a.GetBool(Auto) },
            ],
            [
                new ToolAction("Gölgeyi Temizle", "Düzensiz ışığı giderir, kâğıdı beyaza çeker",
                    a =>
                    {
                        var o = Options(a);
                        string output = o.Output switch
                        {
                            ShadowOutput.Color => "renkli",
                            ShadowOutput.Grayscale => "gri",
                            _ => "siyah-beyaz",
                        };
                        return $"Gölge Temizleme · {output}";
                    },
                    (img, a) => p.RemoveShadow(img, Options(a))),
            ])
        {
            LivePreview = true,
        };
    }

    // =====================================================================
    // Filigran
    // =====================================================================

    private static ImageTool WatermarkTool(IImageProcessorService p)
    {
        const string Text = "wmText", Size = "wmSize", Angle = "wmAngle", Opacity = "wmOpacity", Color = "wmColor",
            CustomColor = "wmCustom", Layout = "wmLayout", Gap = "wmGap";
        const int Custom = -1; // diğer renk seçenekleri 0xRRGGBB

        static bool IsCustom(OperationArguments a) => a.GetInt(Color) == Custom;
        static bool IsTiled(OperationArguments a) => a.Get<WatermarkLayout>(Layout) == WatermarkLayout.Tiled;

        static WatermarkOptions Options(OperationArguments a)
        {
            int rgb = IsCustom(a)
                ? (a.Get<Rgb>(CustomColor).R << 16) | (a.Get<Rgb>(CustomColor).G << 8) | a.Get<Rgb>(CustomColor).B
                : a.GetInt(Color);
            return new WatermarkOptions(
                a.Get<string>(Text).Trim(), a.GetInt(Size), a.GetInt(Angle), a.GetInt(Opacity) / 100.0,
                ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb), a.Get<WatermarkLayout>(Layout), a.GetInt(Gap) / 100.0);
        }

        return new ImageTool(
            "Filigran", "Saydam yazı ekle (watermark)", "\uE8D2",
            [
                new TextParameter(Text, "Yazı", "FİLİGRAN") { MaxLength = WatermarkOptions.MaxTextLength },
                new IntRangeParameter(Size, "Yazı boyutu", 8, 600, 64, [24, 48, 64, 128, 256], v => $"{v} px") { AllowTextInput = true },
                new IntRangeParameter(Angle, "Açı", -90, 90, -45, [-90, -45, 0, 45, 90], v => $"{v}°") { AllowTextInput = true },
                new IntRangeParameter(Opacity, "Belirginlik", 5, 100, 30, [10, 30, 50, 75, 100], v => $"%{v}") { AllowTextInput = true },
                new ChoiceParameter(Color, "Renk",
                [
                    new ChoiceOption("Beyaz", 0xFFFFFF),
                    new ChoiceOption("Siyah", 0x000000),
                    new ChoiceOption("Gri", 0x808080),
                    new ChoiceOption("Kırmızı", 0xE01E1E),
                    new ChoiceOption("Mavi", 0x1E50DC),
                    new ChoiceOption("Özel", Custom),
                ], DefaultIndex: 2) { Columns = 3 }, // gri hem açık hem koyu zeminde görünür
                new ColorParameter(CustomColor, "Özel renk", new Rgb(255, 200, 0)) { VisibleWhen = IsCustom },
                new ChoiceParameter(Layout, "Yerleşim",
                [
                    new ChoiceOption("Ortada", WatermarkLayout.Centered),
                    new ChoiceOption("Tüm görüntüye", WatermarkLayout.Tiled),
                ]),
                new IntRangeParameter(Gap, "Yazılar arası boşluk", 25, 600, 150, [50, 150, 300, 500], v => $"%{v}") { VisibleWhen = IsTiled },
            ],
            [
                new ToolAction("Filigranı Ekle", "Yazıyı görüntünün üzerine işler",
                    a =>
                    {
                        string text = a.Get<string>(Text).Trim();
                        return $"Filigran · “{(text.Length > 20 ? text[..20] + "…" : text)}”";
                    },
                    (img, a) => p.AddWatermark(img, Options(a)))
                {
                    EnabledWhen = a => !string.IsNullOrWhiteSpace(a.Get<string>(Text)),
                },
            ])
        {
            LivePreview = true,
        };
    }
}
