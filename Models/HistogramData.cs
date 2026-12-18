namespace GoruntuIsleme.Models;

public enum HistogramChannel
{
    Luminance,
    Red,
    Green,
    Blue,
}

public readonly record struct ChannelStats(int Min, int Max, double Mean);

public sealed class HistogramData
{
    public const int Bins = 256;

    private readonly int[][] _bins;

    public HistogramData(int[] luminance, int[] red, int[] green, int[] blue)
    {
        _bins = [luminance, red, green, blue];
        foreach (var bins in _bins)
        {
            if (bins.Length != Bins)
            {
                throw new ArgumentException($"Her histogram {Bins} kutu içermelidir.");
            }
        }

        PixelCount = luminance.Sum(v => (long)v);
    }

    public long PixelCount { get; }

    public IReadOnlyList<int> this[HistogramChannel channel] => _bins[(int)channel];

    public ChannelStats GetStats(HistogramChannel channel)
    {
        int[] bins = _bins[(int)channel];
        int min = Array.FindIndex(bins, v => v > 0);
        int max = Array.FindLastIndex(bins, v => v > 0);

        double sum = 0;
        for (int i = 0; i < Bins; i++)
        {
            sum += (double)i * bins[i];
        }

        return new ChannelStats(Math.Max(min, 0), Math.Max(max, 0), PixelCount == 0 ? 0 : sum / PixelCount);
    }
}
