using System.Windows.Media;
using System.Windows.Media.Imaging;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.IO;

/// <summary>WPF <see cref="BitmapSource"/> ile ham <see cref="ImageData"/> arasında dönüşüm.</summary>
public static class BitmapConverter
{
    // Tüm görüntüler 96 DPI kabul edilir; böylece 1 piksel = 1 WPF birimi olur ve
    // farklı DPI meta verisine sahip dosyalar ekranda tutarlı boyutta görünür.
    private const double Dpi = 96;

    public static ImageData FromBitmapSource(BitmapSource source)
    {
        ArgumentNullException.ThrowIfNull(source);

        BitmapSource bgra = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        int width = bgra.PixelWidth;
        int height = bgra.PixelHeight;
        var pixels = new byte[checked(width * height * ImageData.BytesPerPixel)];
        bgra.CopyPixels(pixels, width * ImageData.BytesPerPixel, 0);

        return new ImageData(width, height, pixels);
    }

    /// <summary>Dondurulmuş (frozen) bir BitmapSource döndürür; her iş parçacığından kullanılabilir.</summary>
    public static BitmapSource ToBitmapSource(ImageData image)
    {
        ArgumentNullException.ThrowIfNull(image);

        var bitmap = BitmapSource.Create(
            image.Width, image.Height, Dpi, Dpi,
            PixelFormats.Bgra32, null, image.Pixels, image.Stride);
        bitmap.Freeze();
        return bitmap;
    }
}
