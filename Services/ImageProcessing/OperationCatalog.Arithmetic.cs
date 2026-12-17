using System.Runtime.CompilerServices;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>"Aritmetik İşlemler, Hareket &amp; Filigran" kartları.</summary>
public static partial class OperationCatalog
{
    private const string SecondImageKey = "arSecond";

    /// <summary>Toplama, hareket algılama ve mantıksal operatör kartlarının ortak ikinci görseli: bir kez yüklenir.</summary>
    private static readonly ImageFileParameter SecondImage = new(SecondImageKey, "İkinci görsel (P2)")
    {
        IsShared = true,
        ButtonLabel = "İkinci Görsel Yükle",
        Hint = "Boyutu farklıysa otomatik olarak ana görselin boyutuna ölçeklenir. Toplama, hareket algılama ve mantıksal operatör kartlarında ortaktır.",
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
            : $"2. görsel ölçeklendi: {second.Width}×{second.Height} → {first.Width}×{first.Height}";
    }

    private static string Lines(params string?[] lines) => string.Join("\n", lines.Where(l => l is not null));

    // =====================================================================
    // İki görüntüyü toplama
    // =====================================================================

    private static ImageTool AdditionTool(IImageProcessorService p)
    {
        const string Mode = "adMode", Alpha = "adAlpha", Beta = "adBeta", Result = "adResult";

        static AdditionMode M(OperationArguments a) => a.Get<AdditionMode>(Mode);
        static bool IsWeighted(OperationArguments a) => M(a) == AdditionMode.Weighted;

        var fit = SecondImageFitter(p);

        (ImageData, AnalysisResult) Run(ImageData img, OperationArguments a)
        {
            var r = p.AddImages(img, fit(img, a), new AdditionOptions(M(a), a.GetDouble(Alpha), a.GetDouble(Beta)));
            AnalysisCell[] cells =
            [
                new("Ort. parlaklık 1", $"{r.Average1:0.0}", $"ağırlık × {r.Alpha:0.00}"),
                new("Ort. parlaklık 2", $"{r.Average2:0.0}", $"ağırlık × {r.Beta:0.00}"),
            ];
            string range = $"Toplam aralığı: [{r.Minimum:0}, {r.Maximum:0}]";
            return (r.Image, new AnalysisResult(cells, Lines(
                M(a) == AdditionMode.Normalized ? $"{range} → [0, 255]" : $"{range} · kırpılan %{r.ClippedRatio * 100:0.0}",
                ScalingNote(img, a))));
        }

        return new ImageTool(
            "Görüntü Toplama", "Ağırlıklı · dengeli · normalizasyonlu", "\uE710",
            [
                SecondImage,
                new ChoiceParameter(Mode, "Toplama modu",
                [
                    new ChoiceOption("Manuel ağırlıklı", AdditionMode.Weighted),
                    new ChoiceOption("Otomatik parlaklık dengeli", AdditionMode.BrightnessBalanced),
                    new ChoiceOption("Normalizasyonlu doğrudan", AdditionMode.Normalized),
                ]) { Columns = 1 },
                new DoubleRangeParameter(Alpha, "Oran 1 (α · ana görsel)", 0, 2, 0.5, 0.05, [0, 0.5, 1, 1.5, 2])
                    { AllowTextInput = true, VisibleWhen = IsWeighted },
                new DoubleRangeParameter(Beta, "Oran 2 (β · ikinci görsel)", 0, 2, 0.5, 0.05, [0, 0.5, 1, 1.5, 2])
                    { AllowTextInput = true, VisibleWhen = IsWeighted },
                new InfoParameter("adRule", "Formül")
                {
                    Text = a => M(a) switch
                    {
                        AdditionMode.Weighted => "α·P1 + β·P2, sonuç 0–255'e kırpılır.",
                        AdditionMode.BrightnessBalanced => "α = ort2 / (ort1 + ort2), β = ort1 / (ort1 + ort2): koyu görsel daha büyük ağırlık alır.",
                        _ => "T = P1 + P2 (0–510), sonuç = (T − min) / (max − min) × 255. Kırpma yapılmaz.",
                    },
                },
                new ResultParameter(Result, "Sonuç"),
            ],
            [
                ToolAction.WithResult("Topla", "İkinci görseli mevcut (işlenmiş) görüntüyle seçili modda toplar",
                    a => "Görüntü Toplama · " + M(a) switch
                    {
                        AdditionMode.Weighted => $"{a.GetDouble(Alpha):0.00}·P1 + {a.GetDouble(Beta):0.00}·P2",
                        AdditionMode.BrightnessBalanced => "parlaklık dengeli",
                        _ => "normalizasyonlu",
                    } + $" · {SecondName(a)}",
                    Result, Run) with { EnabledWhen = HasSecond },
            ])
        {
            LivePreview = true,
        };
    }

    // =====================================================================
    // Hareket algılama (foto kapan)
    // =====================================================================

    private static ImageTool MotionTool(IImageProcessorService p)
    {
        const string Threshold = "mtThreshold", MinArea = "mtMinArea", Opening = "mtOpening", Element = "mtElement",
            View = "mtView", Deviation = "mtDeviation", Target = "mtTarget", Margin = "mtMargin", Result = "mtResult";
        const int MaxListed = 100;

        static MotionOptions Options(OperationArguments a) => new(
            a.GetInt(Threshold),
            a.GetInt(MinArea),
            a.GetBool(Opening) ? a.Get<StructuringElement>(Element) : null,
            a.Get<MotionView>(View),
            a.GetBool(Deviation));

        static string Pixels(double v) => $"{v:+0.0;−0.0;0.0} px";

        static AnalysisResult Report(MotionResult r, MotionTarget? focus, params string?[] notes)
        {
            AnalysisCell[] cells = focus is null
                ? [new("Hedef", "0", "hareket algılanmadı")]
                :
                [
                    new("Hedef sayısı", r.Targets.Count.ToString(), $"aşağıda: #{focus.Number}"),
                    new("Alan", $"{focus.Area:N0}", "px²"),
                    new("Sapma dx", Pixels(focus.DeltaX), focus.DeltaX >= 0 ? "ortanın sağında" : "ortanın solunda"),
                    new("Sapma dy", Pixels(focus.DeltaY), focus.DeltaY >= 0 ? "ortanın altında" : "ortanın üstünde"),
                ];

            var lines = new List<string?> { $"Değişen piksel %{r.ChangedRatio * 100:0.00} · {r.NoiseCount} küçük parça elendi" };
            lines.AddRange(notes);
            lines.AddRange(r.Targets.Take(MaxListed).Select(t =>
                $"#{t.Number} · {t.Area:N0} px² · merkez ({t.CenterX:0.0}, {t.CenterY:0.0})\n" +
                $"   dx {Pixels(t.DeltaX)}, dy {Pixels(t.DeltaY)}\n" +
                $"   kutu ({t.X1}, {t.Y1}) – ({t.X2}, {t.Y2})"));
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
                throw new InvalidOperationException("Hareketli nesne bulunamadı. Fark eşiğini veya minimum alanı düşürün.");
            }
            if (number > r.Targets.Count)
            {
                throw new InvalidOperationException($"#{number} numaralı hedef yok; {r.Targets.Count} hedef bulundu.");
            }

            var target = r.Targets[number - 1];
            var (image, zoom) = p.ZoomToTarget(source, target, a.GetInt(Margin) / 100.0);
            sources.Add(image, source);
            return (image, Report(r, target, $"#{number} yakınlaştırıldı: {zoom:0.0}×", ScalingNote(source, a)));
        }

        return new ImageTool(
            "Hareket Algılama", "Foto kapan: |P1 − P2| · hedef işaretleme", "\uE722",
            [
                SecondImage,
                new InfoParameter("mtInfo", "Nasıl kullanılır")
                {
                    Text = _ => "Ana görsel incelenecek kare, ikinci görsel boş sahne veya önceki karedir. Kamera iki karede de sabit olmalıdır. " +
                        "Nesne iki karede de varsa hem eski hem yeni yeri işaretlenir.",
                },
                new IntRangeParameter(Threshold, "Fark eşik değeri", 0, 255, 40, [15, 25, 40, 60, 100]) { AllowTextInput = true },
                new IntRangeParameter(MinArea, "Minimum alan (gürültü eleme)", 0, 50000, 200, [0, 50, 200, 1000, 5000], v => $"{v} px²")
                    { AllowTextInput = true },
                new BoolParameter(Opening, "Gürültüyü Açma (Opening) ile temizle", true)
                    { ToolTip = "Etiketlemeden önce maskeye aşındırma + yayma uygulanır" },
                StructuringElementChoice(Element, "Açma şablonu") with { VisibleWhen = a => a.GetBool(Opening) },
                new ChoiceParameter(View, "Görünüm",
                [
                    new ChoiceOption("İşaretli", MotionView.Marked),
                    new ChoiceOption("|P1 − P2|", MotionView.Difference),
                    new ChoiceOption("Maske", MotionView.Mask),
                ]),
                new BoolParameter(Deviation, "Ortadan ana hedefe dx / dy çizgisi çiz", true)
                    { VisibleWhen = a => a.Get<MotionView>(View) == MotionView.Marked },
                new IntRangeParameter(Target, "Yakınlaştırılacak hedef", 1, 20, 1, [1, 2, 3, 4, 5], v => $"#{v}")
                    { AllowTextInput = true },
                new IntRangeParameter(Margin, "Yakınlaştırma kenar payı", 0, 100, 10, [0, 10, 25, 50], v => $"%{v}"),
                new ResultParameter(Result, "Sonuç")
                {
                    Hint = "Hedefler alana göre numaralanır: #1 en büyük olandır.",
                },
            ],
            [
                ToolAction.WithResult("Hareketi Algıla ve İşaretle",
                    "|P1 − P2| → eşikleme → (açma) → 8-komşulu etiketleme → minimum alan.\n" +
                    "Ağırlık merkezine kırmızı + (artikel), çevresine sınır kutusu çizilir.",
                    a => "Hareket Algılama" + a.Get<MotionView>(View) switch
                    {
                        MotionView.Difference => " · mutlak fark",
                        MotionView.Mask => $" · maske · eşik {a.GetInt(Threshold)}",
                        _ => $" · eşik {a.GetInt(Threshold)} · min {a.GetInt(MinArea)} px²",
                    },
                    Result, Detect) with { EnabledWhen = HasSecond },
                ToolAction.WithResult("Hedefi Yakınlaştır (Auto-Zoom)",
                    "Seçili hedefin sınır kutusunu işaretsiz görüntüden kırpıp büyütür (en fazla 8×).\n" +
                    "Tam görüntüye Geri Al ile veya yeniden algılayarak dönülür.",
                    a => $"Auto-Zoom · hedef #{a.GetInt(Target)}",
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
            "Gölgeli Belge Temizleme", "Zemin ışığını çıkarır, yazıyı netleştirir", "\uE8A5",
            [
                new IntRangeParameter(Window, "Zemin penceresi", ShadowRemovalOptions.MinWindow, ShadowRemovalOptions.MaxWindow, 21,
                    [11, 21, 35, 51, 101], v => $"{WindowSize(v)} × {WindowSize(v)}"),
                new BoolParameter(Strengthen, "Gölgede kalan yazıyı güçlendir")
                {
                    ToolTip = "Zemin tahmininden yazı çıkarılır (morfolojik kapama) ve fark yerel ışığa bölünür;\nkoyu gölgedeki yazı da aydınlıktaki kadar koyu çıkar.",
                },
                new InfoParameter("sdRule", "Formül")
                {
                    Text = a => (a.GetBool(Strengthen)
                        ? "(Orijinal − ZeminTahmini) × 255 / ZeminTahmini + 255"
                        : "Orijinal − ZeminTahmini + 255") +
                        ", ardından [0, 255]'e normalizasyon. Pencere, harf çizgilerinin kalınlığından belirgin büyük olmalıdır.",
                },
                new ChoiceParameter(Output, "Çıktı",
                [
                    new ChoiceOption("Renkli", ShadowOutput.Color),
                    new ChoiceOption("Gri", ShadowOutput.Grayscale),
                    new ChoiceOption("S/B belge", ShadowOutput.BlackWhite),
                ], DefaultIndex: 1),
                new BoolParameter(Auto, "Eşiği otomatik bul (Otsu)", true) { VisibleWhen = IsBlackWhite },
                new IntRangeParameter(Threshold, "Eşik değeri", 1, 255, 160, [100, 130, 160, 190, 220])
                    { AllowTextInput = true, VisibleWhen = a => IsBlackWhite(a) && !a.GetBool(Auto) },
            ],
            [
                new ToolAction("Gölgeyi Temizle", "Düzensiz aydınlatmayı giderir, zemini beyaza çeker",
                    a =>
                    {
                        var o = Options(a);
                        string output = o.Output switch
                        {
                            ShadowOutput.Color => "renkli",
                            ShadowOutput.Grayscale => "gri",
                            _ => o.Threshold is { } t ? $"S/B eşik {t}" : "S/B Otsu",
                        };
                        return $"Gölge Temizleme · {o.WindowSize}×{o.WindowSize} · {output}" + (o.StrengthenText ? " · güçlendirilmiş" : "");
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
            Red = "wmR", Green = "wmG", Blue = "wmB", Layout = "wmLayout", Gap = "wmGap";
        const int Custom = -1; // diğer renk seçenekleri 0xRRGGBB

        static bool IsCustom(OperationArguments a) => a.GetInt(Color) == Custom;
        static bool IsTiled(OperationArguments a) => a.Get<WatermarkLayout>(Layout) == WatermarkLayout.Tiled;

        static WatermarkOptions Options(OperationArguments a)
        {
            int rgb = IsCustom(a)
                ? (a.GetInt(Red) << 16) | (a.GetInt(Green) << 8) | a.GetInt(Blue)
                : a.GetInt(Color);
            return new WatermarkOptions(
                a.Get<string>(Text).Trim(), a.GetInt(Size), a.GetInt(Angle), a.GetInt(Opacity) / 100.0,
                ((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb), a.Get<WatermarkLayout>(Layout), a.GetInt(Gap) / 100.0);
        }

        static IntRangeParameter Channel(string key, string label, int value) =>
            new(key, label, 0, 255, value) { AllowTextInput = true, VisibleWhen = IsCustom };

        return new ImageTool(
            "Filigran (Watermark)", "Çapraz, saydam yazı ekler", "\uE8D2",
            [
                new TextParameter(Text, "Metin", "FİLİGRAN") { MaxLength = WatermarkOptions.MaxTextLength },
                new IntRangeParameter(Size, "Yazı boyutu", 8, 600, 64, [24, 48, 64, 128, 256], v => $"{v} px") { AllowTextInput = true },
                new IntRangeParameter(Angle, "Açı", -90, 90, -45, [-90, -45, 0, 45, 90], v => $"{v}°") { AllowTextInput = true },
                new InfoParameter("wmAngleInfo", "Açı yönü")
                {
                    Text = _ => "−45°: sol alttan sağ üste · +45°: sol üstten sağ alta (pozitif açı saat yönünde).",
                },
                new IntRangeParameter(Opacity, "Saydamlık / Opacity (%100 = opak)", 5, 100, 30, [10, 30, 50, 75, 100], v => $"%{v}") { AllowTextInput = true },
                new ChoiceParameter(Color, "Renk",
                [
                    new ChoiceOption("Beyaz", 0xFFFFFF),
                    new ChoiceOption("Siyah", 0x000000),
                    new ChoiceOption("Gri", 0x808080),
                    new ChoiceOption("Kırmızı", 0xE01E1E),
                    new ChoiceOption("Mavi", 0x1E50DC),
                    new ChoiceOption("Özel", Custom),
                ], DefaultIndex: 2) { Columns = 3 }, // gri hem açık hem koyu zeminde görünür
                Channel(Red, "Kırmızı (R)", 255),
                Channel(Green, "Yeşil (G)", 200),
                Channel(Blue, "Mavi (B)", 0),
                new ChoiceParameter(Layout, "Yerleşim",
                [
                    new ChoiceOption("Ortada", WatermarkLayout.Centered),
                    new ChoiceOption("Döşeli (tiled)", WatermarkLayout.Tiled),
                ]),
                new IntRangeParameter(Gap, "Döşeme aralığı", 25, 600, 150, [50, 150, 300, 500], v => $"%{v}") { VisibleWhen = IsTiled },
            ],
            [
                new ToolAction("Filigran Uygula", "Yazıyı görüntünün üzerine işler: yeni = renk × opaklık + eski × (1 − opaklık)",
                    a =>
                    {
                        string text = a.Get<string>(Text).Trim();
                        return $"Filigran · “{(text.Length > 20 ? text[..20] + "…" : text)}” · {a.GetInt(Angle)}° · %{a.GetInt(Opacity)}" +
                            (IsTiled(a) ? " · döşeli" : "");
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
