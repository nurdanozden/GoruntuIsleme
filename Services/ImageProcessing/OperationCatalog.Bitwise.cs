using GoruntuIsleme.Models;
using GoruntuIsleme.Services.ImageProcessing.Tools;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Mantıksal işlemler ve "Bit" kategorisinin kartları.</summary>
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
        const string Operator = "bwOperator", Source = "bwSource", Width = "bwWidth", Height = "bwHeight", X = "bwX", Y = "bwY";
        const int Not = -1; // tek görüntüyle çalışır, ikinci görüntü veya maske gerekmez

        static BitwiseOperator? Op(OperationArguments a) =>
            a.GetInt(Operator) == Not ? null : (BitwiseOperator)a.GetInt(Operator);
        static bool IsBinary(OperationArguments a) => Op(a) is not null;
        static OperandSource S(OperationArguments a) => a.Get<OperandSource>(Source);
        static bool IsFile(OperationArguments a) => IsBinary(a) && S(a) == OperandSource.File;
        static bool IsMask(OperationArguments a) => IsBinary(a) && !IsFile(a);
        static bool IsRectangle(OperationArguments a) => IsBinary(a) && S(a) == OperandSource.Rectangle;

        static string SourceName(OperationArguments a) => S(a) switch
        {
            OperandSource.File => SecondName(a),
            OperandSource.Circle => "daire maske",
            _ => "dikdörtgen maske",
        };

        static IntRangeParameter Percent(string key, string label, int min, int value, Func<OperationArguments, bool> visibleWhen) =>
            new(key, label, min, 100, value, null, v => $"%{v}") { VisibleWhen = visibleWhen };

        var fit = SecondImageFitter(p);

        ImageData Operand(ImageData img, OperationArguments a) => IsFile(a)
            ? fit(img, a)
            : p.CreateMask(img.Width, img.Height, new MaskOptions(
                IsRectangle(a) ? MaskShape.Rectangle : MaskShape.Circle,
                a.GetInt(Width) / 100.0, a.GetInt(Height) / 100.0, a.GetInt(X) / 100.0, a.GetInt(Y) / 100.0));

        static ChoiceOption Option(string name, BitwiseOperator operation, string toolTip) => new(name, (int)operation, toolTip);

        return new ImageTool(
            "Mantıksal İşlemler", "Görüntüyü maskeyle kes veya birleştir", "\uF168",
            [
                new ChoiceParameter(Operator, "İşlem",
                [
                    Option("AND", BitwiseOperator.And, "Maskenin beyaz yeri kalır, dışı siyah olur"),
                    Option("OR", BitwiseOperator.Or, "Maskenin beyaz yeri beyaz olur, dışı kalır"),
                    Option("XOR", BitwiseOperator.Xor, "Maskenin beyaz yeri negatife döner; iki görüntüde farklı olan yerleri gösterir"),
                    new ChoiceOption("NOT", Not, "Görüntünün negatifi; maske gerekmez"),
                    Option("NAND", BitwiseOperator.Nand, "AND sonucunun tersi"),
                    Option("NOR", BitwiseOperator.Nor, "OR sonucunun tersi"),
                ]) { Columns = 3 },
                new ChoiceParameter(Source, "Neyle?",
                [
                    new ChoiceOption("Daire maske", OperandSource.Circle),
                    new ChoiceOption("Dikdörtgen", OperandSource.Rectangle),
                    new ChoiceOption("2. görüntü", OperandSource.File),
                ]) { VisibleWhen = IsBinary },
                SecondImage with { VisibleWhen = IsFile },
                Percent(Width, "Maske genişliği", 1, 60, IsMask),
                Percent(Height, "Maske yüksekliği", 1, 60, IsRectangle),
                Percent(X, "Maskenin yeri (soldan)", 0, 50, IsMask),
                Percent(Y, "Maskenin yeri (üstten)", 0, 50, IsMask),
            ],
            [
                new ToolAction("Uygula", "Seçili işlemi görüntüye uygular",
                    a => Op(a) is { } op ? $"{op.ToString().ToUpperInvariant()} · {SourceName(a)}" : "NOT",
                    (img, a) => Op(a) is { } op ? p.Bitwise(img, Operand(img, a), op) : p.BitwiseNot(img))
                {
                    EnabledWhen = a => !IsFile(a) || HasSecond(a),
                },
            ])
        {
            LivePreview = true,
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

    private static ImageTool BitDepthTool(IImageProcessorService p)
    {
        const string Bits = "bits", Mode = "bitsMode";

        return new ImageTool(
            "Bit Derinliği", "Daha az tonla göster", "\uE9E9",
            [
                new IntRangeParameter(Bits, "Bit sayısı", 1, 8, 4, [1, 2, 3, 4, 6, 8], v => $"{v} bit, {1 << v} ton"),
                new ChoiceParameter(Mode, "Uygulama",
                [
                    new ChoiceOption("Gri", BitDepthMode.Grayscale),
                    new ChoiceOption("Renkli", BitDepthMode.Rgb, "Her renk kanalı ayrı azaltılır"),
                ]),
            ],
            [
                new ToolAction("Uygula", "Ton sayısını düşürür",
                    a => $"Bit Derinliği · {a.GetInt(Bits)} bit" + (a.Get<BitDepthMode>(Mode) == BitDepthMode.Grayscale ? " · gri" : " · renkli"),
                    (img, a) => p.ReduceBitDepth(img, a.GetInt(Bits), a.Get<BitDepthMode>(Mode))),
            ])
        {
            LivePreview = true,
        };
    }

    private static ImageTool BitPlaneTool(IImageProcessorService p)
    {
        const string Mode = "bpMode", Color = "bpColor", Mask = "bpMask", Normalize = "bpNormalize",
            BitA = "bpA", BitB = "bpB", Scale = "bpScale";

        static BitPlaneMode M(OperationArguments a) => a.Get<BitPlaneMode>(Mode);
        static bool IsFilter(OperationArguments a) => M(a) == BitPlaneMode.Filter;
        static bool IsArithmetic(OperationArguments a) => !IsFilter(a);

        static string PlaneName(OperationArguments a) => M(a) == BitPlaneMode.Add
            ? $"Bit {a.GetInt(BitA)} + Bit {a.GetInt(BitB)}"
            : $"|Bit {a.GetInt(BitA)} − Bit {a.GetInt(BitB)}|";

        static string BitName(int bit) => $"Bit {bit}" + bit switch { 0 => " (en önemsiz)", 7 => " (en önemli)", _ => "" };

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
            "Bit Düzlemleri", "Hangi bit ne kadar bilgi taşıyor?", "\uE81E",
            [
                new ChoiceParameter(Mode, "İşlem",
                [
                    new ChoiceOption("Bit seç", BitPlaneMode.Filter, "Yalnızca işaretli bitler kalır"),
                    new ChoiceOption("İkisini topla", BitPlaneMode.Add),
                    new ChoiceOption("Farkını al", BitPlaneMode.Subtract),
                ]),
                new ChoiceParameter(Color, "Uygulama",
                [
                    new ChoiceOption("Renkli", BitDepthMode.Rgb),
                    new ChoiceOption("Gri", BitDepthMode.Grayscale),
                ]),
                new BitMaskParameter(Mask, "Kalacak bitler") { VisibleWhen = IsFilter },
                new BoolParameter(Normalize, "Sonucu belirginleştir")
                {
                    VisibleWhen = IsFilter,
                    ToolTip = "Düşük bitler tek başına siyah görünür; işaretliyken parlaklığı artırılır",
                },
                Bit(BitA, "1. bit", 0),
                Bit(BitB, "2. bit", 5),
                new ChoiceParameter(Scale, "Parlaklık",
                [
                    new ChoiceOption("Belirgin", BitPlaneScale.Visible, "Açık olan her bit beyaz gösterilir"),
                    new ChoiceOption("Gerçek değeri", BitPlaneScale.Weighted, "Her bit, sayıdaki gerçek ağırlığıyla gösterilir"),
                ]) { VisibleWhen = IsArithmetic },
            ],
            [
                new ToolAction("Uygula", "Seçili bit işlemini uygular",
                    a => (IsFilter(a)
                            ? $"Bit Filtresi · {FilterName(a.GetInt(Mask))}" + (a.GetBool(Normalize) ? " · belirgin" : "")
                            : PlaneName(a) + (a.Get<BitPlaneScale>(Scale) == BitPlaneScale.Weighted ? " · ağırlıklı" : "")) +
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
            "Bit Kaydırma", "Sola kaydırmak aydınlatır, sağa kaydırmak karartır", "\uE8AB",
            [
                new ChoiceParameter(Direction, "Yön",
                [
                    new ChoiceOption("Sola (aydınlat)", ShiftDirection.Left, "Her adımda değerler iki katına çıkar"),
                    new ChoiceOption("Sağa (karart)", ShiftDirection.Right, "Her adımda değerler yarıya iner"),
                ]),
                new IntRangeParameter(Amount, "Kaydırma miktarı", 1, 7, 1, null, v => $"{v} bit"),
            ],
            [
                new ToolAction("Uygula", "Renk değerlerinin bitlerini kaydırır",
                    a => $"Bit Kaydırma · {(IsLeft(a) ? "sola" : "sağa")} {a.GetInt(Amount)}",
                    (img, a) => p.ShiftBits(img, a.Get<ShiftDirection>(Direction), a.GetInt(Amount))),
            ])
        {
            LivePreview = true,
        };
    }
}
