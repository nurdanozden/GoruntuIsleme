using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>"Mantıksal &amp; Bit Düzlemi İşlemleri" kartları.</summary>
public static partial class OperationCatalog
{
    // =====================================================================
    // Mantıksal operatörler
    // =====================================================================

    /// <summary>İkinci operandın kaynağı.</summary>
    private enum OperandSource
    {
        File,
        Circle,
        Rectangle,
    }

    private static ImageTool BitwiseTool(IImageProcessorService p)
    {
        const string Source = "bwSource", Width = "bwWidth", Height = "bwHeight", X = "bwX", Y = "bwY", Preview = "bwPreview";
        const int NotIndex = 3; // önizleme seçeneklerinin sırası aksiyon butonlarıyla aynıdır

        static OperandSource S(OperationArguments a) => a.Get<OperandSource>(Source);
        static bool IsFile(OperationArguments a) => S(a) == OperandSource.File;
        static bool IsMask(OperationArguments a) => !IsFile(a);
        static bool IsRectangle(OperationArguments a) => S(a) == OperandSource.Rectangle;

        static string SourceName(OperationArguments a) => S(a) switch
        {
            OperandSource.File => SecondName(a),
            OperandSource.Circle => $"daire maskesi %{a.GetInt(Width)}",
            _ => $"dikdörtgen maskesi %{a.GetInt(Width)} × %{a.GetInt(Height)}",
        };

        static IntRangeParameter Percent(string key, string label, int min, int value, Func<OperationArguments, bool> visibleWhen) =>
            new(key, label, min, 100, value, null, v => $"%{v}") { VisibleWhen = visibleWhen };

        var fit = SecondImageFitter(p);

        ImageData Operand(ImageData img, OperationArguments a) => IsFile(a)
            ? fit(img, a)
            : p.CreateMask(img.Width, img.Height, new MaskOptions(
                IsRectangle(a) ? MaskShape.Rectangle : MaskShape.Circle,
                a.GetInt(Width) / 100.0, a.GetInt(Height) / 100.0, a.GetInt(X) / 100.0, a.GetInt(Y) / 100.0));

        ToolAction Action(string name, string symbol, string toolTip, BitwiseOperator operation) =>
            new($"{name}  ( {symbol} )", toolTip,
                a => $"{name} · {SourceName(a)}",
                (img, a) => p.Bitwise(img, Operand(img, a), operation))
            {
                EnabledWhen = a => IsMask(a) || HasSecond(a),
            };

        return new ImageTool(
            "Mantıksal Operatörler", "AND · OR · XOR · NOT ile maskeleme", "\uE71C",
            [
                new ChoiceParameter(Source, "İkinci operand (P2)",
                [
                    new ChoiceOption("2. görsel", OperandSource.File),
                    new ChoiceOption("Daire", OperandSource.Circle),
                    new ChoiceOption("Dikdörtgen", OperandSource.Rectangle),
                ], DefaultIndex: 1),
                SecondImage with { VisibleWhen = IsFile },
                Percent(Width, "Maske genişliği (dairede çap)", 1, 60, IsMask),
                Percent(Height, "Maske yüksekliği", 1, 60, IsRectangle),
                Percent(X, "Merkez X", 0, 50, IsMask),
                Percent(Y, "Merkez Y", 0, 50, IsMask),
                new ChoiceParameter(Preview, "Önizlenen operatör",
                [
                    new ChoiceOption("AND", 0),
                    new ChoiceOption("OR", 1),
                    new ChoiceOption("XOR", 2),
                    new ChoiceOption("NOT", NotIndex),
                ]),
                new InfoParameter("bwRule", "Kural")
                {
                    Text = a => (a.GetInt(Preview), IsMask(a)) switch
                    {
                        (0, true) => "P1 & maske: beyaz (255) alan korunur, siyah (0) alan 0 olur.",
                        (0, _) => "P1 & P2: yalnızca iki görselde de 1 olan bitler kalır.",
                        (1, true) => "P1 | maske: beyaz alan 255 olur, siyah alan korunur.",
                        (1, _) => "P1 | P2: görsellerden en az birinde 1 olan bitler kalır.",
                        (2, true) => "P1 ^ maske: beyaz alan negatife döner, siyah alan korunur.",
                        (2, _) => "P1 ^ P2: aynı bitler 0, farklı bitler 1 olur; iki aynı görsel tamamen siyah verir.",
                        _ => "~P1 = 255 − P1. Tek görselle çalışır, ikinci operand kullanılmaz.",
                    },
                },
            ],
            [
                Action("AND", "&", "Mevcut görüntü & ikinci operand: maskenin dışını siyah yapar", BitwiseOperator.And),
                Action("OR", "|", "Mevcut görüntü | ikinci operand: maskenin içini beyaz yapar", BitwiseOperator.Or),
                Action("XOR", "^", "Mevcut görüntü ^ ikinci operand: iki görsel arasında farklı olan bitleri gösterir", BitwiseOperator.Xor),
                new ToolAction("NOT  ( ~ )", "Tüm bitleri ters çevirir: ~v = 255 − v (ikinci operand kullanılmaz)",
                    _ => "NOT", (img, _) => p.BitwiseNot(img)),
            ])
        {
            LivePreview = true,
            PreviewAction = a => a.GetInt(Preview),
        };
    }

    // =====================================================================
    // Bit düzlemleri
    // =====================================================================

    private enum BitPlaneMode
    {
        Filter,
        Add,
        Subtract,
    }

    private static ImageTool BitPlaneTool(IImageProcessorService p)
    {
        const string Mode = "bpMode", Color = "bpColor", Mask = "bpMask", Normalize = "bpNormalize",
            BitA = "bpA", BitB = "bpB", Scale = "bpScale";

        static BitPlaneMode M(OperationArguments a) => a.Get<BitPlaneMode>(Mode);
        static bool IsFilter(OperationArguments a) => M(a) == BitPlaneMode.Filter;
        static bool IsArithmetic(OperationArguments a) => !IsFilter(a);

        static string Formula(OperationArguments a) => M(a) == BitPlaneMode.Add
            ? $"Bit {a.GetInt(BitA)} + Bit {a.GetInt(BitB)}"
            : $"|Bit {a.GetInt(BitA)} − Bit {a.GetInt(BitB)}|";

        static string BitName(int bit) => $"Bit {bit}" + bit switch { 0 => " · LSB", 7 => " · MSB", _ => "" };

        static string FilterName(int mask)
        {
            var open = Enumerable.Range(0, 8).Where(b => (mask >> b & 1) == 1).ToList();
            var closed = Enumerable.Range(0, 8).Except(open).ToList();
            return (open.Count, closed.Count) switch
            {
                (0, _) => "tüm bitler kapalı",
                (_, 0) => "tüm bitler açık",
                (_, <= 3) => $"bit {string.Join(", ", closed)} kapalı",
                _ => $"yalnız bit {string.Join(", ", open)}",
            };
        }

        static IntRangeParameter Bit(string key, string label, int value) =>
            new(key, label, 0, 7, value, null, BitName) { VisibleWhen = IsArithmetic };

        return new ImageTool(
            "Bit Düzlemleri", "Bit aç / kapat · düzlem toplama, çıkarma", "\uE81E",
            [
                new ChoiceParameter(Mode, "İşlem",
                [
                    new ChoiceOption("Filtrele", BitPlaneMode.Filter),
                    new ChoiceOption("A + B", BitPlaneMode.Add),
                    new ChoiceOption("|A − B|", BitPlaneMode.Subtract),
                ]),
                new ChoiceParameter(Color, "Kanal",
                [
                    new ChoiceOption("RGB (her kanal)", BitDepthMode.Rgb),
                    new ChoiceOption("Gri ton", BitDepthMode.Grayscale),
                ]),
                new BitMaskParameter(Mask, "Korunacak bitler") { VisibleWhen = IsFilter },
                new BoolParameter(Normalize, "Sonucu görünür yap ([0, 255]'e ger)")
                {
                    VisibleWhen = IsFilter,
                    ToolTip = "Düşük bitlerin gerçek değeri çok küçüktür (Bit 0 → 0 veya 1) ve siyah görünür;\n" +
                        "işaretliyken sonuç 255 / maske ile çarpılır.",
                },
                Bit(BitA, "Bit A", 0),
                Bit(BitB, "Bit B", 5),
                new ChoiceParameter(Scale, "Aktif bitin değeri",
                [
                    new ChoiceOption("Görünür (255)", BitPlaneScale.Visible),
                    new ChoiceOption("Ağırlıklı (2ⁿ)", BitPlaneScale.Weighted),
                ]) { VisibleWhen = IsArithmetic },
                new InfoParameter("bpRule", "Formül")
                {
                    Text = a =>
                    {
                        if (IsFilter(a))
                        {
                            return a.GetBool(Normalize) ? "yeni = (eski & maske) × 255 / maske" : "yeni = eski & maske";
                        }

                        bool visible = a.Get<BitPlaneScale>(Scale) == BitPlaneScale.Visible;
                        string planes = visible
                            ? "Düzlem n = ((eski >> n) & 1) × 255. "
                            : "Düzlem n = ((eski >> n) & 1) × 2ⁿ. ";
                        return planes + (M(a), visible) switch
                        {
                            (BitPlaneMode.Add, true) => "A + B 255'e kırpılır: bitlerden en az biri 1 ise beyaz.",
                            (BitPlaneMode.Add, _) => "A + B, gerekirse 255'e kırpılır.",
                            (_, true) => "|A − B|: yalnızca bitler farklıysa beyaz.",
                            _ => "|A − B|: ağırlıkların mutlak farkı.",
                        };
                    },
                },
            ],
            [
                new ToolAction("Uygula", "Üstte seçili bit düzlemi işlemini mevcut görüntüye uygular",
                    a => (IsFilter(a)
                            ? $"Bit Filtresi · {FilterName(a.GetInt(Mask))}" + (a.GetBool(Normalize) ? " · gerilmiş" : "")
                            : Formula(a) + (a.Get<BitPlaneScale>(Scale) == BitPlaneScale.Weighted ? " · ağırlıklı" : "")) +
                        (a.Get<BitDepthMode>(Color) == BitDepthMode.Grayscale ? " · gri" : ""),
                    (img, a) => IsFilter(a)
                        ? p.FilterBits(img, a.GetInt(Mask), a.GetBool(Normalize), a.Get<BitDepthMode>(Color))
                        : p.CombineBitPlanes(img, a.GetInt(BitA), a.GetInt(BitB),
                            M(a) == BitPlaneMode.Add ? BitPlaneOperation.Add : BitPlaneOperation.Subtract,
                            a.Get<BitPlaneScale>(Scale), a.Get<BitDepthMode>(Color))),
            ])
        {
            LivePreview = true,
        };
    }

    // =====================================================================
    // Bit kaydırma
    // =====================================================================

    private static ImageTool BitShiftTool(IImageProcessorService p)
    {
        const string Direction = "bsDirection", Amount = "bsAmount";

        static bool IsLeft(OperationArguments a) => a.Get<ShiftDirection>(Direction) == ShiftDirection.Left;

        return new ImageTool(
            "Bit Kaydırma", "Sola (<<) parlatır, sağa (>>) karartır", "\uE8AB",
            [
                new ChoiceParameter(Direction, "Yön",
                [
                    new ChoiceOption("Sola Kaydır  <<", ShiftDirection.Left),
                    new ChoiceOption("Sağa Kaydır  >>", ShiftDirection.Right),
                ]),
                new IntRangeParameter(Amount, "Kaydırma miktarı", 1, 7, 1, null, v => $"{v} bit"),
                new InfoParameter("bsRule", "Formül")
                {
                    Text = a =>
                    {
                        int n = a.GetInt(Amount);
                        return IsLeft(a)
                            ? $"yeni = min(eski << {n}, 255), yani eski × {1 << n}.\nEski değeri {255 >> n} üzerinde olanlar 255'e kırpılır."
                            : $"yeni = eski >> {n}, yani ⌊eski / {1 << n}⌋.\nEn parlak değer {255 >> n} olur.";
                    },
                },
            ],
            [
                new ToolAction("Uygula", "R, G ve B değerlerinin bitlerini seçili yönde kaydırır (0–255 aralığında kırpılır)",
                    a => $"Bit Kaydırma · {(IsLeft(a) ? "<<" : ">>")} {a.GetInt(Amount)}",
                    (img, a) => p.ShiftBits(img, a.Get<ShiftDirection>(Direction), a.GetInt(Amount))),
            ])
        {
            LivePreview = true,
        };
    }
}
