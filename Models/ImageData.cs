namespace GoruntuIsleme.Models;

public sealed class ImageData
{
    public const int BytesPerPixel = 4;

    public int Width { get; }
    public int Height { get; }
    public int Stride => Width * BytesPerPixel;
    public byte[] Pixels { get; }

    public ImageData(int width, int height, byte[] pixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentNullException.ThrowIfNull(pixels);

        long expected = (long)width * height * BytesPerPixel;
        if (pixels.LongLength != expected)
        {
            throw new ArgumentException(
                $"Piksel tamponu boyutu hatalı: beklenen {expected} bayt, gelen {pixels.LongLength} bayt.",
                nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public ImageData CreateEmptyLike() => new(Width, Height, new byte[Pixels.Length]);

    public ImageData Clone() => new(Width, Height, (byte[])Pixels.Clone());
}
