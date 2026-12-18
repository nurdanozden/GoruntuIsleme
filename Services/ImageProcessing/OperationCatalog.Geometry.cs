using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>"Geometri" kategorisinin kartları.</summary>
public static partial class OperationCatalog
{
    private static ImageTool TranslationTool(IImageProcessorService p)
    {
        const string Dx = "trDx", Dy = "trDy";

        return new ImageTool(
            "Taşıma", "Görüntüyü fareyle veya sayıyla kaydır", "\uE7C2",
            [
                new CanvasPickParameter("trPick", "Fareyle taşı", CanvasPickMode.Vector)
                {
                    ArmLabel = "Fareyle Taşı",
                    Hint = "Görüntüyü sürükleyin ya da önce başlangıç, sonra hedef noktaya tıklayın.",
                    WriteBack = pick => new Dictionary<string, object>
                    {
                        [Dx] = (int)Math.Round(pick.End.X - pick.Start.X),
                        [Dy] = (int)Math.Round(pick.End.Y - pick.Start.Y),
                    },
                },
                new IntRangeParameter(Dx, "Yatay (+ sağa)", -2000, 2000, 0, [-100, -50, 0, 50, 100], v => $"{Signed(v)} px")
                    { AllowTextInput = true },
                new IntRangeParameter(Dy, "Dikey (+ aşağıya)", -2000, 2000, 0, [-100, -50, 0, 50, 100], v => $"{Signed(v)} px")
                    { AllowTextInput = true },
            ],
            [
                new ToolAction("Taşı", "Görüntüyü kaydırır; boyut değişmez, açılan yer boş kalır",
                    a => $"Taşıma · yatay {Signed(a.GetInt(Dx))}, dikey {Signed(a.GetInt(Dy))}",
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
            "Aynalama", "Yatay, dikey veya çizdiğin eksene göre", "\uE7A7",
            [
                new CanvasPickParameter(Axis, "Ayna ekseni (isteğe bağlı)", CanvasPickMode.Axis)
                {
                    ArmLabel = "Eksen Çiz",
                    Hint = "Görüntü üzerinde iki noktaya tıklayın; ayna bu iki noktadan geçer.",
                },
            ],
            [
                new ToolAction("Yatay", "Sol ile sağ yer değiştirir",
                    _ => "Yatay Aynalama", (img, _) => p.FlipHorizontal(img)),
                new ToolAction("Dikey", "Üst ile alt yer değiştirir",
                    _ => "Dikey Aynalama", (img, _) => p.FlipVertical(img)),
                new ToolAction("Eksene Göre", "Çizdiğiniz eksene göre yansıtır (önce “Eksen Çiz” ile iki nokta seçin)",
                    a =>
                    {
                        var axis = a.Get<CanvasPick>(Axis);
                        return $"Eksene Göre Aynalama · ({axis.Start.X:0}, {axis.Start.Y:0}) – ({axis.End.X:0}, {axis.End.Y:0})";
                    },
                    (img, a) =>
                    {
                        var axis = a.Get<CanvasPick>(Axis);
                        return p.ReflectAcrossLine(img, axis.Start, axis.End);
                    })
                {
                    EnabledWhen = a => a.Find<CanvasPick>(Axis) is not null,
                },
            ])
        {
            HasEqualActions = true,
        };
    }

    private static ImageTool ShearTool(IImageProcessorService p)
    {
        const string ShX = "shX", ShY = "shY", Expand = "shExpand", Interp = "shInterp";

        return new ImageTool(
            "Eğme", "Görüntüyü yana veya aşağı yatır", "\uE809",
            [
                new CanvasPickParameter("shPick", "Fareyle eğ", CanvasPickMode.ShearEdges)
                {
                    ArmLabel = "Kenardan Tutup Eğ",
                    Hint = "Görüntünün bir kenarını tutup sürükleyin, bırakınca uygulanır. Karşı kenar yerinde kalır.",
                    FactorWriteBack = (x, y) => new Dictionary<string, object> { [ShX] = x, [ShY] = y },
                    ResetAfterDrag = new Dictionary<string, object> { [ShX] = 0.0, [ShY] = 0.0 },
                },
                new DoubleRangeParameter(ShX, "Yatay eğme", -2.0, 2.0, 0.0, 0.01, [-0.5, -0.2, 0, 0.2, 0.5]) { AllowTextInput = true },
                new DoubleRangeParameter(ShY, "Dikey eğme", -2.0, 2.0, 0.0, 0.01, [-0.5, -0.2, 0, 0.2, 0.5]) { AllowTextInput = true },
                InterpolationChoice(Interp) with { IsAdvanced = true },
                new BoolParameter(Expand, "Taşan köşeler kesilmesin", true)
                    { IsAdvanced = true, ToolTip = "Tuval, eğilen görüntünün tamamını alacak kadar büyütülür" },
            ],
            [
                new ToolAction("Uygula", "Eğmeyi uygular; tekrar uygulayarak üst üste eğebilirsiniz",
                    a => $"Eğme · yatay {a.GetDouble(ShX):0.00}, dikey {a.GetDouble(ShY):0.00}",
                    (img, a) => p.Shear(img, a.GetDouble(ShX), a.GetDouble(ShY), a.GetBool(Expand), a.Get<Interpolation>(Interp))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool ScalingTool(IImageProcessorService p)
    {
        const string Mode = "scMode", Percent = "scPercent", Sx = "scX", Sy = "scY", Method = "scMethod";

        static bool IsPercent(OperationArguments a) => a.Get<ScaleMode>(Mode) == ScaleMode.Percent;
        static bool IsSeparate(OperationArguments a) => !IsPercent(a);

        static (double X, double Y) Factors(OperationArguments a) => IsPercent(a)
            ? (a.GetInt(Percent) / 100.0, a.GetInt(Percent) / 100.0)
            : (a.GetDouble(Sx), a.GetDouble(Sy));

        return new ImageTool(
            "Ölçekleme", "Büyüt veya küçült", "\uE740",
            [
                new CanvasPickParameter("scPick", "Fareyle boyutlandır", CanvasPickMode.ScaleHandles)
                {
                    ArmLabel = "Tutamaçlarla Boyutlandır",
                    Hint = "Köşeden sürükleyince oran korunur, kenardan sürükleyince tek yönde uzar. Bırakınca uygulanır.",
                    FactorWriteBack = (x, y) => new Dictionary<string, object> { [Mode] = ScaleMode.Separate, [Sx] = x, [Sy] = y },
                },
                new ChoiceParameter(Mode, "Oran",
                [
                    new ChoiceOption("Orantılı", ScaleMode.Percent),
                    new ChoiceOption("En ve boy ayrı", ScaleMode.Separate),
                ]),
                new IntRangeParameter(Percent, "Boyut", 10, 400, 150, [30, 50, 70, 150, 200], v => $"%{v}")
                    { AllowTextInput = true, VisibleWhen = IsPercent },
                new DoubleRangeParameter(Sx, "Genişlik katı", 0.1, 4.0, 1.5, 0.01, [0.5, 1.0, 1.5, 2.0])
                    { AllowTextInput = true, VisibleWhen = IsSeparate },
                new DoubleRangeParameter(Sy, "Yükseklik katı", 0.1, 4.0, 1.0, 0.01, [0.5, 1.0, 1.5, 2.0])
                    { AllowTextInput = true, VisibleWhen = IsSeparate },
                InterpolationChoice(Method),
            ],
            [
                new ToolAction("Ölçekle", "Görüntünün piksel boyutunu değiştirir",
                    a =>
                    {
                        var (x, y) = Factors(a);
                        string factor = Math.Abs(x - y) < 1e-9 ? $"×{x:0.00}" : $"en ×{x:0.00}, boy ×{y:0.00}";
                        return $"Ölçekleme · {factor} · {(a.Get<Interpolation>(Method) == Interpolation.Bilinear ? "yumuşak" : "en yakın komşu")}";
                    },
                    (img, a) =>
                    {
                        var (x, y) = Factors(a);
                        return p.Scale(img, x, y, a.Get<Interpolation>(Method));
                    }),
            ]);
    }

    private static ImageTool CropTool(IImageProcessorService p)
    {
        const string Rect = "cropRect", Confirm = "cropConfirm";

        return new ImageTool(
            "Kırpma", "Fareyle seçilen alanı kes", "\uE7A8",
            [
                new CanvasPickParameter(Rect, "Kırpma alanı", CanvasPickMode.Rectangle)
                {
                    IsRequired = true,
                    ArmLabel = "Alan Seç",
                    Hint = "Görüntü üzerinde sürükleyerek bir dikdörtgen çizin.",
                    ConfirmApplyKey = Confirm,
                },
                new BoolParameter(Confirm, "Alan seçilince hemen sor", true)
                    { ToolTip = "Fareyi bırakınca “kırpılsın mı?” diye sorulur; kapalıyken “Kırp” butonunu kullanın" },
            ],
            [
                new ToolAction("Kırp", "Yalnızca seçili alan kalır",
                    a =>
                    {
                        var (_, _, w, h) = a.Get<CanvasPick>(Rect).ToPixelRect();
                        return $"Kırpma · {w} × {h} px";
                    },
                    (img, a) =>
                    {
                        var (x, y, w, h) = a.Get<CanvasPick>(Rect).ToPixelRect();
                        return p.Crop(img, x, y, w, h);
                    }),
            ]);
    }

    private static ImageTool RotationTool(IImageProcessorService p)
    {
        const string Unit = "rotUnit", Angle = "rotAngle", Shift = "rotShift", Method = "rotMethod",
            Fill = "rotFill", Fit = "rotFit";

        static bool IsShift(OperationArguments a) => a.GetBool(Unit);

        static RotationOptions Options(ImageData img, OperationArguments a, int sign) => new(
            // Köşe kayması: üst kenar, görüntü yüksekliği boyunca bu kadar piksel kayacak biçimde eğilir.
            sign * (IsShift(a) ? Math.Atan2(a.GetInt(Shift), img.Height) * 180 / Math.PI : a.GetDouble(Angle)),
            null, // her zaman görüntünün ortası
            a.Get<RotationMethod>(Method),
            a.GetBool(Fit),
            a.GetBool(Fill));

        static string Describe(OperationArguments a, int sign)
        {
            double amount = sign * (IsShift(a) ? a.GetInt(Shift) : a.GetDouble(Angle));
            string method = a.Get<RotationMethod>(Method) switch
            {
                RotationMethod.ForwardMapping => a.GetBool(Fill) ? "ileri eşleme" : "ileri eşleme (boşluklu)",
                RotationMethod.InverseBilinear => "ters eşleme",
                _ => "üç adımda eğme",
            };
            return $"Döndürme · {Math.Abs(amount):0.#}{(IsShift(a) ? " px" : "°")} {(amount >= 0 ? "sola" : "sağa")} · {method}";
        }

        return new ImageTool(
            "Döndürme", "Görüntüyü açı veya köşe kaymasıyla döndür", "\uE7AD",
            [
                new ChoiceParameter(Unit, "Miktar",
                [
                    new ChoiceOption("Derece", false),
                    new ChoiceOption("Köşe kayması", true, "Köşenin kaç piksel kayacağını yazın, açı kendiliğinden bulunur"),
                ]),
                new DoubleRangeParameter(Angle, "Açı (+ sola, − sağa)", -360, 360, 30, 0.5, [-90, -45, 15, 30, 45, 90, 180], v => $"{v:0.#}°")
                    { AllowTextInput = true, VisibleWhen = a => !IsShift(a) },
                new IntRangeParameter(Shift, "Köşe kayması (+ sola, − sağa)", -1000, 1000, 50, [-100, -50, 50, 100, 200], v => $"{Signed(v)} px")
                    { AllowTextInput = true, VisibleWhen = IsShift },
                new ChoiceParameter(Method, "Yöntem",
                [
                    new ChoiceOption("İleri eşleme", RotationMethod.ForwardMapping, "Pikseller yeni yerine taşınır; arada boşluklar kalır ve doldurulur"),
                    new ChoiceOption("Ters eşleme", RotationMethod.InverseBilinear, "Her yeni piksel eski görüntüden okunur; boşluk kalmaz"),
                    new ChoiceOption("3 kez eğme", RotationMethod.ThreeShear, "Döndürme, art arda üç eğmeyle yapılır"),
                ], DefaultIndex: 1),
                new BoolParameter(Fill, "Kalan boşlukları doldur", true)
                {
                    ToolTip = "Boş pikseller komşularının ortalamasıyla doldurulur; kapatırsanız siyah kalırlar",
                    VisibleWhen = a => a.Get<RotationMethod>(Method) == RotationMethod.ForwardMapping,
                },
                new BoolParameter(Fit, "Köşeler kesilmesin", true)
                    { ToolTip = "Tuval, dönen görüntünün tamamını alacak kadar büyütülür" },
            ],
            [
                new ToolAction("Döndür", "Seçilen miktar kadar döndürür",
                    a => Describe(a, 1), (img, a) => p.Rotate(img, Options(img, a, 1))),
                new ToolAction("Ters Yöne", "Aynı miktar kadar öbür yöne döndürür",
                    a => Describe(a, -1), (img, a) => p.Rotate(img, Options(img, a, -1))),
            ]);
    }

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

        return new ImageTool(
            "Perspektif Düzeltme", "Yandan çekilmiş tabela, plaka veya belgeyi düzelt", "\uE799",
            [
                new ChoiceParameter(Mode, "Nokta sayısı",
                [
                    new ChoiceOption("4 nokta (kolay)", PerspectiveMode.FourPoint, "Nesnenin köşelerini seçin, gerisi otomatik"),
                    new ChoiceOption("8 nokta", PerspectiveMode.EightPoint, "Köşeleri ve gidecekleri yerleri siz seçin"),
                ]),
                new PointSetParameter(Points, "Köşeler", ["1", "2", "3", "4", "a", "b", "c", "d"])
                {
                    RequiredCount = a => IsFour(a) ? 4 : 8,
                    PointNames = ["sol üst", "sağ üst", "sağ alt", "sol alt", "1'in hedefi", "2'nin hedefi", "3'ün hedefi", "4'ün hedefi"],
                    ArmLabel = "Köşeleri Seç",
                    ClearLabel = "Temizle",
                    Hint = a => IsFour(a)
                        ? "Düzeltilecek nesnenin köşelerine sırayla tıklayın: sol üst, sağ üst, sağ alt, sol alt."
                        : "Önce nesnenin 4 köşesine (1–4), sonra bu köşelerin gideceği 4 yere (a–d) tıklayın.",
                    Details = (pts, a) =>
                    {
                        try
                        {
                            var (source, target, _, _) = Quads(pts, a);
                            Homography.ValidateQuad(source, "Kaynak");
                            Homography.ValidateQuad(target, "Hedef");
                            return null;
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
                new BoolParameter(Crop, "Yalnızca düzeltilen bölge kalsın", true)
                {
                    ToolTip = "Kapatırsanız görüntünün tamamı dönüştürülür",
                    VisibleWhen = IsFour,
                },
                new ChoiceParameter(Method, "Yöntem",
                [
                    new ChoiceOption("Ters eşleme", PerspectiveMethod.InverseBilinear, "Her yeni piksel eski görüntüden okunur; boşluk kalmaz"),
                    new ChoiceOption("İleri eşleme", PerspectiveMethod.ForwardMapping, "Pikseller yeni yerine taşınır; arada boşluklar kalır ve doldurulur"),
                ]) { IsAdvanced = true },
                new BoolParameter(Fill, "Kalan boşlukları doldur", true)
                {
                    IsAdvanced = true,
                    ToolTip = "Boş pikseller komşularının ortalamasıyla doldurulur; kapatırsanız siyah kalırlar",
                    VisibleWhen = a => a.Get<PerspectiveMethod>(Method) == PerspectiveMethod.ForwardMapping,
                },
            ],
            [
                new ToolAction("Perspektifi Düzelt", "Seçilen dörtgeni karşıdan çekilmiş gibi düzeltir",
                    a => $"Perspektif Düzeltme · {(IsFour(a) ? 4 : 8)} nokta · " + (a.Get<PerspectiveMethod>(Method) == PerspectiveMethod.InverseBilinear
                        ? "ters eşleme"
                        : a.GetBool(Fill) ? "ileri eşleme" : "ileri eşleme (boşluklu)"),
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
            "Akıllı Daraltma", "Nesneleri bozmadan genişliği azalt (seam carving)", "\uE73F",
            [
                new ChoiceParameter(Mode, "Miktar",
                [
                    new ChoiceOption("Yüzde", 0),
                    new ChoiceOption("Piksel", 1),
                ]),
                new IntRangeParameter(Percent, "Ne kadar daralsın?", 1, 50, 10, [5, 10, 20, 30], v => $"%{v}")
                    { AllowTextInput = true, VisibleWhen = IsPercent },
                new IntRangeParameter(Pixels, "Ne kadar daralsın?", 1, 4000, 50, [10, 50, 100, 200], v => $"{v} px")
                    { AllowTextInput = true, VisibleWhen = a => !IsPercent(a) },
            ],
            [
                new ToolAction("Daralt", "Düz alanlardan geçen ince dikey şeritleri çıkarır; nesneler korunur",
                    a => $"Akıllı Daraltma · {Amount(a)}",
                    (img, a) => p.SeamCarve(img, Seams(img, a))),
                new ToolAction("Çıkarılacak Yerleri Göster", "Silinecek şeritleri görüntü üzerinde kırmızıyla işaretler",
                    a => $"Akıllı Daraltma · {Amount(a)} işaretlendi",
                    (img, a) => p.MarkSeams(img, Seams(img, a))),
                new ToolAction("Önem Haritası", "Parlak yerler ayrıntılıdır ve korunur, karanlık yerlerden kesilir",
                    _ => "Akıllı Daraltma · önem haritası",
                    (img, _) => p.SeamEnergyMap(img)),
            ])
        {
            ActionColumns = 1,
        };
    }

    private static ChoiceParameter InterpolationChoice(string key) => new(key, "Ara pikseller",
    [
        new ChoiceOption("Yumuşak", Interpolation.Bilinear, "Çift doğrusal (bilinear): en yakın 4 pikselin ağırlıklı ortalaması"),
        new ChoiceOption("En yakın komşu", Interpolation.NearestNeighbor, "Piksel kopyalanır; büyütmede merdiven görünümü oluşur"),
    ]);
}
