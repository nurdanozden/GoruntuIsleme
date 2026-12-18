using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>"Renk" kategorisinin kartları.</summary>
public static partial class OperationCatalog
{
    private static ImageTool BasicTool(IImageProcessorService p) => new(
        "Gri Tonlama ve Negatif", "Tek tıkla temel renk dönüşümleri", "\uE790", [],
        [
            new ToolAction("Gri Tonlama", "Renkli görüntüyü gözün duyarlılığına göre gri tona çevirir",
                _ => "Gri Tonlama", (img, _) => p.ToGrayscale(img)),
            new ToolAction("Negatif", "Her rengi tersine çevirir: siyah beyaz, beyaz siyah olur",
                _ => "Negatif", (img, _) => p.Invert(img)),
        ]);

    private static ImageTool ChannelTool(IImageProcessorService p) => new(
        "Renk Kanalları", "Kırmızı, yeşil ve mavi bandı ayrı incele", "\uE81E",
        [
            new ChoiceParameter("chView", "Gösterim",
            [
                new ChoiceOption("Kendi renginde", false, "Seçilen kanal kalır, diğer ikisi sıfırlanır (R00, 0G0, 00B)"),
                new ChoiceOption("Gri tonda", true, "Seçilen kanalın değeri gri görüntü olarak gösterilir (RRR, GGG, BBB)"),
            ]),
        ],
        new[] { ("Kırmızı", ColorChannel.Red), ("Yeşil", ColorChannel.Green), ("Mavi", ColorChannel.Blue) }
            .Select(c => new ToolAction(c.Item1, $"Yalnızca {c.Item1.ToLower()} kanalı gösterir",
                a => $"{c.Item1} Kanal" + (a.GetBool("chView") ? " · gri" : ""),
                (img, a) => a.GetBool("chView") ? p.ChannelToGray(img, c.Item2) : p.IsolateChannel(img, c.Item2)))
            .ToList())
    {
        HasEqualActions = true,
    };

    private static ImageTool ChannelSwapTool(IImageProcessorService p) => new(
        "Kanal Sırası", "R, G ve B kanallarının yerini değiştir", "\uE8AB", [],
        Enum.GetValues<ChannelOrder>()
            .Select(order => new ToolAction(
                order.ToString(),
                $"Yeni kanal sırası: {string.Join(", ", order.ToString().ToCharArray())}",
                _ => $"Kanal Sırası · {order}",
                (img, _) => p.SwapChannels(img, order)))
            .ToList());

    private static ImageTool SamplingTool(IImageProcessorService p)
    {
        const string Size = "blockSize", Output = "samplingOutput", Method = "samplingMethod";

        static bool IsMosaic(OperationArguments a) => a.GetBool(Method);

        return new ImageTool(
            "Örnekleme ve Mozaik", "Görüntüyü bloklara bölerek çözünürlüğü düşür", "\uECA5",
            [
                new ChoiceParameter(Method, "Yöntem",
                [
                    new ChoiceOption("Noktasal örnekleme", false, "Her bloğun sol üst pikseli bütün bloğa yayılır"),
                    new ChoiceOption("Gri mozaik", true, "Görüntü griye çevrilir, her bloğa kendi ortalaması yazılır"),
                ]),
                new IntRangeParameter(Size, "Blok boyutu", 2, 100, 10, [2, 5, 10, 25, 50], v => $"{v} × {v} px"),
                new ChoiceParameter(Output, "Sonuç boyutu",
                [
                    new ChoiceOption("Aynı kalsın", SamplingOutput.OriginalSize),
                    new ChoiceOption("Küçülsün", SamplingOutput.Reduced),
                ]),
            ],
            [
                new ToolAction("Uygula", "Seçili yöntemle örnekler",
                    a => $"{(IsMosaic(a) ? "Gri Mozaik" : "Noktasal Örnekleme")} · {a.GetInt(Size)} px" +
                         (a.Get<SamplingOutput>(Output) == SamplingOutput.Reduced ? " · küçültülmüş" : ""),
                    (img, a) => IsMosaic(a)
                        ? p.AverageMosaic(img, a.GetInt(Size), a.Get<SamplingOutput>(Output))
                        : p.NearestSample(img, a.GetInt(Size), a.Get<SamplingOutput>(Output))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool QuantizationTool(IImageProcessorService p) => new(
        "Renk Azaltma", "Benzer renkleri birleştir (nicemleme)", "\uE771",
        [
            new IntRangeParameter("quantizeStep", "Renk adımı", 2, 128, 10, [10, 32, 50, 64, 100]),
            new InfoParameter("quantizeInfo", "Ne yapar?")
            {
                Text = a => $"Her renk değeri {a.GetInt("quantizeStep")} sayısının en yakın katına yuvarlanır. Adım büyüdükçe renk sayısı azalır.",
            },
        ],
        [
            new ToolAction("Uygula", "Renk değerlerini seçilen adımın katlarına yuvarlar",
                a => $"Renk Azaltma · adım {a.GetInt("quantizeStep")}",
                (img, a) => p.Quantize(img, a.GetInt("quantizeStep"))),
        ])
    {
        LivePreview = true,
    };

    private static ImageTool ColorizeTool(IImageProcessorService p)
    {
        const string Hints = "czHints";

        return new ImageTool(
            "Siyah-Beyaz Renklendirme", "Birkaç noktanın rengini seç, gerisi otomatik", "\uE7E6",
            [
                new ColorHintsParameter(Hints, "Renk noktaları")
                {
                    Hint = "Bir renk seçip görüntüde o rengin olması gereken yere tıklayın. 8–10 nokta genellikle yeterlidir: ten, saç, " +
                           "kıyafet, gökyüzü… Noktayı sürükleyerek taşıyın, sağ tıkla silin.",
                    Swatches =
                    [
                        ("Ten", new Rgb(224, 172, 138)),
                        ("Dudak", new Rgb(190, 90, 90)),
                        ("Kahverengi saç", new Rgb(92, 62, 42)),
                        ("Sarı saç", new Rgb(206, 170, 100)),
                        ("Gökyüzü", new Rgb(110, 165, 225)),
                        ("Deniz", new Rgb(40, 100, 150)),
                        ("Çimen", new Rgb(90, 140, 60)),
                        ("Ağaç", new Rgb(50, 95, 55)),
                        ("Toprak", new Rgb(140, 105, 75)),
                        ("Tuğla", new Rgb(170, 75, 55)),
                        ("Lacivert", new Rgb(40, 55, 110)),
                        ("Nötr gri", new Rgb(128, 128, 128)),
                    ],
                },
            ],
            [
                new ToolAction("Renklendir", "Noktaların rengini, benzer ve yakın bölgelere yayar; fotoğrafın ışığı değişmez",
                    a => $"Renklendirme · {a.Get<ColorHint[]>(Hints).Length} nokta",
                    (img, a) => p.Colorize(img, a.Get<ColorHint[]>(Hints))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool SyntheticTool(IImageProcessorService p)
    {
        const string Kind = "syKind", Size = "sySize", Maximum = "syMax", Radius = "syRadius";

        static bool IsDisk(OperationArguments a) => a.GetInt(Kind) == 1;

        return new ImageTool(
            "Matristen Görüntü Oluştur", "Siyah-beyaz geçiş veya daire üret", "\uE710",
            [
                new ChoiceParameter(Kind, "Şekil",
                [
                    new ChoiceOption("Geçiş (gradyan)", 0, "Her satır soldan sağa siyahtan beyaza gider"),
                    new ChoiceOption("Beyaz daire", 1, "Siyah zeminin ortasında beyaz daire"),
                ]),
                new IntRangeParameter(Size, "Görüntü boyutu", 16, 2048, 512, [128, 256, 512, 1024], v => $"{v} × {v} px") { AllowTextInput = true },
                new IntRangeParameter(Maximum, "En parlak değer", 1, 255, 255, [64, 128, 255])
                    { AllowTextInput = true, VisibleWhen = a => !IsDisk(a) },
                new IntRangeParameter(Radius, "Yarıçap", 1, 1024, 100, [50, 100, 150, 200], v => $"{v} px")
                    { AllowTextInput = true, VisibleWhen = IsDisk },
            ],
            [
                new ToolAction("Oluştur", "Mevcut görüntünün yerine üretilen görüntüyü koyar (Geri Al ile dönülebilir)",
                    a => IsDisk(a)
                        ? $"Beyaz Daire · yarıçap {a.GetInt(Radius)} px"
                        : $"Gradyan · 0–{a.GetInt(Maximum)}",
                    (_, a) => IsDisk(a)
                        ? p.CreateDisk(a.GetInt(Size), a.GetInt(Radius))
                        : p.CreateGradient(a.GetInt(Size), a.GetInt(Maximum))),
            ])
        {
            WorksWithoutImage = true,
        };
    }
}
