using System.Runtime.CompilerServices;
using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Morfoloji, nesne sayma ve arka plan kartları.</summary>
public static partial class OperationCatalog
{
    private static ChoiceParameter StructuringElementChoice(string key, string label) => new(key, label,
    [
        new ChoiceOption("Kare (9 piksel)", StructuringElement.Square),
        new ChoiceOption("Artı (5 piksel)", StructuringElement.Cross),
    ]);

    private static string ElementName(StructuringElement element) =>
        element == StructuringElement.Square ? "kare" : "artı";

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
            _ => "Aşındırma Kenarı",
        };

        var (rangeParams, histogramRanges) = PerChannelBounds("mf", "Min", "Max", "alt", "üst", 0, 255, IsRange);

        return new ImageTool(
            "Aşındırma ve Yayma", "Beyaz alanları incelt, kalınlaştır, temizle (morfoloji)", "\uE80A",
            [
                new ChoiceParameter(Operation, "İşlem",
                [
                    new ChoiceOption("Aşındır", MorphologyOperation.Erosion, "Beyaz alanlar daralır"),
                    new ChoiceOption("Yay", MorphologyOperation.Dilation, "Beyaz alanlar genişler"),
                    new ChoiceOption("Açma", MorphologyOperation.Opening, "Önce aşındırır, sonra yayar: küçük beyaz noktalar silinir"),
                    new ChoiceOption("Kapama", MorphologyOperation.Closing, "Önce yayar, sonra aşındırır: küçük siyah boşluklar kapanır"),
                    new ChoiceOption("Kenar", MorphologyOperation.ErosionEdge, "Görüntüden aşındırılmış hâli çıkarılır, sınırlar kalır"),
                ]) { Columns = 3 },
                StructuringElementChoice(Element, "Şablon"),
                new ChoiceParameter(Input, "Neye uygulansın?",
                [
                    new ChoiceOption("Parlak yerlere", 0),
                    new ChoiceOption("Renk aralığına", 1),
                ]),
                new InfoParameter("mfRangeInfo", "Renk aralığı")
                {
                    Text = _ => "Rengi bu aralıkta olan yerler beyaz, diğerleri siyah yapılır; işlem bu görüntüye uygulanır.",
                    VisibleWhen = IsRange,
                },
                .. rangeParams,
            ],
            [
                new ToolAction("Uygula",
                    "Seçili işlemi uygular; etkiyi artırmak için tekrar uygulayın",
                    a =>
                    {
                        var o = Options(a);
                        return $"{OperationName(o.Operation)} · {ElementName(o.Element)}" + (o.Range is null ? "" : " · renk aralığı");
                    },
                    (img, a) => p.Morphology(img, Options(a))),
            ])
        {
            LivePreview = true,
            HistogramRanges = histogramRanges,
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
            "Arka Planı Değiştirme", "Yeşil perde gibi tek renk zemini kaldır", "\uE91B",
            [
                new ColorPickParameter(Color, "Arka plan rengi")
                {
                    ArmLabel = "Rengi Görüntüden Al",
                    Hint = "Butona basın, sonra görüntüde kaldırılacak zemine tıklayın.",
                },
                new IntRangeParameter(Tolerance, "Renk payı (büyüdükçe daha çok silinir)", 0, 150, 40, [20, 40, 60, 90, 120]) { AllowTextInput = true },
                new ImageFileParameter(File, "Yeni arka plan")
                {
                    ButtonLabel = "Yeni Arka Plan Yükle",
                    Hint = "İsteğe bağlı: yüklerseniz nesne bu görüntünün önüne yerleştirilir.",
                },
                new ChoiceParameter(Fit, "Sonuç hangi boyutta olsun?",
                [
                    new ChoiceOption("Bu görüntünün", CompositeFit.BackgroundToForeground),
                    new ChoiceOption("Arka planın", CompositeFit.ForegroundToBackground),
                ]) { VisibleWhen = HasFile },
            ],
            [
                new ToolAction("Arka Planı Kaldır", "Seçilen renge yakın yerleri saydam yapar",
                    _ => "Arka Plan Kaldırma",
                    (img, a) => p.RemoveBackground(img, Key(a)!))
                {
                    EnabledWhen = a => Key(a) is not null,
                },
                new ToolAction("Yenisiyle Birleştir",
                    "Arka planı kaldırır ve yüklenen görüntüyü arkaya koyar",
                    a => $"Arka Plan Değiştirme · {a.Get<LoadedImage>(File).FileName}",
                    (img, a) => p.ReplaceBackground(img, Key(a), a.Get<LoadedImage>(File).Image, a.Get<CompositeFit>(Fit)))
                {
                    EnabledWhen = a => HasFile(a) && Key(a) is not null,
                },
            ])
        {
            LivePreview = true,
            PreviewAction = a => HasFile(a) ? 1 : 0,
        };
    }
}
