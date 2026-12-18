using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>"Işık" kategorisinin kartları: parlaklık, kontrast, histogram işlemleri, gece görüşü.</summary>
public static partial class OperationCatalog
{
    private static ImageTool BrightnessGammaTool(IImageProcessorService p)
    {
        const string Brightness = "brightness", Gamma = "gamma";

        return new ImageTool(
            "Parlaklık ve Gamma", "Görüntüyü aydınlat veya karart", "\uE706",
            [
                new IntRangeParameter(Brightness, "Parlaklık", -255, 255, 0, [-100, -50, 0, 50, 100], Signed) { AllowTextInput = true },
                new DoubleRangeParameter(Gamma, "Gamma (1'den büyükse karanlık yerler açılır)", 0.1, 3.0, 1.0, 0.05, [0.5, 1.0, 1.5, 2.2, 3.0])
                    { AllowTextInput = true },
            ],
            [
                new ToolAction("Uygula", "Önce parlaklığı, sonra gammayı uygular",
                    a => $"Parlaklık {Signed(a.GetInt(Brightness))} · gamma {a.GetDouble(Gamma):0.00}",
                    (img, a) => p.AdjustBrightnessGamma(img, a.GetInt(Brightness), a.GetDouble(Gamma))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool ContrastTool(IImageProcessorService p) => new(
        "Kontrast", "Koyu ile açık arasındaki farkı artır veya azalt", "\uE793",
        [
            new IntRangeParameter("ctLevel", "Kontrast", -255, 255, 60, [-100, -50, 0, 50, 100, 200], Signed) { AllowTextInput = true },
        ],
        [
            new ToolAction("Uygula", "Seçilen kontrast düzeyini uygular",
                a => $"Kontrast {Signed(a.GetInt("ctLevel"))}", (img, a) => p.AdjustContrast(img, a.GetInt("ctLevel"))),
            new ToolAction("Otomatik", "En koyu ve en açık değerleri bulup kontrastı kendiliğinden ayarlar",
                _ => "Otomatik Kontrast", (img, _) => p.AutoContrast(img)),
        ])
    {
        LivePreview = true,
    };

    private static ImageTool ContrastStretchTool(IImageProcessorService p)
    {
        const string ModeKey = "csMode";

        static ContrastMode Mode(OperationArguments a) => a.Get<ContrastMode>(ModeKey);
        static bool IsCommon(OperationArguments a) => Mode(a) != ContrastMode.PerChannel;
        static bool IsPerChannel(OperationArguments a) => Mode(a) == ContrastMode.PerChannel;

        var (rgbParams, rgbRanges) = PerChannelBounds("cs", "X1", "X2", "alt", "üst", 50, 200, IsPerChannel);

        return new ImageTool(
            "Kontrast Germe", "Histogramdan seçilen aralığı tüm tonlara yay", "\uE9D2",
            [
                new ChoiceParameter(ModeKey, "Uygulama",
                [
                    new ChoiceOption("Gri", ContrastMode.Grayscale),
                    new ChoiceOption("Renkli", ContrastMode.RgbCommon, "Üç kanala aynı sınırlar uygulanır"),
                    new ChoiceOption("Kanal kanal", ContrastMode.PerChannel, "R, G ve B için ayrı sınırlar"),
                ]),
                new InfoParameter("csInfo", "Sınırları histogramdan seçin")
                    { Text = _ => "Alttaki grafiğe sol tık alt sınırı, sağ tık üst sınırı belirler." },
                Bound("csX1", "Alt sınır", 50, IsCommon),
                Bound("csX2", "Üst sınır", 200, IsCommon),
                .. rgbParams,
            ],
            [
                new ToolAction("Uygula", "Alt sınır siyah, üst sınır beyaz olacak biçimde tonları yayar",
                    a => Mode(a) switch
                    {
                        ContrastMode.Grayscale => $"Kontrast Germe · gri {Bounds(a, "csX1", "csX2")}",
                        ContrastMode.RgbCommon => $"Kontrast Germe · renkli {Bounds(a, "csX1", "csX2")}",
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
            HistogramRanges = [new HistogramRange(HistogramChannel.Luminance, "csX1", "csX2", "Alt", "Üst"), .. rgbRanges],
        };
    }

    private static ImageTool NormalizationTool(IImageProcessorService p)
    {
        const string Source = "cmpSource", Min = "cmpMin", Max = "cmpMax";

        return new ImageTool(
            "Histogram Sıkıştırma ve Normalizasyon", "Tüm tonları istenen aralığa taşı", "\uE73F",
            [
                new ChoiceParameter(Source, "Başlangıç aralığı",
                [
                    new ChoiceOption("0 – 255", false, "Sıkıştırma: tüm olası değerler hedef aralığa sığdırılır"),
                    new ChoiceOption("Görüntününki", true, "Normalizasyon: görüntüdeki en küçük ve en büyük değer hedef aralığın uçlarına taşınır"),
                ]),
                new IntRangeParameter(Min, "En koyu değer", 0, 255, 100, [0, 50, 100]) { AllowTextInput = true },
                new IntRangeParameter(Max, "En açık değer", 0, 255, 255, [150, 180, 200, 255]) { AllowTextInput = true },
            ],
            [
                new ToolAction("Uygula", "Tonları seçilen aralığa taşır",
                    a => $"{(a.GetBool(Source) ? "Normalizasyon" : "Histogram Sıkıştırma")} · {a.GetInt(Min)}–{a.GetInt(Max)}",
                    (img, a) => a.GetBool(Source)
                        ? p.NormalizeRange(img, a.GetInt(Min), a.GetInt(Max))
                        : p.CompressHistogram(img, a.GetInt(Min), a.GetInt(Max))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool BandPassTool(IImageProcessorService p)
    {
        const string ModeKey = "thrMode";

        static bool IsGray(OperationArguments a) => a.Get<ThresholdMode>(ModeKey) == ThresholdMode.Grayscale;
        static bool IsRgb(OperationArguments a) => !IsGray(a);

        var (rgbParams, rgbRanges) = PerChannelBounds("thr", "Min", "Max", "alt", "üst", 50, 200, IsRgb);

        return new ImageTool(
            "Ton Aralığı Seçme", "Yalnızca seçilen aralıktaki tonlar kalsın", "\uE71C",
            [
                new ChoiceParameter(ModeKey, "Uygulama",
                [
                    new ChoiceOption("Gri", ThresholdMode.Grayscale),
                    new ChoiceOption("Kanal kanal", ThresholdMode.PerChannel, "R, G ve B için ayrı sınırlar"),
                ]),
                new InfoParameter("thrInfo", "Sınırları histogramdan seçin")
                    { Text = _ => "Alttaki grafiğe sol tık alt sınırı, sağ tık üst sınırı belirler. Aralık dışındaki tonlar siyah olur." },
                Bound("thrMin", "Alt sınır", 50, IsGray),
                Bound("thrMax", "Üst sınır", 200, IsGray),
                .. rgbParams,
            ],
            [
                new ToolAction("Uygula", "Aralığın dışında kalan değerleri siyah yapar",
                    a => IsGray(a)
                        ? $"Ton Aralığı · gri {Bounds(a, "thrMin", "thrMax")}"
                        : $"Ton Aralığı · R{Bounds(a, "thrRMin", "thrRMax")} G{Bounds(a, "thrGMin", "thrGMax")} B{Bounds(a, "thrBMin", "thrBMax")}",
                    (img, a) => IsGray(a)
                        ? p.BandPassGray(img, Bounds(a, "thrMin", "thrMax"))
                        : p.BandPassRgb(img, Bounds(a, "thrRMin", "thrRMax"), Bounds(a, "thrGMin", "thrGMax"), Bounds(a, "thrBMin", "thrBMax"))),
            ])
        {
            LivePreview = true,
            HistogramRanges = [new HistogramRange(HistogramChannel.Luminance, "thrMin", "thrMax", "Alt", "Üst"), .. rgbRanges],
        };
    }

    private static ImageTool NightVisionTool(IImageProcessorService p)
    {
        const string Strength = "nvStrength", Local = "nvLocal", Denoise = "nvDenoise", Green = "nvGreen";

        static NightVisionOptions Options(OperationArguments a) =>
            new(a.GetInt(Strength), a.GetBool(Local), a.GetBool(Denoise), a.GetBool(Green));

        return new ImageTool(
            "Gece Görüşü", "Karanlıkta çekilmiş fotoğrafı aydınlat", "\uE708",
            [
                new IntRangeParameter(Strength, "Güç", 0, 100, 60, [30, 60, 80, 100], v => $"%{v}"),
                new BoolParameter(Local, "Işıklı yerleri koru", true)
                    { ToolTip = "Karanlık bölgeler, aydınlık bölgelerden daha çok açılır; lamba ve farlar patlamaz" },
                new BoolParameter(Denoise, "Kumlanmayı azalt", true)
                    { ToolTip = "Karanlık fotoğraflarda aydınlatınca ortaya çıkan noktaları temizler" },
                new BoolParameter(Green, "Gece görüş dürbünü rengi")
                    { ToolTip = "Sonucu yeşil tonlarda verir" },
            ],
            [
                new ToolAction("Uygula", "Karanlık bölgeleri renkleri bozmadan açar",
                    a => $"Gece Görüşü · %{a.GetInt(Strength)}" + (a.GetBool(Green) ? " · yeşil" : ""),
                    (img, a) => p.EnhanceNight(img, Options(a))),
            ])
        {
            LivePreview = true,
        };
    }
}
