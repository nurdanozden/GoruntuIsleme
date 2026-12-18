using System.Runtime.CompilerServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

internal static class PixelOps
{
    public const int OffsetB = 0;
    public const int OffsetG = 1;
    public const int OffsetR = 2;
    public const int OffsetA = 3;

    public const int Zero = -1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte Luma(byte r, byte g, byte b) => (byte)((r * 19595 + g * 38470 + b * 7471 + 32768) >> 16);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Pack(byte b, byte g, byte r, byte a) => (uint)(b | (g << 8) | (r << 16) | (a << 24));

    public static int ChannelOffset(ColorChannel channel) => channel switch
    {
        ColorChannel.Red => OffsetR,
        ColorChannel.Green => OffsetG,
        ColorChannel.Blue => OffsetB,
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
    };

    public static int ChannelOffset(char letter) => letter switch
    {
        'R' => OffsetR,
        'G' => OffsetG,
        'B' => OffsetB,
        _ => throw new ArgumentOutOfRangeException(nameof(letter), letter, null),
    };

    public static byte[] BuildLut(Func<int, int> map)
    {
        var lut = new byte[256];
        for (int v = 0; v < 256; v++)
        {
            lut[v] = (byte)Math.Clamp(map(v), 0, 255);
        }
        return lut;
    }

    public static ImageData ApplyLut(ImageData source, byte[] lutR, byte[] lutG, byte[] lutB)
    {
        var result = source.CreateEmptyLike();
        byte[] src = source.Pixels;
        byte[] dst = result.Pixels;
        int stride = source.Stride;

        Parallel.For(0, source.Height, y =>
        {
            int end = (y + 1) * stride;
            for (int i = y * stride; i < end; i += ImageData.BytesPerPixel)
            {
                dst[i + OffsetB] = lutB[src[i + OffsetB]];
                dst[i + OffsetG] = lutG[src[i + OffsetG]];
                dst[i + OffsetR] = lutR[src[i + OffsetR]];
                dst[i + OffsetA] = src[i + OffsetA];
            }
        });

        return result;
    }

    public static ImageData MapLuma(ImageData source, byte[] lut)
    {
        var result = source.CreateEmptyLike();
        byte[] src = source.Pixels;
        byte[] dst = result.Pixels;
        int stride = source.Stride;

        Parallel.For(0, source.Height, y =>
        {
            int end = (y + 1) * stride;
            for (int i = y * stride; i < end; i += ImageData.BytesPerPixel)
            {
                byte gray = lut[Luma(src[i + OffsetR], src[i + OffsetG], src[i + OffsetB])];
                dst[i + OffsetB] = gray;
                dst[i + OffsetG] = gray;
                dst[i + OffsetR] = gray;
                dst[i + OffsetA] = src[i + OffsetA];
            }
        });

        return result;
    }

    public static ImageData RemapChannels(ImageData source, int rFrom, int gFrom, int bFrom)
    {
        var result = source.CreateEmptyLike();
        byte[] src = source.Pixels;
        byte[] dst = result.Pixels;
        int stride = source.Stride;

        Parallel.For(0, source.Height, y =>
        {
            int end = (y + 1) * stride;
            for (int i = y * stride; i < end; i += ImageData.BytesPerPixel)
            {
                dst[i + OffsetR] = rFrom == Zero ? (byte)0 : src[i + rFrom];
                dst[i + OffsetG] = gFrom == Zero ? (byte)0 : src[i + gFrom];
                dst[i + OffsetB] = bFrom == Zero ? (byte)0 : src[i + bFrom];
                dst[i + OffsetA] = src[i + OffsetA];
            }
        });

        return result;
    }
}
