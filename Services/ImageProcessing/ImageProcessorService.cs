using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Temel ve renk işlemleri. Kanal başına çalışan işlemler 256 elemanlı arama tabloları (LUT) ile,
/// kanal yer değiştirme işlemleri tek bir yeniden eşleme çekirdeğiyle yapılır.
/// Uzamsal örnekleme için bkz. ImageProcessorService.Sampling.cs.
/// </summary>
public sealed partial class ImageProcessorService : IImageProcessorService
{
    private static readonly byte[] IdentityLut = PixelOps.BuildLut(v => v);
    private static readonly byte[] InvertLut = PixelOps.BuildLut(v => 255 - v);

    public ImageData ToGrayscale(ImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return PixelOps.MapLuma(source, IdentityLut);
    }

    public ImageData Invert(ImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return PixelOps.ApplyLut(source, InvertLut, InvertLut, InvertLut);
    }

    public ImageData Quantize(ImageData source, int step)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(step, 255);

        // En yakın kata yuvarlama (yarıda yukarı): round(v / step) * step, ardından 0–255'e sıkıştırma.
        // Tamsayı formülü: (2v + step) / (2 step) * step   → ör. step = 10: 63 → 60, 65 → 70
        var lut = PixelOps.BuildLut(v => (2 * v + step) / (2 * step) * step);
        return PixelOps.ApplyLut(source, lut, lut, lut);
    }

    public ImageData IsolateChannel(ImageData source, ColorChannel channel)
    {
        ArgumentNullException.ThrowIfNull(source);
        return channel switch
        {
            ColorChannel.Red => PixelOps.RemapChannels(source, PixelOps.OffsetR, PixelOps.Zero, PixelOps.Zero),
            ColorChannel.Green => PixelOps.RemapChannels(source, PixelOps.Zero, PixelOps.OffsetG, PixelOps.Zero),
            ColorChannel.Blue => PixelOps.RemapChannels(source, PixelOps.Zero, PixelOps.Zero, PixelOps.OffsetB),
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };
    }

    public ImageData ChannelToGray(ImageData source, ColorChannel channel)
    {
        ArgumentNullException.ThrowIfNull(source);
        int from = PixelOps.ChannelOffset(channel);
        return PixelOps.RemapChannels(source, from, from, from);
    }

    public ImageData SwapChannels(ImageData source, ChannelOrder order)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!Enum.IsDefined(order))
        {
            throw new ArgumentOutOfRangeException(nameof(order), order, null);
        }

        // Enum adı çıktı (R, G, B) kanallarının kaynağını harf harf tanımlar: "GRB" → R'←G, G'←R, B'←B
        string letters = order.ToString();
        return PixelOps.RemapChannels(
            source,
            PixelOps.ChannelOffset(letters[0]),
            PixelOps.ChannelOffset(letters[1]),
            PixelOps.ChannelOffset(letters[2]));
    }

    public ImageData ReduceBitDepth(ImageData source, int bits, BitDepthMode mode)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(bits, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bits, 8);

        // Üst 'bits' biti tut → k ∈ [0, 2^bits - 1], sonra seviyeyi 0–255 aralığına yay.
        int shift = 8 - bits;
        int maxLevel = (1 << bits) - 1;
        var lut = PixelOps.BuildLut(v => ((v >> shift) * 255 + maxLevel / 2) / maxLevel);

        return ApplyLut(source, lut, mode);
    }
}
