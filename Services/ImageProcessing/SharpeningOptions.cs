using System.Globalization;
using System.Text;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Netleştirme yöntemi.</summary>
public enum SharpenMethod
{
    /// <summary>Konvolüsyon matrisi, 4 komşu: 3×3, k = 1 için [[0,−1,0],[−1,5,−1],[0,−1,0]].</summary>
    Laplacian4,

    /// <summary>Konvolüsyon matrisi, 8 komşu: 3×3, k = 1 için [[−1,−1,−1],[−1,9,−1],[−1,−1,−1]].</summary>
    Laplacian8,

    /// <summary>Orijinal + k · (Orijinal − MeanBlur).</summary>
    UnsharpMean,

    /// <summary>Orijinal + k · (Orijinal − MedianBlur).</summary>
    UnsharpMedian,

    /// <summary>Orijinal + k · (Orijinal − GaussBlur).</summary>
    UnsharpGauss,
}

/// <summary>Sonucun 0–255 dışına taşan (veya dar aralıkta kalan) değerlerinin yönetimi.</summary>
public enum RangeMode
{
    /// <summary>0'ın altı 0, 255'in üstü 255 yapılır.</summary>
    Clamp,

    /// <summary>((v − min) / (max − min)) · 255 ile tüm değerler [0, 255]'e doğrusal olarak yayılır.</summary>
    MinMaxNormalize,
}

/// <summary>Poligonun bir tarafına (iç / dış) uygulanacak işlem türü.</summary>
public enum RegionOperation
{
    None,
    Blur,
    Sharpen,
}

/// <summary>Netleştirme ayarları.</summary>
/// <param name="KernelSize">Unsharp: bulanıklaştırma çekirdeği; matris yöntemleri: matrisin boyutu.</param>
/// <param name="Amount">Netleştirme şiddeti k.</param>
public sealed record SharpeningOptions(SharpenMethod Method, int KernelSize, double Amount, RangeMode Range = RangeMode.Clamp)
{
    public string MethodName => Method switch
    {
        SharpenMethod.Laplacian4 => "Laplacian 4-komşu",
        SharpenMethod.Laplacian8 => "Laplacian 8-komşu",
        SharpenMethod.UnsharpMean => "Unsharp (Mean)",
        SharpenMethod.UnsharpMedian => "Unsharp (Median)",
        _ => "Unsharp (Gauss)",
    };

    public bool IsUnsharp => Method is SharpenMethod.UnsharpMean or SharpenMethod.UnsharpMedian or SharpenMethod.UnsharpGauss;

    public override string ToString() =>
        $"{MethodName} {KernelSize}×{KernelSize} · k {Amount.ToString("0.0#", CultureInfo.CurrentCulture)}" +
        (Range == RangeMode.MinMaxNormalize ? " · min-max" : "");
}

/// <summary>Netleştirme çekirdekleri ve kartta gösterilecek açıklamalar.</summary>
public static class SharpeningKernels
{
    /// <summary>
    /// Netleştirme matrisi K = δ + k · L. L (Laplacian), merkezde +4 (4-komşu) veya +8 (8-komşu) ağırlık ve bu
    /// toplamı komşulara eşit paylaştıran negatif ağırlıklardan oluşur; Σ K = 1 olduğundan parlaklık korunur.
    /// 3×3 ve k = 1 için klasik matrisler elde edilir. Daha büyük N'de aynı toplam ağırlık daha geniş komşuluğa
    /// yayılır (4-komşu: yatay/dikey kollar; 8-komşu: tüm pencere).
    /// </summary>
    public static double[,] SharpenMatrix(SharpenMethod method, int size, double k)
    {
        int c = size / 2;
        var m = new double[size, size];
        if (method == SharpenMethod.Laplacian4)
        {
            double arm = -4.0 * k / (2 * (size - 1));   // 2(N−1) kol hücresi toplamda −4k
            for (int i = 0; i < size; i++)
            {
                m[c, i] = arm;
                m[i, c] = arm;
            }
            m[c, c] = 1 + 4 * k;
        }
        else
        {
            double neighbor = -8.0 * k / (size * size - 1); // N²−1 komşu toplamda −8k
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                    m[j, i] = neighbor;
            m[c, c] = 1 + 8 * k;
        }
        return m;
    }

    /// <summary>Unsharp masking'de Gauss bulanıklığının σ'sı (çekirdek boyutundan: 3×3 → 0.8 … 9×9 → 1.7).</summary>
    public static double BlurSigma(int size) => 0.3 * ((size - 1) * 0.5 - 1) + 0.8;

    public static string Describe(SharpeningOptions o)
    {
        var sb = new StringBuilder();
        string k = o.Amount.ToString("0.0#", CultureInfo.CurrentCulture);
        if (o.IsUnsharp)
        {
            string blur = o.Method switch
            {
                SharpenMethod.UnsharpMean => "MeanBlur",
                SharpenMethod.UnsharpMedian => "MedianBlur",
                _ => $"GaussBlur (σ {BlurSigma(o.KernelSize).ToString("0.0", CultureInfo.CurrentCulture)})",
            };
            sb.AppendLine("g = f + k · (f − bulanık)");
            sb.AppendLine($"bulanık = {blur} {o.KernelSize}×{o.KernelSize}");
            sb.Append($"k = {k}");
        }
        else
        {
            var m = SharpenMatrix(o.Method, o.KernelSize, o.Amount);
            bool integral = m.Cast<double>().All(v => Math.Abs(v - Math.Round(v)) < 1e-9);
            sb.AppendLine($"Çekirdek (k = {k}, Σ = 1)");
            int width = integral ? 3 : 6;
            for (int j = 0; j < o.KernelSize; j++)
            {
                for (int i = 0; i < o.KernelSize; i++)
                {
                    if (i > 0) sb.Append(' ');
                    double v = m[j, i];
                    string text = integral ? Math.Round(v).ToString(CultureInfo.InvariantCulture)
                        : v == 0 ? "0" : v.ToString("0.00", CultureInfo.CurrentCulture);
                    sb.Append(text.PadLeft(width));
                }
                sb.AppendLine();
            }
        }

        sb.AppendLine();
        sb.Append(o.Range == RangeMode.Clamp
            ? "Taşma: 0–255 dışı kırpılır"
            : "Taşma: min-max normalize\nv' = (v−min)/(max−min)·255");
        return sb.ToString().TrimEnd();
    }
}

/// <summary>
/// Bir dikdörtgen bölgeye uygulanabilen yerel filtre (bulanıklaştırma veya netleştirme). Poligon ve fırça
/// araçları bu ortak türle çalışır.
/// </summary>
public abstract record LocalFilter
{
    /// <summary>Geçmişte ve durum çubuğunda görünen kısa ad.</summary>
    public abstract string Name { get; }

    /// <summary>Dikdörtgendeki filtrelenmiş pikselleri (satır satır) döndürür; komşular tüm kaynaktan okunur.</summary>
    internal abstract uint[] Apply(ImageData source, PixelRect rect);
}

public sealed record SmoothFilter(SmoothingOptions Options) : LocalFilter
{
    public override string Name => Options.ToString();

    internal override uint[] Apply(ImageData source, PixelRect rect) => ImageProcessorService.FilterRect(source, Options, rect);
}

public sealed record SharpenFilter(SharpeningOptions Options) : LocalFilter
{
    public override string Name => Options.ToString();

    internal override uint[] Apply(ImageData source, PixelRect rect) => ImageProcessorService.SharpenRect(source, Options, rect);
}
