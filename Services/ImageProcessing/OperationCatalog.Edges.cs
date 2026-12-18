using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>"Kenar" kategorisinin kartları: kenar bulma, kenar yönü, çizgi ve daire tespiti.</summary>
public static partial class OperationCatalog
{
    private const string CpSet = "cpSet";

    /// <summary>Pusula çekirdek seti; pusula ve çizgi açısı kartlarında ortaktır.</summary>
    private static ChoiceParameter CompassSetChoice() => new(CpSet, "Pusula türü",
    [
        new ChoiceOption("Kirsch", CompassSet.Kirsch),
        new ChoiceOption("Robinson", CompassSet.Robinson),
        new ChoiceOption("Sobel", CompassSet.Sobel),
        new ChoiceOption("Prewitt", CompassSet.Prewitt),
    ]) { Columns = 4, IsShared = true };

    private static ChoiceParameter EdgeColorChoice(string key) => new(key, "Kenar rengi",
    [
        new ChoiceOption("Beyaz", EdgeColor.WhiteOnBlack),
        new ChoiceOption("Sarı", EdgeColor.YellowOnBlack),
    ]) { IsAdvanced = true };

    private static BoolParameter EdgeStrengthOption(string key) => new(key, "Zayıf kenarlar soluk görünsün")
    {
        IsAdvanced = true,
        ToolTip = "Kapalıyken tüm kenarlar aynı parlaklıkta çizilir",
    };

    private static IntRangeParameter EdgeThreshold(string key, int defaultValue, string label = "Eşik (küçüldükçe daha çok kenar)") =>
        new(key, label, 0, 255, defaultValue, [20, 40, 60, 100, 150]) { AllowTextInput = true };

    private static ImageTool EdgeDetectionTool(IImageProcessorService p)
    {
        const string Method = "edMethod", Thr = "edThr", DiffThr = "edDiffThr", Sigma = "edSigma", Low = "edLow", High = "edHigh",
            Base = "edBase", Kernel = "edKernel", Color = "edColor", Strength = "edStrength";

        static EdgeMethod M(OperationArguments a) => a.Get<EdgeMethod>(Method);
        static bool IsGradient(OperationArguments a) => M(a) is EdgeMethod.Sobel or EdgeMethod.Prewitt or EdgeMethod.Roberts;
        static bool IsCanny(OperationArguments a) => M(a) == EdgeMethod.Canny;
        static bool IsBlur(OperationArguments a) => M(a) == EdgeMethod.BlurDifference;
        static bool IsDifference(OperationArguments a) => !IsGradient(a) && !IsCanny(a);

        static EdgeOptions Options(OperationArguments a) => new(
            M(a), IsDifference(a) ? a.GetInt(DiffThr) : a.GetInt(Thr), a.Get<EdgeColor>(Color), !IsCanny(a) && a.GetBool(Strength))
        {
            CannySigma = a.GetDouble(Sigma),
            CannyLow = a.GetInt(Low),
            CannyHigh = a.GetInt(High),
            BlurBase = a.Get<BlurBase>(Base),
            BlurKernel = a.GetInt(Kernel),
        };

        return new ImageTool(
            "Kenar Bulma", "Nesne sınırlarını çıkar", "\uE7F9",
            [
                new ChoiceParameter(Method, "Yöntem",
                [
                    new ChoiceOption("Sobel", EdgeMethod.Sobel),
                    new ChoiceOption("Prewitt", EdgeMethod.Prewitt),
                    new ChoiceOption("Roberts", EdgeMethod.Roberts, "Roberts Cross: 2×2'lik çapraz farklar"),
                    new ChoiceOption("Canny", EdgeMethod.Canny, "İnce ve kesintisiz kenarlar; genellikle en temiz sonuç"),
                    new ChoiceOption("Bulanık farkı", EdgeMethod.BlurDifference, "Görüntü ile bulanık hâlinin farkı"),
                    new ChoiceOption("Net farkı", EdgeMethod.SharpenDifference, "Görüntü ile netleştirilmiş hâlinin farkı"),
                    new ChoiceOption("Aşındırma farkı", EdgeMethod.ErosionDifference, "Görüntü ile aşındırılmış hâlinin farkı"),
                ]) { Columns = 3 },
                EdgeThreshold(Thr, 50) with { VisibleWhen = IsGradient },
                // Fark yöntemlerinde değerler küçüktür; eşik de düşük başlar.
                new IntRangeParameter(DiffThr, "Eşik (küçüldükçe daha çok kenar)", 0, 255, 12, [5, 10, 15, 25, 40])
                    { AllowTextInput = true, VisibleWhen = IsDifference },
                // Gauss yumuşatma kenar eğimini düşürdüğünden (σ 1.4'te basamak yüksekliğinin ~%55'i) Canny eşikleri
                // Sobel eşiğinden düşük başlar.
                EdgeThreshold(High, 50, "Güçlü kenar eşiği") with { VisibleWhen = IsCanny },
                EdgeThreshold(Low, 20, "Zayıf kenar eşiği") with { VisibleWhen = IsCanny },
                new DoubleRangeParameter(Sigma, "Ön yumuşatma", 0.5, 5.0, 1.4, 0.1, [1.0, 1.4, 2.0, 3.0])
                    { AllowTextInput = true, VisibleWhen = IsCanny, IsAdvanced = true },
                new ChoiceParameter(Base, "Bulanıklaştırma",
                [
                    new ChoiceOption("Ortalama", BlurBase.Mean),
                    new ChoiceOption("Gauss", BlurBase.Gauss),
                ], DefaultIndex: 1) { VisibleWhen = IsBlur, IsAdvanced = true },
                new ChoiceParameter(Kernel, "Filtre boyutu", KernelOptions(), DefaultIndex: 1) { VisibleWhen = IsBlur, IsAdvanced = true },
                EdgeColorChoice(Color),
                EdgeStrengthOption(Strength) with { VisibleWhen = a => !IsCanny(a) },
            ],
            [
                new ToolAction("Kenarları Bul", "Seçili yöntemle kenar görüntüsü üretir",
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

        return new ImageTool(
            "Pusula Kenar Bulma", "8 yönde kenar ara (compass)", "\uE942",
            [
                CompassSetChoice(),
                EdgeThreshold(Thr, 50),
                EdgeColorChoice(Color),
                EdgeStrengthOption(Strength),
            ],
            [
                new ToolAction("Uygula", "Her pikselde 8 yön denenir, en güçlü yön kullanılır",
                    a => $"Pusula · {EdgeKernels.CompassName(a.Get<CompassSet>(CpSet))} · eşik {a.GetInt(Thr)}",
                    (img, a) => p.CompassEdges(img, new CompassOptions(
                        a.Get<CompassSet>(CpSet), a.GetInt(Thr), a.Get<EdgeColor>(Color), a.GetBool(Strength)))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool AngleMapTool(IImageProcessorService p)
    {
        const string Source = "anSource", Set = "anSet", Thr = "anThr", Legend = "anLegend";

        static bool IsCompass(OperationArguments a) => a.Get<AngleSource>(Source) == AngleSource.Compass;

        var entries = Enumerable.Range(0, 36)
            .Select(b =>
            {
                var (r, g, bl) = EdgeKernels.AngleColor(b);
                return new LegendEntry(r, g, bl, $"{b * 10}°", $"{b * 10}° – {b * 10 + 10}°");
            })
            .ToList();

        return new ImageTool(
            "Kenar Yönü Renklendirme", "Her yöndeki kenar ayrı renkte", "\uE790",
            [
                new ChoiceParameter(Source, "Yön hesabı",
                [
                    new ChoiceOption("Sobel (hassas)", AngleSource.Sobel, "Her açı ayrı hesaplanır"),
                    new ChoiceOption("Pusula (8 yön)", AngleSource.Compass, "Yalnızca 45°'lik 8 yönden biri seçilir"),
                ]),
                // Bu kartta set yalnızca pusula seçiliyken görünür ve diğer kartlardan bağımsız seçilir (ayrı anahtar).
                CompassSetChoice() with { Key = Set, IsShared = false, VisibleWhen = IsCompass },
                EdgeThreshold(Thr, 40),
                new BoolParameter(Legend, "Renk cetvelini görüntünün altına ekle", true),
                new LegendParameter("anScale", "Hangi renk hangi yön?", entries)
                {
                    Caption = "Koyudan açığa geçiş yönü: 0° sağ, 90° yukarı, 180° sol, 270° aşağı.",
                },
            ],
            [
                new ToolAction("Renklendir", "Kenarları yönlerine göre 10 derecelik dilimlerle boyar",
                    a => $"Kenar Yönü · {(IsCompass(a) ? EdgeKernels.CompassName(a.Get<CompassSet>(Set)) : "Sobel")} · eşik {a.GetInt(Thr)}",
                    (img, a) => p.EdgeAngleMap(img, new AngleMapOptions(
                        a.Get<AngleSource>(Source), a.Get<CompassSet>(Set), a.GetInt(Thr), a.GetBool(Legend)))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool HoughLineTool(IImageProcessorService p)
    {
        const string Threshold = "hlThreshold", Sensitivity = "hlSensitivity", Count = "hlCount", Extend = "hlExtend", Result = "hlResult";

        static HoughOptions Options(OperationArguments a) =>
            new(a.GetInt(Threshold), a.GetInt(Sensitivity), a.GetInt(Count)) { ExtendLines = a.GetBool(Extend) };

        (ImageData, AnalysisResult) Run(ImageData img, OperationArguments a)
        {
            var r = p.DetectLines(img, Options(a));
            return (r.Image, new AnalysisResult(
                [new("Bulunan", r.Lines.Count.ToString(), "çizgi")],
                r.Lines.Count == 0
                    ? "Çizgi bulunamadı. Duyarlılığı artırın veya kenar eşiğini düşürün."
                    : string.Join("\n", r.Lines.Select((l, i) => $"{i + 1,3}. çizgi · açı {l.AngleDegrees:0.#}°"))));
        }

        return new ImageTool(
            "Çizgi Bulma (Hough)", "Yol, bina ve belgelerdeki düz çizgileri bul", "\uE70F",
            [
                new IntRangeParameter(Sensitivity, "Duyarlılık", 1, 100, 60, [30, 60, 80, 95], v => $"%{v}"),
                new IntRangeParameter(Count, "En fazla çizgi", 1, 100, 20, [5, 10, 20, 50]) { AllowTextInput = true },
                new IntRangeParameter(Threshold, "Kenar eşiği", 5, 255, 50, [20, 50, 80, 120]) { AllowTextInput = true, IsAdvanced = true },
                new BoolParameter(Extend, "Çizgileri görüntü boyunca uzat") { IsAdvanced = true },
                new ResultParameter(Result, "Sonuç"),
            ],
            [
                ToolAction.WithResult("Çizgileri Bul", "Aynı doğru üzerindeki kenar noktalarını sayar, en güçlü doğruları kırmızı çizer",
                    a => $"Hough Çizgi · duyarlılık %{a.GetInt(Sensitivity)}", Result, Run),
                new ToolAction("Oy Haritası", "Yatay eksen açı, dikey eksen uzaklıktır; her parlak nokta bir çizgidir",
                    _ => "Hough Oy Haritası", (img, a) => p.HoughSpace(img, a.GetInt(Threshold))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool HoughCircleTool(IImageProcessorService p)
    {
        const string Threshold = "hcThreshold", Sensitivity = "hcSensitivity", Count = "hcCount", Min = "hcMin", Max = "hcMax", Result = "hcResult";

        static HoughOptions Options(OperationArguments a) =>
            new(a.GetInt(Threshold), a.GetInt(Sensitivity), a.GetInt(Count)) { MinRadius = a.GetInt(Min), MaxRadius = a.GetInt(Max) };

        (ImageData, AnalysisResult) Run(ImageData img, OperationArguments a)
        {
            var r = p.DetectCircles(img, Options(a));
            return (r.Image, new AnalysisResult(
                [new("Bulunan", r.Circles.Count.ToString(), "daire")],
                r.Circles.Count == 0
                    ? "Daire bulunamadı. Duyarlılığı artırın veya yarıçap aralığını genişletin."
                    : string.Join("\n", r.Circles.Select((c, i) =>
                        $"{i + 1,3}. merkez ({c.CenterX:0}, {c.CenterY:0}) · yarıçap {c.Radius:0.0} px"))));
        }

        return new ImageTool(
            "Daire Bulma (Hough)", "Para, top, tekerlek gibi daireleri bul", "\uEA3A",
            [
                new IntRangeParameter(Min, "En küçük yarıçap", 5, 500, 15, [10, 20, 40, 80], v => $"{v} px") { AllowTextInput = true },
                new IntRangeParameter(Max, "En büyük yarıçap", 5, 1000, 120, [50, 100, 200, 400], v => $"{v} px") { AllowTextInput = true },
                new IntRangeParameter(Sensitivity, "Duyarlılık", 1, 100, 50, [30, 50, 80, 95], v => $"%{v}"),
                new IntRangeParameter(Count, "En fazla daire", 1, 100, 30, [5, 10, 30, 60]) { AllowTextInput = true, IsAdvanced = true },
                new IntRangeParameter(Threshold, "Kenar eşiği", 5, 255, 50, [20, 50, 80, 120]) { AllowTextInput = true, IsAdvanced = true },
                new ResultParameter(Result, "Sonuç"),
            ],
            [
                ToolAction.WithResult("Daireleri Bul", "Kenar noktalarının ortak merkezlerini bulur ve daireleri kırmızı çizer",
                    a => $"Hough Daire · {a.GetInt(Min)}–{a.GetInt(Max)} px", Result, Run),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool LineAngleTool(IImageProcessorService p)
    {
        const string Thr = "laThr", Brush = "laBrush", Mode = "laMode", Width = "laWidth";

        static string Deg(double v) => double.IsNaN(v) ? "—" : $"{v:0.0}°";

        // Eksenel fark: 179° ile 1° arasındaki fark 2°'dir.
        static double AxialDiff(double a, double b)
        {
            double d = Math.Abs(a - b) % 180;
            return Math.Min(d, 180 - d);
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
            var r = p.MeasureLineAngle(img, set, a.GetInt(Thr));
            if (double.IsNaN(r.SobelAngle) && double.IsNaN(r.CompassAngle))
            {
                return new AnalysisResult([new("Sonuç", "—", "çizgi bulunamadı")], "Kenar eşiğini düşürüp yeniden deneyin.");
            }

            var cells = new List<AnalysisCell>
            {
                new("Sobel", Deg(r.SobelAngle), "hassas"),
                new("Pusula", Deg(r.CompassAngle), "8 yön"),
            };
            string details;
            if (a.Find<CanvasPick>(Brush) is { } line)
            {
                double reference = LineAngle(line);
                cells.Add(new AnalysisCell("Çizilen", Deg(reference), "gerçek açı"));
                details = $"Sobel {Deg(AxialDiff(r.SobelAngle, reference))}, pusula {Deg(AxialDiff(r.CompassAngle, reference))} yanıldı.";
            }
            else
            {
                details = $"İki yöntem arasındaki fark {Deg(AxialDiff(r.SobelAngle, r.CompassAngle))}.";
            }
            return new AnalysisResult(cells, details + "\nAçı yataydan başlar ve saat yönünün tersine artar.");
        }

        static BrushOptions TestBrush(OperationArguments a)
        {
            int width = a.GetInt(Width);
            int edge = (int)Math.Round(100 * Math.Min(1, 2.0 / width)); // ≈ 1 px yumuşak kenar (kenar yumuşatma)
            return new BrushOptions(width, BrushShape.Circle, edge, new SolidColorFilter(255, 255, 255));
        }

        return new ImageTool(
            "Çizgi Açısı Ölçme", "Sobel ile pusulayı karşılaştır", "\uE9E9",
            [
                new BrushParameter(Brush, "1. Bir çizgi çizin")
                {
                    ArmLabel = "Çizgi Çiz",
                    Hint = "İsterseniz önce “Siyah Tuval” ile boş bir zemin açın, sonra görüntü üzerinde sürükleyin.",
                    Options = TestBrush,
                    StraightLine = a => a.GetInt(Mode) == 0,
                    HistoryName = a => $"Test Çizgisi · {(a.GetInt(Mode) == 0 ? "düz" : "serbest")}",
                },
                new AnalysisParameter("laResult", "2. Açısını ölçün")
                {
                    ButtonLabel = "Açıyı Hesapla",
                    OperationName = _ => "Çizgi Açısı",
                    Compute = Analyze,
                },
                new ChoiceParameter(Mode, "Çizim",
                [
                    new ChoiceOption("Düz çizgi", 0),
                    new ChoiceOption("Serbest", 1, "Fareyi izleyen dalgalı çizgi"),
                ]),
                new IntRangeParameter(Width, "Çizgi kalınlığı", 1, 30, 4, [2, 4, 8, 16], v => $"{v} px") { AllowTextInput = true },
                EdgeThreshold(Thr, 50, "Kenar eşiği") with { IsAdvanced = true },
                CompassSetChoice() with { IsAdvanced = true },
            ],
            [
                new ToolAction("Siyah Tuval Aç", "Mevcut görüntünün yerine 512 × 512 siyah zemin koyar (Geri Al ile dönülebilir)",
                    _ => "Siyah Tuval", (_, _) => p.CreateCanvas(512, 512, 0)),
            ]);
    }
}
