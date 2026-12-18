using System.Numerics;
using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Kenar bulma ve yön analizi. Tüm yöntemler önce gri seviye düzlemi (luminans, float) üretir; 3×3 çekirdekler
/// görüntü dışına taşan komşular için en yakın kenar pikselini kullanır (clamp).
/// Açı kuralı: y ekseni yukarı kabul edilir, 0° = doğu (sağ), açı saat yönünün tersine artar.
/// </summary>
public sealed partial class ImageProcessorService
{
    private const uint OpaqueBlack = 0xFF000000;

    // =====================================================================
    // Klasik kenar bulma
    // =====================================================================

    public ImageData DetectEdges(ImageData source, EdgeOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        var gray = LumaPlane(source);

        if (options.Method == EdgeMethod.Canny)
        {
            if (!(options.CannySigma > 0))
            {
                throw new ArgumentOutOfRangeException(nameof(options), "Canny σ pozitif olmalıdır.");
            }
            var mask = CannyMask(gray, w, h, options.CannySigma, options.CannyLow, options.CannyHigh);
            return RenderMask(w, h, mask, options.Color);
        }

        float[] magnitude;
        if (options.Method == EdgeMethod.BlurDifference)
        {
            int n = options.BlurKernel;
            if (n < 3 || n > 15 || n % 2 == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(options), "Çekirdek boyutu 3–15 arası tek sayı olmalıdır.");
            }
            double[] kernel = options.BlurBase == BlurBase.Mean
                ? Enumerable.Repeat(1.0 / n, n).ToArray()
                : SmoothingKernels.Gaussian1D(n, SharpeningKernels.BlurSigma(n));
            var blurred = SeparableBlur(gray, w, h, kernel);
            magnitude = new float[gray.Length];
            Parallel.For(0, h, y =>
            {
                for (int i = y * w, end = i + w; i < end; i++)
                {
                    magnitude[i] = Math.Abs(gray[i] - blurred[i]);
                }
            });
        }
        else if (options.Method == EdgeMethod.Roberts)
        {
            magnitude = RobertsMagnitude(gray, w, h);
        }
        else if (options.Method == EdgeMethod.SharpenDifference)
        {
            magnitude = SharpenDifference(gray, w, h);
        }
        else if (options.Method == EdgeMethod.ErosionDifference)
        {
            magnitude = ErosionDifference(gray, w, h);
        }
        else
        {
            bool sobel = options.Method == EdgeMethod.Sobel;
            var (gx, gy) = Gradients(gray, w, h,
                sobel ? EdgeKernels.SobelX : EdgeKernels.PrewittX,
                sobel ? EdgeKernels.SobelY : EdgeKernels.PrewittY,
                sobel ? EdgeKernels.SobelNorm : EdgeKernels.PrewittNorm);
            magnitude = Magnitude(gx, gy, w, h);
        }

        return RenderEdges(w, h, magnitude, options.Threshold, options.Color, options.KeepStrength);
    }

    /// <summary>Roberts Cross: Gx = f(x, y) − f(x+1, y+1), Gy = f(x+1, y) − f(x, y+1); büyüklük √2'ye bölünür.</summary>
    private static float[] RobertsMagnitude(float[] gray, int w, int h)
    {
        var result = new float[gray.Length];
        Parallel.For(0, h, y =>
        {
            int row = y * w, below = Math.Min(y + 1, h - 1) * w;
            for (int x = 0; x < w; x++)
            {
                int right = Math.Min(x + 1, w - 1);
                float a = gray[row + x] - gray[below + right], b = gray[row + right] - gray[below + x];
                result[row + x] = MathF.Sqrt((a * a + b * b) / 2);
            }
        });
        return result;
    }

    /// <summary>
    /// Netleştirme çekirdeği [0 −2 0; −2 11 −2; 0 −2 0] / 3 ile elde edilen net görüntünün orijinalden mutlak farkı.
    /// </summary>
    private static float[] SharpenDifference(float[] gray, int w, int h)
    {
        var result = new float[gray.Length];
        Parallel.For(0, h, y =>
        {
            int row = y * w, above = Math.Max(y - 1, 0) * w, below = Math.Min(y + 1, h - 1) * w;
            for (int x = 0; x < w; x++)
            {
                float center = gray[row + x];
                float sum = gray[row + Math.Max(x - 1, 0)] + gray[row + Math.Min(x + 1, w - 1)] + gray[above + x] + gray[below + x];
                float sharp = Math.Clamp((11 * center - 2 * sum) / 3, 0, 255);
                result[row + x] = Math.Abs(sharp - center);
            }
        });
        return result;
    }

    private static float[] ErosionDifference(float[] gray, int w, int h)
    {
        var result = new float[gray.Length];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float min = float.MaxValue;
                for (int v = Math.Max(0, y - 1); v <= Math.Min(h - 1, y + 1); v++)
                {
                    for (int u = Math.Max(0, x - 1); u <= Math.Min(w - 1, x + 1); u++)
                    {
                        min = Math.Min(min, gray[v * w + u]);
                    }
                }
                result[y * w + x] = gray[y * w + x] - min;
            }
        });
        return result;
    }

    // =====================================================================
    // Pusula (compass)
    // =====================================================================

    public ImageData CompassEdges(ImageData source, CompassOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        var (magnitude, _) = CompassResponse(LumaPlane(source), w, h, options.Set);
        return RenderEdges(w, h, magnitude, options.Threshold, options.Color, options.KeepStrength);
    }

    // =====================================================================
    // Açıya göre renklendirme
    // =====================================================================

    public ImageData EdgeAngleMap(ImageData source, AngleMapOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        var gray = LumaPlane(source);
        var palette = new uint[36];
        for (int b = 0; b < 36; b++)
        {
            var (r, g, bl) = EdgeKernels.AngleColor(b);
            palette[b] = PixelOps.Pack(bl, g, r, 255);
        }

        var dst = new uint[w * h];
        float threshold = Math.Max(options.Threshold, 0);

        if (options.Source == AngleSource.Sobel)
        {
            var (gx, gy) = Gradients(gray, w, h, EdgeKernels.SobelX, EdgeKernels.SobelY, EdgeKernels.SobelNorm);
            Parallel.For(0, h, y =>
            {
                for (int i = y * w, end = i + w; i < end; i++)
                {
                    float m = MathF.Sqrt(gx[i] * gx[i] + gy[i] * gy[i]);
                    if (m > 0 && m >= threshold)
                    {
                        double angle = Math.Atan2(gy[i], gx[i]) * (180 / Math.PI);
                        if (angle < 0) angle += 360;
                        dst[i] = palette[Math.Min((int)(angle / 10), 35)];
                    }
                    else
                    {
                        dst[i] = OpaqueBlack;
                    }
                }
            });
        }
        else
        {
            var (magnitude, direction) = CompassResponse(gray, w, h, options.Set);
            Parallel.For(0, h, y =>
            {
                for (int i = y * w, end = i + w; i < end; i++)
                {
                    float m = magnitude[i];
                    dst[i] = m > 0 && m >= threshold ? palette[direction[i] * 45 / 10] : OpaqueBlack;
                }
            });
        }

        var result = FromUints(w, h, dst);
        return options.AppendLegend ? AppendAngleLegend(result) : result;
    }

    // =====================================================================
    // Çizgi açısı: Sobel ve pusula karşılaştırması
    // =====================================================================

    public LineAngleResult MeasureLineAngle(ImageData source, CompassSet set, int threshold)
    {
        ArgumentNullException.ThrowIfNull(source);

        int w = source.Width, h = source.Height;
        var gray = LumaPlane(source);
        float thr = Math.Max(threshold, 0);

        // Satır başına kısmi toplamlar (paralel, sonra sırayla toplanır → deterministik sonuç).
        var sobelRows = new double[h, 4]; // C, S, W, N
        var (gx, gy) = Gradients(gray, w, h, EdgeKernels.SobelX, EdgeKernels.SobelY, EdgeKernels.SobelNorm);
        Parallel.For(0, h, y =>
        {
            double c = 0, s = 0, wsum = 0;
            int count = 0;
            for (int i = y * w, end = i + w; i < end; i++)
            {
                double x2 = gx[i] * (double)gx[i], y2 = gy[i] * (double)gy[i];
                double m = Math.Sqrt(x2 + y2);
                if (m <= 0 || m < thr) continue;

                // Çizgi yönü α = φ + 90° (φ: gradyan yönü). Eksenel ortalama için 2α kullanılır:
                // m·cos 2α = −m·cos 2φ = −(Gx² − Gy²) / m,   m·sin 2α = −m·sin 2φ = −2·Gx·Gy / m
                c -= (x2 - y2) / m;
                s -= 2 * gx[i] * (double)gy[i] / m;
                wsum += m;
                count++;
            }
            sobelRows[y, 0] = c; sobelRows[y, 1] = s; sobelRows[y, 2] = wsum; sobelRows[y, 3] = count;
        });

        // Pusula: k. çekirdeğin gradyan yönü 45k°, çizgi yönü 45k° + 90°.
        var cos2 = new double[8];
        var sin2 = new double[8];
        for (int k = 0; k < 8; k++)
        {
            double a = (45 * k + 90) * 2 * Math.PI / 180;
            cos2[k] = Math.Round(Math.Cos(a), 12);
            sin2[k] = Math.Round(Math.Sin(a), 12);
        }

        var (magnitude, direction) = CompassResponse(gray, w, h, set);
        var compassRows = new double[h, 8]; // C, S, W, N, pay0, pay45, pay90, pay135
        Parallel.For(0, h, y =>
        {
            double c = 0, s = 0, wsum = 0;
            int count = 0;
            Span<double> shares = stackalloc double[4];
            for (int i = y * w, end = i + w; i < end; i++)
            {
                double m = magnitude[i];
                if (m <= 0 || m < thr) continue;
                int k = direction[i];
                c += m * cos2[k];
                s += m * sin2[k];
                wsum += m;
                count++;
                shares[(k + 2) % 4] += m; // çizgi yönü (45k + 90) mod 180 → 0°, 45°, 90°, 135°
            }
            compassRows[y, 0] = c; compassRows[y, 1] = s; compassRows[y, 2] = wsum; compassRows[y, 3] = count;
            for (int o = 0; o < 4; o++) compassRows[y, 4 + o] = shares[o];
        });

        var (sobelAngle, sobelCoherence, sobelCount) = AxialMean(sobelRows, h);
        var (compassAngle, compassCoherence, compassCount) = AxialMean(compassRows, h);

        var totals = new double[4];
        double weight = 0;
        for (int y = 0; y < h; y++)
        {
            for (int o = 0; o < 4; o++) totals[o] += compassRows[y, 4 + o];
            weight += compassRows[y, 2];
        }

        return new LineAngleResult(
            sobelAngle, sobelCoherence, sobelCount,
            compassAngle, compassCoherence, compassCount,
            totals.Select(t => weight > 0 ? t / weight : 0).ToArray());
    }

    /// <summary>Satır toplamlarından eksenel ortalama: α = ½·atan2(ΣS, ΣC) ∈ [0°, 180°), tutarlılık = |Σ| / Σm.</summary>
    private static (double Angle, double Coherence, int Count) AxialMean(double[,] rows, int h)
    {
        double c = 0, s = 0, wsum = 0;
        int count = 0;
        for (int y = 0; y < h; y++)
        {
            c += rows[y, 0];
            s += rows[y, 1];
            wsum += rows[y, 2];
            count += (int)rows[y, 3];
        }

        if (count == 0 || wsum <= 0)
        {
            return (double.NaN, 0, 0);
        }

        double angle = 0.5 * Math.Atan2(s, c) * (180 / Math.PI);
        if (angle < 0) angle += 180;
        if (angle >= 180) angle -= 180;
        return (angle, Math.Sqrt(c * c + s * s) / wsum, count);
    }

    // =====================================================================
    // İçerik tabanlı ölçekleme (seam carving)
    // =====================================================================

    public ImageData SeamCarve(ImageData source, int seams) => Carve(source, seams, markOnly: false);

    public ImageData MarkSeams(ImageData source, int seams) => Carve(source, seams, markOnly: true);

    public ImageData SeamEnergyMap(ImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        int w = source.Width, h = source.Height;
        var (gx, gy) = Gradients(LumaPlane(source), w, h, EdgeKernels.SobelX, EdgeKernels.SobelY, EdgeKernels.SobelNorm);
        var energy = Magnitude(gx, gy, w, h);
        float max = MaxOf(energy);

        var result = new ImageData(w, h, new byte[source.Pixels.Length]);
        var dst = result.Pixels;
        Parallel.For(0, h, y =>
        {
            for (int i = y * w, end = i + w; i < end; i++)
            {
                byte v = max > 0 ? (byte)Math.Min(255, MathF.Round(energy[i] / max * 255)) : (byte)0;
                int o = i * 4;
                dst[o] = v; dst[o + 1] = v; dst[o + 2] = v; dst[o + 3] = 255;
            }
        });
        return result;
    }

    /// <summary>
    /// En düşük enerjili dikey dikişleri (her satırdan bir piksel, komşu satırlarda en fazla 1 sütun kayan yol)
    /// tek tek kaldırır. Enerji: Sobel gradyan büyüklüğü √(Gx² + Gy²) / 4.
    /// Dinamik programlama: M(x, y) = E(x, y) + min(M(x−1, y−1), M(x, y−1), M(x+1, y−1)); dikiş son satırdaki en
    /// küçük M'den geriye izlenir. Bir dikiş kaldırılınca yalnızca dikişe komşu piksellerin enerjisi yeniden hesaplanır.
    /// </summary>
    private static ImageData Carve(ImageData source, int seams, bool markOnly)
    {
        ArgumentNullException.ThrowIfNull(source);
        int w = source.Width, h = source.Height;
        if (seams < 1 || seams >= w)
        {
            throw new ArgumentOutOfRangeException(nameof(seams), $"Kaldırılacak dikiş sayısı 1 ile {w - 1} arasında olmalıdır.");
        }

        var gray = LumaPlane(source);
        var (gx, gy) = Gradients(gray, w, h, EdgeKernels.SobelX, EdgeKernels.SobelY, EdgeKernels.SobelNorm);
        var energy = Magnitude(gx, gy, w, h);

        // Her satır w genişliğinde ayrılmış alanda tutulur; dikiş kaldırıldıkça satırın sağ kısmı sola kayar.
        // originX: mevcut pikselin kaynaktaki sütunu (çıktı ve dikiş işaretleme bunun üzerinden yapılır).
        var originX = new int[w * h];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++) originX[y * w + x] = x;
        });

        var cumulative = new float[w * h];
        var seam = new int[h];
        var marks = markOnly ? new byte[w * h] : null;

        for (int s = 0; s < seams; s++)
        {
            int cw = w - s;
            FindSeam(energy, cumulative, w, h, cw, seam);

            if (marks is not null)
            {
                for (int y = 0; y < h; y++) marks[y * w + originX[y * w + seam[y]]] = 1;
            }

            Parallel.For(0, h, y =>
            {
                int row = y * w, sx = seam[y], tail = cw - sx - 1;
                if (tail > 0)
                {
                    Array.Copy(energy, row + sx + 1, energy, row + sx, tail);
                    Array.Copy(originX, row + sx + 1, originX, row + sx, tail);
                }
            });

            int ncw = cw - 1;
            Parallel.For(0, h, y =>
            {
                int from = Math.Max(0, seam[y] - 2), to = Math.Min(ncw - 1, seam[y] + 1);
                for (int x = from; x <= to; x++)
                {
                    energy[y * w + x] = SeamEnergyAt(gray, originX, w, h, ncw, x, y);
                }
            });
        }

        var src = MemoryMarshal.Cast<byte, uint>(source.Pixels.AsSpan()).ToArray();
        if (marks is not null)
        {
            var marked = (uint[])src.Clone();
            uint red = PixelOps.Pack(0, 0, 255, 255);
            for (int i = 0; i < marked.Length; i++)
            {
                if (marks[i] != 0) marked[i] = red;
            }
            return FromUints(w, h, marked);
        }

        int outW = w - seams;
        var output = new uint[outW * h];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < outW; x++) output[y * outW + x] = src[y * w + originX[y * w + x]];
        });
        return FromUints(outW, h, output);
    }

    /// <summary>Kümülatif enerji tablosunu doldurur ve en düşük enerjili dikişi <paramref name="seam"/>'e yazar.</summary>
    private static void FindSeam(float[] energy, float[] m, int w, int h, int cw, int[] seam)
    {
        Array.Copy(energy, 0, m, 0, cw);
        int lanes = Vector<float>.Count;

        for (int y = 1; y < h; y++)
        {
            var prev = m.AsSpan((y - 1) * w, cw);
            var cur = m.AsSpan(y * w, cw);
            var e = energy.AsSpan(y * w, cw);

            if (cw == 1)
            {
                cur[0] = e[0] + prev[0];
                continue;
            }

            cur[0] = e[0] + Math.Min(prev[0], prev[1]);
            cur[cw - 1] = e[cw - 1] + Math.Min(prev[cw - 2], prev[cw - 1]);

            // İç sütunlar: üç üst komşunun en küçüğü (SIMD ile aynı anda birkaç sütun).
            int x = 1;
            for (; x + lanes <= cw - 1; x += lanes)
            {
                var left = new Vector<float>(prev[(x - 1)..]);
                var mid = new Vector<float>(prev[x..]);
                var right = new Vector<float>(prev[(x + 1)..]);
                (new Vector<float>(e[x..]) + Vector.Min(Vector.Min(left, mid), right)).CopyTo(cur[x..]);
            }
            for (; x < cw - 1; x++)
            {
                cur[x] = e[x] + Math.Min(Math.Min(prev[x - 1], prev[x]), prev[x + 1]);
            }
        }

        // Son satırdaki en küçük değerden yukarı doğru izle (eşitlikte ortadaki, sonra soldaki tercih edilir).
        var last = m.AsSpan((h - 1) * w, cw);
        int best = 0;
        for (int x = 1; x < cw; x++)
        {
            if (last[x] < last[best]) best = x;
        }
        seam[h - 1] = best;

        for (int y = h - 1; y > 0; y--)
        {
            var prev = m.AsSpan((y - 1) * w, cw);
            int x = seam[y];
            int pick = x;
            if (x > 0 && prev[x - 1] < prev[pick]) pick = x - 1;
            if (x < cw - 1 && prev[x + 1] < prev[pick]) pick = x + 1;
            seam[y - 1] = pick;
        }
    }

    /// <summary>Mevcut (daraltılmış) görüntüde (x, y) pikselinin Sobel enerjisi; gri değerler kaynaktan okunur.</summary>
    private static float SeamEnergyAt(float[] gray, int[] originX, int w, int h, int cw, int x, int y)
    {
        int r0 = Math.Max(y - 1, 0) * w, r1 = y * w, r2 = Math.Min(y + 1, h - 1) * w;
        int x0 = Math.Max(x - 1, 0), x2 = Math.Min(x + 1, cw - 1);

        float v0 = gray[r0 + originX[r0 + x0]], v1 = gray[r0 + originX[r0 + x]], v2 = gray[r0 + originX[r0 + x2]];
        float v3 = gray[r1 + originX[r1 + x0]], v5 = gray[r1 + originX[r1 + x2]];
        float v6 = gray[r2 + originX[r2 + x0]], v7 = gray[r2 + originX[r2 + x]], v8 = gray[r2 + originX[r2 + x2]];

        float gx = (-v0 + v2 - 2 * v3 + 2 * v5 - v6 + v8) / EdgeKernels.SobelNorm;
        float gy = (v0 + 2 * v1 + v2 - v6 - 2 * v7 - v8) / EdgeKernels.SobelNorm;
        return MathF.Sqrt(gx * gx + gy * gy);
    }

    // =====================================================================
    // Test tuvali
    // =====================================================================

    public ImageData CreateCanvas(int width, int height, byte gray)
    {
        if (width < 1 || height < 1 || width > MaxCanvasSide || height > MaxCanvasSide)
        {
            throw new ArgumentOutOfRangeException(nameof(width), $"Tuval boyutu 1–{MaxCanvasSide} px olmalıdır.");
        }

        var pixels = new uint[width * height];
        Array.Fill(pixels, PixelOps.Pack(gray, gray, gray, 255));
        return FromUints(width, height, pixels);
    }

    private const int MaxCanvasSide = 8000;

    // =====================================================================
    // Ortak yardımcılar
    // =====================================================================

    /// <summary>Gri seviye (0.299 R + 0.587 G + 0.114 B) düzlemi.</summary>
    private static float[] LumaPlane(ImageData source)
    {
        int w = source.Width;
        var src = source.Pixels;
        var gray = new float[w * source.Height];
        Parallel.For(0, source.Height, y =>
        {
            for (int i = y * w, end = i + w; i < end; i++)
            {
                int o = i * 4;
                gray[i] = PixelOps.Luma(src[o + 2], src[o + 1], src[o]);
            }
        });
        return gray;
    }

    /// <summary>İki 3×3 çekirdeğin (satır satır, üst satır y−1) korelasyonu, <paramref name="norm"/>'a bölünmüş.</summary>
    private static (float[] Gx, float[] Gy) Gradients(float[] g, int w, int h, int[] kx, int[] ky, float norm)
    {
        var gx = new float[g.Length];
        var gy = new float[g.Length];
        Parallel.For(0, h, y =>
        {
            int r0 = Math.Max(y - 1, 0) * w, r1 = y * w, r2 = Math.Min(y + 1, h - 1) * w;
            for (int x = 0; x < w; x++)
            {
                int x0 = x > 0 ? x - 1 : 0, x2 = x < w - 1 ? x + 1 : w - 1;
                float v0 = g[r0 + x0], v1 = g[r0 + x], v2 = g[r0 + x2];
                float v3 = g[r1 + x0], v4 = g[r1 + x], v5 = g[r1 + x2];
                float v6 = g[r2 + x0], v7 = g[r2 + x], v8 = g[r2 + x2];

                gx[r1 + x] = (kx[0] * v0 + kx[1] * v1 + kx[2] * v2 + kx[3] * v3 + kx[4] * v4 + kx[5] * v5 +
                              kx[6] * v6 + kx[7] * v7 + kx[8] * v8) / norm;
                gy[r1 + x] = (ky[0] * v0 + ky[1] * v1 + ky[2] * v2 + ky[3] * v3 + ky[4] * v4 + ky[5] * v5 +
                              ky[6] * v6 + ky[7] * v7 + ky[8] * v8) / norm;
            }
        });
        return (gx, gy);
    }

    private static float[] Magnitude(float[] gx, float[] gy, int w, int h)
    {
        var m = new float[gx.Length];
        Parallel.For(0, h, y =>
        {
            for (int i = y * w, end = i + w; i < end; i++)
            {
                m[i] = MathF.Sqrt(gx[i] * gx[i] + gy[i] * gy[i]);
            }
        });
        return m;
    }

    /// <summary>
    /// 8 pusula çekirdeğinin tepkileri: büyüklük = max |Gk| / norm, yön = en büyük (işaretli) tepkiyi veren k
    /// (parlaklığın arttığı yön, k·45°).
    /// </summary>
    private static (float[] Magnitude, byte[] Direction) CompassResponse(float[] g, int w, int h, CompassSet set)
    {
        var kernels = EdgeKernels.Compass(set).SelectMany(k => k).Select(v => (float)v).ToArray();
        float norm = EdgeKernels.CompassNorm(set);
        var magnitude = new float[g.Length];
        var direction = new byte[g.Length];

        Parallel.For(0, h, y =>
        {
            Span<float> v = stackalloc float[9];
            Span<float> r = stackalloc float[8];
            int r0 = Math.Max(y - 1, 0) * w, r1 = y * w, r2 = Math.Min(y + 1, h - 1) * w;
            for (int x = 0; x < w; x++)
            {
                int x0 = x > 0 ? x - 1 : 0, x2 = x < w - 1 ? x + 1 : w - 1;
                v[0] = g[r0 + x0]; v[1] = g[r0 + x]; v[2] = g[r0 + x2];
                v[3] = g[r1 + x0]; v[4] = g[r1 + x]; v[5] = g[r1 + x2];
                v[6] = g[r2 + x0]; v[7] = g[r2 + x]; v[8] = g[r2 + x2];

                float best = float.NegativeInfinity, maxAbs = 0;
                int bestK = 0;
                bool tie = false;
                for (int k = 0, o = 0; k < 8; k++, o += 9)
                {
                    float s = kernels[o] * v[0] + kernels[o + 1] * v[1] + kernels[o + 2] * v[2] +
                              kernels[o + 3] * v[3] + kernels[o + 4] * v[4] + kernels[o + 5] * v[5] +
                              kernels[o + 6] * v[6] + kernels[o + 7] * v[7] + kernels[o + 8] * v[8];
                    r[k] = s;
                    if (s > best) { best = s; bestK = k; tie = false; }
                    else if (s == best) tie = true;
                    float a = Math.Abs(s);
                    if (a > maxAbs) maxAbs = a;
                }

                magnitude[r1 + x] = maxAbs / norm;
                direction[r1 + x] = (byte)(tie && maxAbs > 0 ? TieBreak(r, best, bestK) : bestK);
            }
        });
        return (magnitude, direction);
    }

    private static readonly double[] CompassCos = Enumerable.Range(0, 8).Select(k => Math.Cos(k * Math.PI / 4)).ToArray();
    private static readonly double[] CompassSin = Enumerable.Range(0, 8).Select(k => Math.Sin(k * Math.PI / 4)).ToArray();

    /// <summary>
    /// Birden fazla çekirdek aynı en büyük tepkiyi verirse (ör. Kirsch'te yatay kenarın parlak tarafında K, KD ve KB
    /// eşittir) eşit yönlerin ortasındaki yön seçilir; aksi hâlde ilk yön sonucu sistematik olarak 45° kaydırırdı.
    /// </summary>
    private static int TieBreak(ReadOnlySpan<float> responses, float best, int first)
    {
        double sx = 0, sy = 0;
        int ties = 0;
        for (int k = 0; k < 8; k++)
        {
            if (responses[k] != best) continue;
            sx += CompassCos[k];
            sy += CompassSin[k];
            ties++;
        }

        if (ties < 2 || sx * sx + sy * sy < 1e-9)
        {
            return first;
        }

        double angle = Math.Atan2(sy, sx) * 4 / Math.PI; // 45°'lik adım cinsinden
        return ((int)Math.Round(angle, MidpointRounding.AwayFromZero) % 8 + 8) % 8;
    }

    /// <summary>Ayrılabilir 1D çekirdekle (önce yatay, sonra dikey) bulanıklaştırma, kenarlar clamp.</summary>
    private static float[] SeparableBlur(float[] g, int w, int h, double[] kernel)
    {
        int r = kernel.Length / 2;
        var k = kernel.Select(v => (float)v).ToArray();
        var tmp = new float[g.Length];
        var result = new float[g.Length];

        Parallel.For(0, h, y =>
        {
            int row = y * w;
            for (int x = 0; x < w; x++)
            {
                float sum = 0;
                for (int j = -r; j <= r; j++) sum += k[j + r] * g[row + Math.Clamp(x + j, 0, w - 1)];
                tmp[row + x] = sum;
            }
        });

        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                float sum = 0;
                for (int j = -r; j <= r; j++) sum += k[j + r] * tmp[Math.Clamp(y + j, 0, h - 1) * w + x];
                result[y * w + x] = sum;
            }
        });
        return result;
    }

    /// <summary>
    /// Canny: Gauss → Sobel (büyüklük, yön) → non-maximum suppression → histerezis.
    /// Dönüş: kenar pikselleri 1, diğerleri 0.
    /// </summary>
    private static byte[] CannyMask(float[] gray, int w, int h, double sigma, int low, int high)
    {
        if (low > high) (low, high) = (high, low);

        int n = EdgeKernels.CannyKernelSize(sigma);
        var smooth = SeparableBlur(gray, w, h, SmoothingKernels.Gaussian1D(n, sigma));
        var (gx, gy) = Gradients(smooth, w, h, EdgeKernels.SobelX, EdgeKernels.SobelY, EdgeKernels.SobelNorm);
        var magnitude = Magnitude(gx, gy, w, h);

        // Non-maximum suppression: gradyan yönü 4 sektöre yuvarlanır (0°, 45°, 90°, 135°); piksel bu yöndeki iki
        // komşusundan küçükse bastırılır. y ekseni yukarı olduğundan 45° = sağ üst (x+1, y−1).
        const float Tan22 = 0.41421356f, Tan67 = 2.41421356f;
        var state = new byte[gray.Length]; // 0: yok, 1: zayıf, 2: güçlü
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                float m = magnitude[i];
                if (m <= 0 || m < low) continue;

                float ax = Math.Abs(gx[i]), ay = Math.Abs(gy[i]);
                int dx, dy;
                if (ay <= ax * Tan22) { dx = 1; dy = 0; }          // 0°: sol / sağ
                else if (ay >= ax * Tan67) { dx = 0; dy = 1; }     // 90°: üst / alt
                else if (gx[i] * gy[i] > 0) { dx = 1; dy = -1; }   // 45°: sağ üst / sol alt
                else { dx = 1; dy = 1; }                           // 135°: sağ alt / sol üst

                float n1 = MagnitudeAt(magnitude, w, h, x + dx, y + dy);
                float n2 = MagnitudeAt(magnitude, w, h, x - dx, y - dy);
                if (m >= n1 && m > n2)
                {
                    state[i] = m >= high ? (byte)2 : (byte)1;
                }
            }
        });

        // Histerezis: güçlü piksellerden başlayıp 8-komşulukla bağlı zayıf pikselleri kenara kat.
        var stack = new Stack<int>();
        for (int i = 0; i < state.Length; i++)
        {
            if (state[i] == 2) stack.Push(i);
        }
        while (stack.Count > 0)
        {
            int i = stack.Pop();
            int x = i % w, y = i / w;
            for (int dy = -1; dy <= 1; dy++)
            {
                int yy = y + dy;
                if ((uint)yy >= (uint)h) continue;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int xx = x + dx;
                    if ((uint)xx >= (uint)w) continue;
                    int j = yy * w + xx;
                    if (state[j] == 1)
                    {
                        state[j] = 2;
                        stack.Push(j);
                    }
                }
            }
        }

        var mask = new byte[state.Length];
        for (int i = 0; i < state.Length; i++) mask[i] = state[i] == 2 ? (byte)1 : (byte)0;
        return mask;
    }

    private static float MagnitudeAt(float[] m, int w, int h, int x, int y) =>
        (uint)x < (uint)w && (uint)y < (uint)h ? m[y * w + x] : 0f;

    private static uint EdgeForeground(EdgeColor color) =>
        color == EdgeColor.YellowOnBlack ? PixelOps.Pack(0, 255, 255, 255) : PixelOps.Pack(255, 255, 255, 255);

    /// <summary>
    /// Eşikleme: büyüklük ≥ eşik olan pikseller kenar rengiyle (şiddet korunursa büyüklük / en büyük oranında),
    /// diğerleri siyah boyanır.
    /// </summary>
    private static ImageData RenderEdges(int w, int h, float[] magnitude, int threshold, EdgeColor color, bool keepStrength)
    {
        float thr = Math.Max(threshold, 0);
        float max = keepStrength ? MaxOf(magnitude) : 0;
        bool yellow = color == EdgeColor.YellowOnBlack;
        uint fg = EdgeForeground(color);
        var dst = new uint[w * h];

        Parallel.For(0, h, y =>
        {
            for (int i = y * w, end = i + w; i < end; i++)
            {
                float m = magnitude[i];
                if (m <= 0 || m < thr)
                {
                    dst[i] = OpaqueBlack;
                }
                else if (keepStrength && max > 0)
                {
                    byte v = (byte)Math.Min(255, MathF.Round(m / max * 255));
                    dst[i] = PixelOps.Pack(yellow ? (byte)0 : v, v, v, 255);
                }
                else
                {
                    dst[i] = fg;
                }
            }
        });
        return FromUints(w, h, dst);
    }

    private static ImageData RenderMask(int w, int h, byte[] mask, EdgeColor color)
    {
        uint fg = EdgeForeground(color);
        var dst = new uint[w * h];
        Parallel.For(0, h, y =>
        {
            for (int i = y * w, end = i + w; i < end; i++) dst[i] = mask[i] != 0 ? fg : OpaqueBlack;
        });
        return FromUints(w, h, dst);
    }

    private static float MaxOf(float[] values)
    {
        float max = 0;
        foreach (float v in values)
        {
            if (v > max) max = v;
        }
        return max;
    }

    private static ImageData FromUints(int w, int h, uint[] pixels)
    {
        var bytes = new byte[pixels.Length * 4];
        Buffer.BlockCopy(pixels, 0, bytes, 0, bytes.Length);
        return new ImageData(w, h, bytes);
    }

    // =====================================================================
    // Açı-renk skalası şeridi (3×5 piksel yazı tipiyle, saf C#)
    // =====================================================================

    private static readonly string[] DigitGlyphs =
    [
        "###|#.#|#.#|#.#|###", ".#.|##.|.#.|.#.|###", "###|..#|###|#..|###", "###|..#|###|..#|###",
        "#.#|#.#|###|..#|..#", "###|#..|###|..#|###", "###|#..|###|#.#|###", "###|..#|..#|..#|..#",
        "###|#.#|###|#.#|###", "###|#.#|###|..#|###",
    ];

    private const string DegreeGlyph = "##.|##.|...|...|...";

    /// <summary>
    /// Görüntünün altına 36 renk bloğu (her biri 10°) ve derece etiketlerinden oluşan bir skala şeridi ekler.
    /// Etiket aralığı (10°, 30°, 90°…) görüntü genişliğine göre seçilir.
    /// </summary>
    internal static ImageData AppendAngleLegend(ImageData image)
    {
        int w = image.Width;
        int scale = Math.Clamp((int)Math.Round(w / 240.0), 1, 8);
        int pad = 3 * scale;
        int barHeight = Math.Max(10, 7 * scale);
        int tick = 2 * scale;
        int textHeight = 5 * scale;
        int stripHeight = pad + barHeight + tick + scale + textHeight + pad;
        int h = image.Height + stripHeight;

        var dst = new uint[w * h];
        MemoryMarshal.Cast<byte, uint>(image.Pixels.AsSpan()).CopyTo(dst);
        uint background = PixelOps.Pack(32, 32, 32, 255);
        uint white = PixelOps.Pack(235, 235, 235, 255);
        dst.AsSpan(w * image.Height).Fill(background);

        int Edge(int bin) => (int)Math.Round(bin * w / 36.0);
        int barTop = image.Height + pad;

        for (int b = 0; b < 36; b++)
        {
            var (r, g, bl) = EdgeKernels.AngleColor(b);
            uint c = PixelOps.Pack(bl, g, r, 255);
            for (int y = barTop; y < barTop + barHeight; y++)
            {
                dst.AsSpan(y * w + Edge(b), Math.Max(0, Edge(b + 1) - Edge(b))).Fill(c);
            }
        }

        // Etiket aralığı: "350°" sığacak en küçük adım.
        int labelWidth = 4 * 4 * scale - scale;
        int step = new[] { 10, 20, 30, 45, 90, 180 }.FirstOrDefault(s => s / 10.0 * w / 36.0 >= labelWidth + 2 * scale, 360);
        int textTop = barTop + barHeight + tick + scale;

        for (int angle = 0; angle < 360; angle += step)
        {
            int x = (int)Math.Round(angle / 360.0 * w);
            for (int y = barTop + barHeight; y < barTop + barHeight + tick; y++)
            {
                for (int t = 0; t < scale && x + t < w; t++) dst[y * w + x + t] = white;
            }

            string text = angle.ToString(System.Globalization.CultureInfo.InvariantCulture);
            int width = (text.Length + 1) * 4 * scale - scale;
            int left = Math.Clamp(x - width / 2, 0, Math.Max(0, w - width));
            for (int c = 0; c <= text.Length; c++)
            {
                string glyph = c < text.Length ? DigitGlyphs[text[c] - '0'] : DegreeGlyph;
                DrawGlyph(dst, w, h, glyph, left + c * 4 * scale, textTop, scale, white);
            }
        }

        return FromUints(w, h, dst);
    }

    private static void DrawGlyph(uint[] dst, int w, int h, string glyph, int left, int top, int scale, uint color)
    {
        var rows = glyph.Split('|');
        for (int gy = 0; gy < rows.Length; gy++)
        {
            for (int gx = 0; gx < rows[gy].Length; gx++)
            {
                if (rows[gy][gx] != '#') continue;
                for (int sy = 0; sy < scale; sy++)
                {
                    int y = top + gy * scale + sy;
                    if ((uint)y >= (uint)h) continue;
                    for (int sx = 0; sx < scale; sx++)
                    {
                        int x = left + gx * scale + sx;
                        if ((uint)x < (uint)w) dst[y * w + x] = color;
                    }
                }
            }
        }
    }
}
