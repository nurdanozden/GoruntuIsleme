using System.Globalization;
using System.Text;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Uzamsal yumuşatma (bulanıklaştırma) filtresi.</summary>
public enum SmoothingFilter
{
    /// <summary>N × N komşuluğun aritmetik ortalaması.</summary>
    Mean,

    /// <summary>Komşuluk sıralanınca ortadaki değer (tuz-biber gürültüsünü temizler, kenarları korur).</summary>
    Median,

    /// <summary>2D Gauss çekirdeğiyle konvolüsyon (σ ile ayarlanır).</summary>
    Gaussian,

    /// <summary>Merkez, komşularının [min, max] aralığı dışındaysa sınıra çekilir; içindeyse değişmez.</summary>
    Conservative,

    /// <summary>Penceredeki en sık tekrar eden değer.</summary>
    Mode,

    /// <summary>Halkadan halkaya doğrusal artan ağırlıklı (basamaklı piramit) çekirdekle konvolüsyon.</summary>
    Pyramid,
}

/// <summary>Mod filtresinde frekansı sayılan değer.</summary>
public enum ModeBasis
{
    /// <summary>R, G, B kanallarının her biri için ayrı mod.</summary>
    PerChannel,

    /// <summary>Parlaklığın (luminans) modu; o parlaklıktaki merkeze en yakın pikselin rengi atanır.</summary>
    Luminance,
}

public enum BrushShape
{
    Circle,
    Square,
}

/// <summary>Yumuşatma ayarları.</summary>
/// <param name="KernelSize">Tek sayı: 3, 5, 7, 9.</param>
/// <param name="Sigma">Yalnızca Gauss: standart sapma.</param>
public sealed record SmoothingOptions(
    SmoothingFilter Filter,
    int KernelSize,
    double Sigma = 1.0,
    ModeBasis ModeBasis = ModeBasis.PerChannel)
{
    public override string ToString()
    {
        string name = Filter switch
        {
            SmoothingFilter.Mean => "Mean",
            SmoothingFilter.Median => "Median",
            SmoothingFilter.Gaussian => "Gauss",
            SmoothingFilter.Conservative => "Konservatif",
            SmoothingFilter.Mode => "Mod",
            _ => "Piramit",
        };
        string extra = Filter switch
        {
            SmoothingFilter.Gaussian => $" · σ {Sigma.ToString("0.0", CultureInfo.CurrentCulture)}",
            SmoothingFilter.Mode => ModeBasis == ModeBasis.Luminance ? " · parlaklık" : " · kanal bazında",
            _ => "",
        };
        return $"{name} {KernelSize}×{KernelSize}{extra}";
    }
}

/// <summary>Fırça (blur / sharpen) ayarları.</summary>
/// <param name="Size">Fırçanın çapı / kenar uzunluğu (görüntü pikseli).</param>
/// <param name="EdgePercent">Kenar yumuşatma: dış yarıçapın bu yüzdesi boyunca filtrelenmişten orijinale doğrusal geçiş.</param>
/// <param name="Filter">Fırçanın altındaki bölgeye uygulanacak filtre (bulanıklaştırma veya netleştirme).</param>
public sealed record BrushOptions(int Size, BrushShape Shape, int EdgePercent, LocalFilter Filter);

/// <summary>Çekirdek (maske) üreticileri; hem filtreler hem de arayüzdeki matris gösterimi kullanır.</summary>
public static class SmoothingKernels
{
    /// <summary>
    /// 2D Gauss çekirdeği: K(i, j) = exp(−((i − c)² + (j − c)²) / (2σ²)), toplamı 1 olacak şekilde normalize.
    /// </summary>
    public static double[,] Gaussian2D(int size, double sigma)
    {
        double[] g = Gaussian1D(size, sigma);
        var k = new double[size, size];
        for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
                k[j, i] = g[j] * g[i];  // exp(−(x²+y²)/2σ²) = exp(−x²/2σ²)·exp(−y²/2σ²) → ayrılabilir
        return k;
    }

    /// <summary>1D Gauss: g(i) = exp(−(i − c)² / (2σ²)) / Σ. 2D çekirdek = g · gᵀ.</summary>
    public static double[] Gaussian1D(int size, double sigma)
    {
        int c = size / 2;
        var g = new double[size];
        double sum = 0;
        for (int i = 0; i < size; i++)
        {
            g[i] = Math.Exp(-((i - c) * (i - c)) / (2 * sigma * sigma));
            sum += g[i];
        }
        for (int i = 0; i < size; i++) g[i] /= sum;
        return g;
    }

    /// <summary>
    /// Basamaklı piramit çekirdeği: 1×1, 3×3, 5×5, 7×7 … karelerin üst üste konulmasıyla oluşur; bir hücrenin
    /// ağırlığı onu örten kare sayısıdır = (yarıçap + 1) − max(|dx|, |dy|). En dış halka 1, merkez en yüksek.
    /// </summary>
    public static int[,] Pyramid(int size)
    {
        int c = size / 2;
        var k = new int[size, size];
        for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
                k[j, i] = c + 1 - Math.Max(Math.Abs(i - c), Math.Abs(j - c));
        return k;
    }

    /// <summary>Filtrenin çekirdeğini veya çalışma kuralını kartta gösterilecek metin olarak üretir.</summary>
    public static string Describe(SmoothingOptions o)
    {
        int n = o.KernelSize;
        var sb = new StringBuilder();
        switch (o.Filter)
        {
            case SmoothingFilter.Mean:
                sb.AppendLine($"Çekirdek × 1/{n * n}");
                AppendMatrix(sb, n, (_, _) => "1", 1);
                break;
            case SmoothingFilter.Pyramid:
                var p = Pyramid(n);
                int sum = p.Cast<int>().Sum();
                sb.AppendLine($"Çekirdek × 1/{sum}");
                AppendMatrix(sb, n, (j, i) => p[j, i].ToString(CultureInfo.InvariantCulture), 1);
                break;
            case SmoothingFilter.Gaussian:
                var g = Gaussian2D(n, o.Sigma);
                sb.AppendLine($"Gauss çekirdeği (σ = {o.Sigma.ToString("0.0", CultureInfo.CurrentCulture)}, Σ = 1)");
                AppendMatrix(sb, n, (j, i) => g[j, i].ToString("0.000", CultureInfo.CurrentCulture), 5);
                break;
            case SmoothingFilter.Median:
                sb.Append($"{n}×{n} = {n * n} piksel, her kanalda\nküçükten büyüğe sıralanır;\n{n * n / 2 + 1}. değer (ortanca) atanır.");
                break;
            case SmoothingFilter.Conservative:
                sb.Append($"Merkez, {n * n - 1} komşunun\n[min, max] aralığı dışındaysa\nen yakın sınıra çekilir.");
                break;
            case SmoothingFilter.Mode:
                sb.Append($"{n * n} piksel içinde en sık\ntekrar eden değer atanır;\nhepsi farklıysa merkez kalır.");
                break;
        }
        return sb.ToString().TrimEnd();
    }

    private static void AppendMatrix(StringBuilder sb, int n, Func<int, int, string> cell, int width)
    {
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(cell(j, i).PadLeft(width));
            }
            sb.AppendLine();
        }
    }
}
