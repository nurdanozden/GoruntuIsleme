using System.Globalization;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Klasik kenar bulma yöntemi.</summary>
public enum EdgeMethod
{
    Sobel,
    Prewitt,

    /// <summary>2×2 çapraz farklar.</summary>
    Roberts,
    Canny,

    /// <summary>|Orijinal − bulanık| farkı (Mean veya Gauss).</summary>
    BlurDifference,

    /// <summary>Netleştirilmiş görüntü (4 komşulu matris: merkez 11/3, komşular −2/3) ile orijinalin farkı.</summary>
    SharpenDifference,

    /// <summary>Orijinal − aşındırılmış (3×3 komşuluk en küçüğü).</summary>
    ErosionDifference,
}

/// <summary>Kenar görüntüsünün renkleri.</summary>
public enum EdgeColor
{
    WhiteOnBlack,
    YellowOnBlack,
}

/// <summary>8 yönlü pusula (compass) çekirdek seti.</summary>
public enum CompassSet
{
    Kirsch,
    Robinson,
    Sobel,
    Prewitt,
}

/// <summary>Kenar yönünün (açının) hesaplandığı yöntem.</summary>
public enum AngleSource
{
    /// <summary>θ = atan2(Gy, Gx): sürekli açı.</summary>
    Sobel,

    /// <summary>En büyük tepkiyi veren pusula çekirdeğinin yönü: 0°, 45°, … 315°.</summary>
    Compass,
}

/// <summary>Bulanıklaştırma farkıyla kenar bulmada kullanılan bulanıklaştırma.</summary>
public enum BlurBase
{
    Mean,
    Gauss,
}

/// <summary>Klasik kenar bulma ayarları.</summary>
/// <param name="Threshold">Canny dışındaki yöntemlerin eşiği (0–255).</param>
/// <param name="KeepStrength">true: kenar pikselleri gradyan büyüklüğüyle orantılı parlaklıkta; false: ikili.</param>
public sealed record EdgeOptions(EdgeMethod Method, int Threshold, EdgeColor Color = EdgeColor.WhiteOnBlack, bool KeepStrength = false)
{
    public double CannySigma { get; init; } = 1.4;
    public int CannyLow { get; init; } = 20;
    public int CannyHigh { get; init; } = 50;
    public BlurBase BlurBase { get; init; } = BlurBase.Gauss;
    public int BlurKernel { get; init; } = 5;

    public string MethodName => Method switch
    {
        EdgeMethod.Sobel => "Sobel",
        EdgeMethod.Prewitt => "Prewitt",
        EdgeMethod.Roberts => "Roberts Cross",
        EdgeMethod.Canny => "Canny",
        EdgeMethod.SharpenDifference => "Netleştirme farkı",
        EdgeMethod.ErosionDifference => "Aşındırma farkı",
        _ => $"Bulanık farkı ({(BlurBase == BlurBase.Mean ? "Ortalama" : "Gauss")} {BlurKernel}×{BlurKernel})",
    };

    public override string ToString() => Method == EdgeMethod.Canny
        ? $"Canny · σ {CannySigma.ToString("0.0#", CultureInfo.CurrentCulture)} · eşik {CannyLow}/{CannyHigh}"
        : $"{MethodName} · eşik {Threshold}";
}

/// <summary>Pusula kenar bulma ayarları.</summary>
public sealed record CompassOptions(CompassSet Set, int Threshold, EdgeColor Color = EdgeColor.WhiteOnBlack, bool KeepStrength = false);

/// <summary>Açıya göre kenar renklendirme ayarları.</summary>
/// <param name="AppendLegend">Açı-renk skalası görüntünün altına şerit olarak eklenir.</param>
public sealed record AngleMapOptions(AngleSource Source, CompassSet Set, int Threshold, bool AppendLegend = true);

/// <summary>
/// Baskın çizginin ortalama eğim açısı (0° = yatay, saat yönünün tersine artar, [0°, 180°)).
/// Açılar kenar piksellerinin gradyan yönüne dik olan çizgi yönlerinin, gradyan büyüklüğüyle ağırlıklı
/// "eksenel" ortalamasıdır (açılar ikiyle çarpılıp ortalanır, 30° ile 210° aynı çizgi yönü sayılır).
/// </summary>
/// <param name="SobelCoherence">0–1: 1 ise tüm kenar pikselleri aynı yönü gösteriyor (düz çizgi).</param>
/// <param name="CompassShares">Pusula yön dağılımı: 0°, 45°, 90°, 135° çizgi yönlerinin ağırlık payları.</param>
public sealed record LineAngleResult(
    double SobelAngle,
    double SobelCoherence,
    int SobelPixels,
    double CompassAngle,
    double CompassCoherence,
    int CompassPixels,
    IReadOnlyList<double> CompassShares);

/// <summary>
/// Fırçanın altını düz renkle boyayan "filtre" (test çizgisi çizimi). Kenar yumuşatması fırçanın kenar ayarından gelir.
/// </summary>
public sealed record SolidColorFilter(byte R, byte G, byte B) : LocalFilter
{
    public override string Name => $"RGB({R}, {G}, {B})";

    internal override uint[] Apply(ImageData source, PixelRect rect)
    {
        var pixels = new uint[rect.Width * rect.Height];
        Array.Fill(pixels, (uint)(B | (G << 8) | (R << 16) | (255 << 24)));
        return pixels;
    }
}

/// <summary>Kenar ve pusula çekirdekleri, açı renkleri.</summary>
public static class EdgeKernels
{
    // Satır satır 3×3 çekirdekler. y ekseni YUKARI kabul edilir: Gy, yukarı doğru parlaklık artınca pozitiftir;
    // böylece θ = atan2(Gy, Gx) saat yönünün tersine (matematik yönü) artan açıyı verir.
    public static readonly int[] SobelX = [-1, 0, 1, -2, 0, 2, -1, 0, 1];
    public static readonly int[] SobelY = [1, 2, 1, 0, 0, 0, -1, -2, -1];
    public static readonly int[] PrewittX = [-1, 0, 1, -1, 0, 1, -1, 0, 1];
    public static readonly int[] PrewittY = [1, 1, 1, 0, 0, 0, -1, -1, -1];

    /// <summary>Basamak kenarında (yükseklik h) tepki ≈ h olsun diye kullanılan bölenler.</summary>
    public const float SobelNorm = 4f, PrewittNorm = 3f;

    /// <summary>Pusula yönlerinin adları (k = 0 … 7, k·45°).</summary>
    public static readonly string[] DirectionNames = ["D", "KD", "K", "KB", "B", "GB", "G", "GD"];

    // 3×3 çekirdekte dış halkanın konumları, doğudan (sağ orta) başlayıp saat yönünün tersine:
    // D, KD, K, KB, B, GB, G, GD.
    private static readonly int[] Ring = [5, 2, 1, 0, 3, 6, 7, 8];

    /// <summary>
    /// Pusula setinin 8 çekirdeği (k = 0: 0° doğu, k = 1: 45° kuzeydoğu …). Taban "doğu" çekirdeğinin dış halkası
    /// her adımda 45° (bir hücre) saat yönünün tersine döndürülür; merkez sabittir.
    /// </summary>
    public static int[][] Compass(CompassSet set)
    {
        // Taban çekirdekler: doğu yönü (sağ taraf parlakken en büyük tepki).
        int[] east = set switch
        {
            CompassSet.Kirsch => [-3, -3, 5, -3, 0, 5, -3, -3, 5],
            CompassSet.Robinson => [-1, 0, 1, -1, 0, 1, -1, 0, 1],
            CompassSet.Sobel => [-1, 0, 1, -2, 0, 2, -1, 0, 1],
            _ => [-1, 1, 1, -1, -2, 1, -1, 1, 1],
        };

        var kernels = new int[8][];
        for (int k = 0; k < 8; k++)
        {
            var m = new int[9];
            m[4] = east[4];
            for (int i = 0; i < 8; i++)
            {
                m[Ring[(i + k) % 8]] = east[Ring[i]];
            }
            kernels[k] = m;
        }
        return kernels;
    }

    /// <summary>Pusula tepkisinin bölündüğü değer (basamak kenarında tepki ≈ h).</summary>
    public static float CompassNorm(CompassSet set) => set switch
    {
        CompassSet.Kirsch => 15f,
        CompassSet.Sobel => 4f,
        _ => 3f,
    };

    public static string CompassName(CompassSet set) => set switch
    {
        CompassSet.Kirsch => "Kirsch",
        CompassSet.Robinson => "Robinson",
        CompassSet.Sobel => "Sobel compass",
        _ => "Prewitt compass",
    };

    /// <summary>Açı dilimi (10°'lik, 0–35) için HSV renk çarkından doygun renk: ton = dilim · 10°.</summary>
    public static (byte R, byte G, byte B) AngleColor(int bin) => HsvToRgb(bin * 10.0, 1, 1);

    public static (byte R, byte G, byte B) HsvToRgb(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        double c = value * saturation;
        double x = c * (1 - Math.Abs(hue / 60 % 2 - 1));
        double m = value - c;
        var (r, g, b) = (int)(hue / 60) switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return ((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    /// <summary>Canny'nin Gauss çekirdek boyutu: 2·⌈3σ⌉ + 1 (en fazla 31).</summary>
    public static int CannyKernelSize(double sigma) => Math.Min(31, 2 * (int)Math.Ceiling(3 * sigma) + 1);
}
