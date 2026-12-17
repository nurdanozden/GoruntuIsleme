using System.Globalization;
using System.Text;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// 3×3 perspektif dönüşüm matrisi (homografi). Bir (x, y) noktası homojen koordinatlarla eşlenir:
/// <code>
/// [X]   [h11 h12 h13] [x]
/// [Y] = [h21 h22 h23] [y]      u = X / W,  v = Y / W
/// [W]   [h31 h32 h33] [1]
/// </code>
/// </summary>
public readonly record struct Homography(
    double H11, double H12, double H13,
    double H21, double H22, double H23,
    double H31, double H32, double H33)
{
    public static Homography Identity => new(1, 0, 0, 0, 1, 0, 0, 0, 1);

    /// <summary>
    /// 4 kaynak (x_i, y_i) → 4 hedef (u_i, v_i) eşlemesinden homografiyi hesaplar (h33 = 1).
    /// Her nokta çifti iki doğrusal denklem verir:
    /// <code>
    /// h11·x + h12·y + h13 − h31·x·u − h32·y·u = u
    /// h21·x + h22·y + h23 − h31·x·v − h32·y·v = v
    /// </code>
    /// Oluşan 8 × 8 sistem Gauss eliminasyonu ile çözülür.
    /// </summary>
    /// <exception cref="InvalidOperationException">Noktalar tekil (çözümsüz) bir sistem oluşturuyorsa.</exception>
    public static Homography FromCorrespondences(IReadOnlyList<PointD> source, IReadOnlyList<PointD> target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if (source.Count != 4 || target.Count != 4)
        {
            throw new ArgumentException("Homografi için tam olarak 4 kaynak ve 4 hedef nokta gerekir.");
        }

        // Artırılmış matris [A | b], 8 satır × 9 sütun.
        var a = new double[8, 9];
        for (int i = 0; i < 4; i++)
        {
            double x = source[i].X, y = source[i].Y;
            double u = target[i].X, v = target[i].Y;
            int r = 2 * i;

            a[r, 0] = x; a[r, 1] = y; a[r, 2] = 1;
            a[r, 6] = -x * u; a[r, 7] = -y * u; a[r, 8] = u;

            a[r + 1, 3] = x; a[r + 1, 4] = y; a[r + 1, 5] = 1;
            a[r + 1, 6] = -x * v; a[r + 1, 7] = -y * v; a[r + 1, 8] = v;
        }

        double[] h = SolveGaussian(a);
        return new Homography(h[0], h[1], h[2], h[3], h[4], h[5], h[6], h[7], 1);
    }

    /// <summary>
    /// Kısmi pivotlamalı Gauss eliminasyonu: n × (n+1) artırılmış matristen x çözümünü döndürür.
    /// 1) İleri eliminasyon: her sütunda mutlak değeri en büyük satır pivot seçilir (sayısal kararlılık),
    ///    altındaki satırlardan o sütun sıfırlanır.  2) Geri yerine koyma: üst üçgen sistem aşağıdan yukarı çözülür.
    /// </summary>
    public static double[] SolveGaussian(double[,] augmented)
    {
        int n = augmented.GetLength(0);
        if (augmented.GetLength(1) != n + 1)
        {
            throw new ArgumentException("Artırılmış matris n × (n+1) boyutunda olmalıdır.", nameof(augmented));
        }

        var m = (double[,])augmented.Clone();
        double scale = 0;
        foreach (double value in m)
        {
            scale = Math.Max(scale, Math.Abs(value));
        }
        double tolerance = Math.Max(scale, 1) * 1e-12;

        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < n; row++)
            {
                if (Math.Abs(m[row, col]) > Math.Abs(m[pivot, col]))
                {
                    pivot = row;
                }
            }

            if (Math.Abs(m[pivot, col]) < tolerance)
            {
                throw new InvalidOperationException(
                    "Denklem sistemi tekil: noktalardan üçü aynı doğru üzerinde veya bazı noktalar çakışıyor olabilir.");
            }

            if (pivot != col)
            {
                for (int k = col; k <= n; k++)
                {
                    (m[col, k], m[pivot, k]) = (m[pivot, k], m[col, k]);
                }
            }

            for (int row = col + 1; row < n; row++)
            {
                double factor = m[row, col] / m[col, col];
                if (factor == 0) continue;
                for (int k = col; k <= n; k++)
                {
                    m[row, k] -= factor * m[col, k];
                }
            }
        }

        var x = new double[n];
        for (int row = n - 1; row >= 0; row--)
        {
            double sum = m[row, n];
            for (int k = row + 1; k < n; k++)
            {
                sum -= m[row, k] * x[k];
            }
            x[row] = sum / m[row, row];
        }

        return x;
    }

    /// <summary>Ters matris H⁻¹ = adj(H) / det(H). Hedef → kaynak eşlemesi için kullanılır.</summary>
    public Homography Inverse()
    {
        double c11 = H22 * H33 - H23 * H32;
        double c12 = H13 * H32 - H12 * H33;
        double c13 = H12 * H23 - H13 * H22;
        double c21 = H23 * H31 - H21 * H33;
        double c22 = H11 * H33 - H13 * H31;
        double c23 = H13 * H21 - H11 * H23;
        double c31 = H21 * H32 - H22 * H31;
        double c32 = H12 * H31 - H11 * H32;
        double c33 = H11 * H22 - H12 * H21;

        double det = H11 * c11 + H12 * c21 + H13 * c31;
        if (Math.Abs(det) < 1e-15)
        {
            throw new InvalidOperationException("Homografi matrisi tekil (determinant ≈ 0), tersi alınamıyor.");
        }

        double inv = 1.0 / det;
        return new Homography(c11 * inv, c12 * inv, c13 * inv, c21 * inv, c22 * inv, c23 * inv, c31 * inv, c32 * inv, c33 * inv);
    }

    /// <summary>
    /// Matrisi, verilen noktada W &gt; 0 olacak şekilde işaretler (H ile −H aynı dönüşümdür). Böylece
    /// "W &gt; 0" testi, ufuk çizgisinin seçilen bölgeyle aynı tarafında kalan noktaları ayırt eder.
    /// </summary>
    public Homography OrientedAt(PointD p) =>
        H31 * p.X + H32 * p.Y + H33 >= 0 ? this : new Homography(-H11, -H12, -H13, -H21, -H22, -H23, -H31, -H32, -H33);

    /// <summary>(x, y) → (u, v). Nokta ufuk çizgisinin ötesindeyse (W ≤ 0) false döner.</summary>
    public bool TryMap(double x, double y, out double u, out double v)
    {
        double w = H31 * x + H32 * y + H33;
        if (w <= 1e-12)
        {
            u = v = 0;
            return false;
        }

        double inv = 1.0 / w;
        u = (H11 * x + H12 * y + H13) * inv;
        v = (H21 * x + H22 * y + H23) * inv;
        return true;
    }

    public PointD Map(PointD p)
    {
        double w = H31 * p.X + H32 * p.Y + H33;
        return new PointD((H11 * p.X + H12 * p.Y + H13) / w, (H21 * p.X + H22 * p.Y + H23) / w);
    }

    /// <summary>Matrisin hizalı, üç satırlık metin gösterimi.</summary>
    public string ToMatrixString()
    {
        static string F(double v) => (Math.Abs(v) < 0.01 && v != 0 ? v.ToString("0.000E+0", CultureInfo.CurrentCulture)
                                                                   : v.ToString("0.0000", CultureInfo.CurrentCulture)).PadLeft(10);
        var sb = new StringBuilder();
        sb.Append("H = [").Append(F(H11)).Append(F(H12)).Append(F(H13)).AppendLine(" ]");
        sb.Append("    [").Append(F(H21)).Append(F(H22)).Append(F(H23)).AppendLine(" ]");
        sb.Append("    [").Append(F(H31)).Append(F(H32)).Append(F(H33)).Append(" ]");
        return sb.ToString();
    }

    // =====================================================================
    // Dörtgen yardımcıları
    // =====================================================================

    /// <summary>
    /// Dörtgen kendini kesmeyen, dışbükey ve yeterince büyük değilse açıklayıcı bir hata fırlatır.
    /// Noktalar saat yönünde veya tersinde sıralı olabilir (sıra: 1 → 2 → 3 → 4).
    /// </summary>
    public static void ValidateQuad(IReadOnlyList<PointD> quad, string name)
    {
        if (quad.Count != 4)
        {
            throw new ArgumentException($"{name} dörtgen için 4 nokta gerekir.");
        }

        int sign = 0;
        double area = 0;
        for (int i = 0; i < 4; i++)
        {
            PointD a = quad[i], b = quad[(i + 1) % 4], c = quad[(i + 2) % 4];
            double cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
            int s = Math.Abs(cross) < 1e-9 ? 0 : Math.Sign(cross);
            if (s == 0 || (sign != 0 && s != sign))
            {
                throw new InvalidOperationException(
                    $"{name} noktaları dışbükey bir dörtgen oluşturmuyor. Köşeleri sırayla seçin: Sol Üst → Sağ Üst → Sağ Alt → Sol Alt.");
            }
            sign = s;
            area += a.X * b.Y - b.X * a.Y;
        }

        if (Math.Abs(area) / 2 < 4)
        {
            throw new InvalidOperationException($"{name} dörtgen çok küçük.");
        }
    }

    /// <summary>
    /// 4 nokta modu için hedef dikdörtgen: genişlik = max(|12|, |43|), yükseklik = max(|14|, |23|).
    /// Köşeler (sol üst, sağ üst, sağ alt, sol alt) sırasıyla <paramref name="origin"/>'den başlar.
    /// </summary>
    public static (PointD[] Target, int Width, int Height) RectifiedTarget(IReadOnlyList<PointD> quad, PointD origin)
    {
        static double Dist(PointD a, PointD b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        int width = Math.Max(1, (int)Math.Round(Math.Max(Dist(quad[0], quad[1]), Dist(quad[3], quad[2]))));
        int height = Math.Max(1, (int)Math.Round(Math.Max(Dist(quad[0], quad[3]), Dist(quad[1], quad[2]))));
        PointD[] target =
        [
            origin,
            new(origin.X + width, origin.Y),
            new(origin.X + width, origin.Y + height),
            new(origin.X, origin.Y + height),
        ];
        return (target, width, height);
    }

    public static PointD Centroid(IReadOnlyList<PointD> points) =>
        new(points.Average(p => p.X), points.Average(p => p.Y));
}
