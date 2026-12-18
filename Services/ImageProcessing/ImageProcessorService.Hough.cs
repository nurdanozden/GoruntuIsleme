using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

public sealed partial class ImageProcessorService
{
    private const int HoughAngles = 360;
    private const double HoughSigma = 1.4;

    public HoughLineResult DetectLines(ImageData source, HoughOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        byte[] edges = HoughEdges(source, options.Threshold);
        int rhoCount = 2 * HoughOffset(w, h) + 1, offset = HoughOffset(w, h);
        var points = EdgePoints(edges, w);
        var votes = new int[HoughAngles * rhoCount];
        Vote(votes, points, rhoCount, 1);

        double ratio = 0.6 - 0.54 * (Math.Clamp(options.Sensitivity, 1, 100) - 1) / 99;
        int minimum = Math.Max(20, (int)(Math.Min(w, h) * ratio));
        double band = Math.Max(6, Math.Min(w, h) / 40);

        var lines = new List<HoughLine>();
        var peaks = new List<(int Theta, int Rho)>();
        while (lines.Count < options.MaxCount)
        {
            var (theta, rho, count) = StrongestLine(votes, rhoCount);
            if (count < minimum) break;

            rho -= offset;
            peaks.Add((theta, rho));
            lines.Add(new HoughLine(rho, (270 - theta * 180.0 / HoughAngles) % 180, count));

            double angle = theta * Math.PI / HoughAngles, cos = Math.Cos(angle), sin = Math.Sin(angle);
            var onLine = points.Where(q => Math.Abs(q.X * cos + q.Y * sin - rho) <= band).ToList();
            points.RemoveAll(q => Math.Abs(q.X * cos + q.Y * sin - rho) <= band);
            Vote(votes, onLine, rhoCount, -1);
        }

        uint[] dst = MemoryMarshal.Cast<byte, uint>(source.Pixels.AsSpan()).ToArray();
        int half = Math.Max(1, MarkerSize(w, h).Thickness);
        foreach (var (theta, rho) in peaks)
        {
            DrawHoughLine(dst, edges, w, h, theta, rho, half, options.ExtendLines);
        }
        return new HoughLineResult(FromUints(w, h, dst), lines);
    }

    public ImageData HoughSpace(ImageData source, int threshold)
    {
        ArgumentNullException.ThrowIfNull(source);
        int w = source.Width, h = source.Height;
        int rhoCount = 2 * HoughOffset(w, h) + 1;
        var votes = new int[HoughAngles * rhoCount];
        Vote(votes, EdgePoints(HoughEdges(source, threshold), w), rhoCount, 1);

        int max = Math.Max(1, votes.Max());
        var dst = new uint[HoughAngles * rhoCount];
        Parallel.For(0, rhoCount, y =>
        {
            for (int t = 0; t < HoughAngles; t++)
            {
                byte v = (byte)Math.Round(255 * Math.Sqrt(votes[t * rhoCount + y] / (double)max));
                dst[y * HoughAngles + t] = PixelOps.Pack(v, v, v, 255);
            }
        });
        return ResizeTo(FromUints(HoughAngles, rhoCount, dst), 720, Math.Min(rhoCount, 560));
    }

    private static uint HoughColor => PixelOps.Pack(40, 40, 235, 255);

    private static byte[] HoughEdges(ImageData source, int threshold) =>
        CannyMask(LumaPlane(source), source.Width, source.Height, HoughSigma, (int)(threshold * 0.4), threshold);

    private static int HoughOffset(int w, int h) => (int)Math.Ceiling(Math.Sqrt((double)w * w + (double)h * h));

    private static List<(int X, int Y)> EdgePoints(byte[] edges, int w)
    {
        var points = new List<(int X, int Y)>();
        for (int i = 0; i < edges.Length; i++)
        {
            if (edges[i] != 0) points.Add((i % w, i / w));
        }
        return points;
    }

    private static void Vote(int[] votes, List<(int X, int Y)> points, int rhoCount, int weight) =>
        Parallel.For(0, HoughAngles, t =>
        {
            double angle = t * Math.PI / HoughAngles, cos = Math.Cos(angle), sin = Math.Sin(angle);
            int row = t * rhoCount + rhoCount / 2;
            foreach (var (x, y) in points)
            {
                votes[row + (int)Math.Round(x * cos + y * sin)] += weight;
            }
        });

    private static IEnumerable<int> StrongestFirst(int[] votes, int minimum)
    {
        var cells = new List<int>();
        for (int i = 0; i < votes.Length; i++)
        {
            if (votes[i] >= minimum) cells.Add(i);
        }
        return cells.OrderByDescending(i => votes[i]);
    }

    private static (int Theta, int Rho, int Votes) StrongestLine(int[] votes, int rhoCount)
    {
        var rows = new (int Theta, int Rho, int Votes)[HoughAngles];
        Parallel.For(0, HoughAngles, t =>
        {
            var best = (Theta: t, Rho: 1, Votes: 0);
            int row = t * rhoCount;
            for (int r = 1; r < rhoCount - 1; r++)
            {
                int sum = votes[row + r - 1] + votes[row + r] + votes[row + r + 1];
                if (sum > best.Votes) best = (t, r, sum);
            }
            rows[t] = best;
        });
        return rows.MaxBy(r => r.Votes);
    }

    private static void DrawHoughLine(uint[] dst, byte[] edges, int w, int h, int theta, int rho, int half, bool extend)
    {
        double angle = theta * Math.PI / HoughAngles, cos = Math.Cos(angle), sin = Math.Sin(angle);
        bool steep = Math.Abs(cos) > Math.Abs(sin);
        int length = steep ? h : w;
        const int MaxGap = 12, MinRun = 18;

        (int X, int Y) At(int t) => steep
            ? ((int)Math.Round((rho - t * sin) / cos), t)
            : (t, (int)Math.Round((rho - t * cos) / sin));

        bool HasEdge(int t)
        {
            var (x, y) = At(t);
            for (int py = Math.Max(0, y - 2); py <= Math.Min(h - 1, y + 2); py++)
            {
                for (int px = Math.Max(0, x - 2); px <= Math.Min(w - 1, x + 2); px++)
                {
                    if (edges[py * w + px] != 0) return true;
                }
            }
            return false;
        }

        void Draw(int from, int to)
        {
            for (int t = from; t <= to; t++)
            {
                var (x, y) = At(t);
                FillRect(dst, w, h, x - half, y - half, x + half + 1, y + half + 1, HoughColor);
            }
        }

        if (extend)
        {
            Draw(0, length - 1);
            return;
        }

        int start = -1, last = -1;
        for (int t = 0; t <= length; t++)
        {
            if (t < length && HasEdge(t))
            {
                if (start < 0) start = t;
                last = t;
            }
            else if (start >= 0 && (t == length || t - last > MaxGap))
            {
                if (last - start >= MinRun) Draw(start, last);
                start = -1;
            }
        }
    }

    public HoughCircleResult DetectCircles(ImageData source, HoughOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        int w = source.Width, h = source.Height;
        int rMin = Math.Max(3, Math.Min(options.MinRadius, options.MaxRadius));
        int rMax = Math.Clamp(Math.Max(options.MinRadius, options.MaxRadius), rMin, Math.Max(rMin, Math.Max(w, h)));

        byte[] edges = HoughEdges(source, options.Threshold);
        var smooth = SeparableBlur(LumaPlane(source), w, h,
            SmoothingKernels.Gaussian1D(EdgeKernels.CannyKernelSize(HoughSigma), HoughSigma));
        var (gx, gy) = Gradients(smooth, w, h, EdgeKernels.SobelX, EdgeKernels.SobelY, EdgeKernels.SobelNorm);

        var points = new List<EdgePoint>();
        for (int i = 0; i < edges.Length; i++)
        {
            double m = Math.Sqrt(gx[i] * gx[i] + gy[i] * gy[i]);
            if (edges[i] != 0 && m > 0) points.Add(new EdgePoint(i % w, i / w, gx[i] / m, -gy[i] / m));
        }

        var centers = new int[w * h];
        Parallel.ForEach(points, p =>
        {
            for (int sign = -1; sign <= 1; sign += 2)
            {
                for (int r = rMin; r <= rMax; r++)
                {
                    int a = (int)Math.Round(p.X + sign * r * p.Ux), b = (int)Math.Round(p.Y + sign * r * p.Uy);
                    if (a < 0 || b < 0 || a >= w || b >= h) break;
                    Interlocked.Increment(ref centers[b * w + a]);
                }
            }
        });

        var summed = new int[w * h];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                int sum = 0;
                for (int v = Math.Max(0, y - 2); v <= Math.Min(h - 1, y + 2); v++)
                    for (int u = Math.Max(0, x - 2); u <= Math.Min(w - 1, x + 2); u++)
                        sum += centers[v * w + u];
                summed[y * w + x] = sum;
            }
        });

        double coverage = 0.75 - 0.5 * (Math.Clamp(options.Sensitivity, 1, 100) - 1) / 99;
        var circles = new List<HoughCircle>();
        var tried = new List<(int X, int Y)>();
        const int MaxCandidates = 600;
        foreach (int index in StrongestFirst(summed, Math.Max(8, (int)(rMin * Math.PI * coverage))))
        {
            int cx = index % w, cy = index / w;
            if (tried.Any(t => Math.Abs(t.X - cx) <= 4 && Math.Abs(t.Y - cy) <= 4) ||
                circles.Any(c => Square(c.CenterX - cx) + Square(c.CenterY - cy) < Square(Math.Max(rMin, c.Radius * 0.6))))
            {
                continue;
            }
            tried.Add((cx, cy));
            if (tried.Count > MaxCandidates) break;

            if (FitCircle(points, cx, cy, rMin, rMax, coverage) is { } circle)
            {
                circles.Add(circle);
                if (circles.Count >= options.MaxCount) break;
            }
        }

        uint[] dst = MemoryMarshal.Cast<byte, uint>(source.Pixels.AsSpan()).ToArray();
        int half = Math.Max(1, MarkerSize(w, h).Thickness);
        foreach (var c in circles)
        {
            int steps = (int)(2 * Math.PI * c.Radius) + 1;
            for (int s = 0; s < steps; s++)
            {
                double t = s * 2 * Math.PI / steps;
                int x = (int)Math.Round(c.CenterX + c.Radius * Math.Cos(t)), y = (int)Math.Round(c.CenterY + c.Radius * Math.Sin(t));
                FillRect(dst, w, h, x - half, y - half, x + half + 1, y + half + 1, HoughColor);
            }
            int px = (int)Math.Round(c.CenterX), py = (int)Math.Round(c.CenterY);
            FillRect(dst, w, h, px - 5 * half, py - half, px + 5 * half + 1, py + half + 1, HoughColor);
            FillRect(dst, w, h, px - half, py - 5 * half, px + half + 1, py + 5 * half + 1, HoughColor);
        }
        return new HoughCircleResult(FromUints(w, h, dst), circles);
    }

    private readonly record struct EdgePoint(int X, int Y, double Ux, double Uy);

    private static HoughCircle? FitCircle(List<EdgePoint> points, int cx, int cy, int rMin, int rMax, double coverage)
    {
        const int Sectors = 72;
        var near = new List<(double Dx, double Dy, double Distance)>();
        var sectors = new bool[rMax + 3, Sectors];
        foreach (var p in points)
        {
            double dx = p.X - cx, dy = p.Y - cy, distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance < rMin - 1 || distance > rMax + 1) continue;
            if (Math.Abs(dx * p.Ux + dy * p.Uy) < 0.9 * distance) continue;
            near.Add((dx, dy, distance));
            sectors[(int)Math.Round(distance), (int)((Math.Atan2(dy, dx) + Math.PI) / (2 * Math.PI) * Sectors) % Sectors] = true;
        }

        int best = 0, radius = 0;
        for (int r = rMin; r <= rMax; r++)
        {
            int covered = 0;
            for (int s = 0; s < Sectors; s++)
            {
                if (sectors[r - 1, s] || sectors[r, s] || sectors[r + 1, s]) covered++;
            }
            if (covered >= best)
            {
                best = covered;
                radius = r;
            }
        }
        if (best < coverage * Sectors) return null;

        double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0, sz = 0, sxz = 0, syz = 0;
        int n = 0;
        foreach (var (dx, dy, distance) in near)
        {
            if (Math.Abs(distance - radius) > 2.5) continue;
            double z = distance * distance;
            sx += dx; sy += dy; sxx += dx * dx; syy += dy * dy; sxy += dx * dy;
            sz += z; sxz += dx * z; syz += dy * z;
            n++;
        }

        try
        {
            double[] fit = Homography.SolveGaussian(new[,] { { sxx, sxy, sx, sxz }, { sxy, syy, sy, syz }, { sx, sy, n, sz } });
            double a = fit[0] / 2, b = fit[1] / 2;
            if (Math.Abs(a) <= 5 && Math.Abs(b) <= 5)
            {
                return new HoughCircle(cx + a, cy + b, Math.Sqrt(Math.Max(1, fit[2] + a * a + b * b)));
            }
        }
        catch (InvalidOperationException)
        {
        }
        return new HoughCircle(cx, cy, radius);
    }

    private static double Square(double v) => v * v;
}
