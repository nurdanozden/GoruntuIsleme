using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>
/// Mantıksal (bitwise) operatörler, bit düzlemi işlemleri ve bit kaydırma. Tek görüntülü işlemler 256 elemanlı arama
/// tablosuyla (LUT) yapılır.
/// </summary>
public sealed partial class ImageProcessorService
{
    // BuildLut 0–255'e kırptığı için ~v'nin (negatif int) yalnızca alt 8 biti alınır.
    private static readonly byte[] NotLut = PixelOps.BuildLut(v => ~v & 0xFF);

    // =====================================================================
    // AND / OR / XOR / NOT
    // =====================================================================

    public ImageData Bitwise(ImageData first, ImageData second, BitwiseOperator operation)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }

        int w = first.Width;
        second = ResizeTo(second, w, first.Height);
        var result = first.CreateEmptyLike();
        Parallel.For(0, first.Height, y =>
        {
            // Bitler birbirinden bağımsız olduğundan B, G ve R tek bir 32 bitlik işlemle birlikte hesaplanır.
            var p1 = Row(first, y);
            var p2 = Row(second, y);
            var dst = Row(result, y);
            for (int x = 0; x < w; x++)
            {
                uint a = OpaqueOverBlack(p1[x]), b = OpaqueOverBlack(p2[x]);
                uint value = operation switch
                {
                    BitwiseOperator.And => a & b,
                    BitwiseOperator.Or => a | b,
                    BitwiseOperator.Nand => ~(a & b),
                    BitwiseOperator.Nor => ~(a | b),
                    _ => a ^ b,
                };
                dst[x] = value | AlphaMask;
            }
        });
        return result;

        static Span<uint> Row(ImageData image, int y) =>
            MemoryMarshal.Cast<byte, uint>(image.Pixels.AsSpan(y * image.Stride, image.Stride));
    }

    public ImageData BitwiseNot(ImageData source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return PixelOps.ApplyLut(source, NotLut, NotLut, NotLut);
    }

    public ImageData CreateMask(int width, int height, MaskOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var background = new uint[width * height];
        Array.Fill(background, AlphaMask);
        var mask = FromUints(width, height, background);
        double cx = options.CenterX * width, cy = options.CenterY * height;
        bool circle = options.Shape == MaskShape.Circle;
        double halfW = options.Width * (circle ? Math.Min(width, height) : width) / 2;
        double halfH = circle ? halfW : options.Height * height / 2;

        Parallel.For(0, height, y =>
        {
            // Piksel, merkezi (x + 0.5, y + 0.5) şeklin içindeyse beyazdır. Her satır tek bir yatay parçadır.
            double dy = y + 0.5 - cy;
            if (Math.Abs(dy) > halfH)
            {
                return;
            }
            double reach = circle ? Math.Sqrt(halfW * halfW - dy * dy) : halfW;
            int from = Math.Clamp((int)Math.Ceiling(cx - reach - 0.5), 0, width);
            int to = Math.Clamp((int)Math.Floor(cx + reach - 0.5) + 1, from, width);
            mask.Pixels.AsSpan(y * mask.Stride + from * ImageData.BytesPerPixel, (to - from) * ImageData.BytesPerPixel).Fill(255);
        });
        return mask;
    }

    private const uint AlphaMask = 0xFF000000;

    /// <summary>Pikselin siyah zemin üzerindeki rengi (bkz. <see cref="OverBlack"/>); alfa baytı anlamsızdır.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint OpaqueOverBlack(uint pixel)
    {
        uint alpha = pixel >> 24;
        if (alpha == 255)
        {
            return pixel;
        }
        uint b = ((pixel & 0xFF) * alpha + 127) / 255;
        uint g = (((pixel >> 8) & 0xFF) * alpha + 127) / 255;
        uint r = (((pixel >> 16) & 0xFF) * alpha + 127) / 255;
        return b | (g << 8) | (r << 16);
    }

    // =====================================================================
    // Bit düzlemleri
    // =====================================================================

    public ImageData FilterBits(ImageData source, int mask, bool normalize, BitDepthMode mode)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(mask);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mask, 255);

        // Kalan bitlerle elde edilebilen en büyük değer maskenin kendisidir; normalizasyon onu 255'e taşır.
        var lut = normalize && mask > 0
            ? PixelOps.BuildLut(v => ((v & mask) * 255 + mask / 2) / mask)
            : PixelOps.BuildLut(v => v & mask);
        return ApplyLut(source, lut, mode);
    }

    public ImageData CombineBitPlanes(
        ImageData source, int bitA, int bitB, BitPlaneOperation operation, BitPlaneScale scale, BitDepthMode mode)
    {
        ArgumentNullException.ThrowIfNull(source);
        CheckBit(bitA);
        CheckBit(bitB);

        int Plane(int v, int bit) => ((v >> bit) & 1) * (scale == BitPlaneScale.Visible ? 255 : 1 << bit);

        var lut = operation switch
        {
            BitPlaneOperation.Add => PixelOps.BuildLut(v => Plane(v, bitA) + Plane(v, bitB)),
            BitPlaneOperation.Subtract => PixelOps.BuildLut(v => Math.Abs(Plane(v, bitA) - Plane(v, bitB))),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null),
        };
        return ApplyLut(source, lut, mode);

        static void CheckBit(int bit)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(bit);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(bit, 7);
        }
    }

    // =====================================================================
    // Bit kaydırma
    // =====================================================================

    public ImageData ShiftBits(ImageData source, ShiftDirection direction, int amount)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(amount, 7);

        // Sola kaydırmada 8 biti aşan sonuç BuildLut içinde 255'e kırpılır (taşan bitler atılıp başa sarılmaz).
        var lut = direction switch
        {
            ShiftDirection.Left => PixelOps.BuildLut(v => v << amount),
            ShiftDirection.Right => PixelOps.BuildLut(v => v >> amount),
            _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, null),
        };
        return PixelOps.ApplyLut(source, lut, lut, lut);
    }

    /// <summary>LUT'u gri değere veya her renk kanalına ayrı ayrı uygular.</summary>
    private static ImageData ApplyLut(ImageData source, byte[] lut, BitDepthMode mode) => mode switch
    {
        BitDepthMode.Grayscale => PixelOps.MapLuma(source, lut),
        BitDepthMode.Rgb => PixelOps.ApplyLut(source, lut, lut, lut),
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };
}
