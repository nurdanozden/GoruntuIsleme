namespace GoruntuIsleme.Models;

/// <summary>
/// UI'dan bağımsız, BGRA32 formatında ham piksel tamponu.
/// Piksel düzeni: her piksel 4 bayt [B, G, R, A], satırlar arasında boşluk yoktur (Stride = Width * 4).
/// </summary>
/// <remarks>
/// Sözleşme: görüntü işleme metotları girdi olarak aldıkları <see cref="ImageData"/> nesnesini
/// DEĞİŞTİRMEZ, her zaman yeni bir örnek döndürür. Bu sayede işlem geçmişi (Undo/Redo)
/// kopyalama yapmadan referansları güvenle saklayabilir.
/// </remarks>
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

    /// <summary>Aynı boyutlarda, tamamen sıfır (şeffaf siyah) yeni bir görüntü oluşturur.</summary>
    public ImageData CreateEmptyLike() => new(Width, Height, new byte[Pixels.Length]);

    public ImageData Clone() => new(Width, Height, (byte[])Pixels.Clone());
}
