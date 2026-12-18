using System.Windows.Media;
using System.Windows.Media.Imaging;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.IO;

public static class BitmapConverter
{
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
