using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.IO;

/// <summary>
/// Windows'un yerleşik WIC kodlayıcıları (WPF) ile görüntü okuma/yazma. Harici kütüphane gerekmez.
/// </summary>
public sealed class ImageFileService : IImageFileService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff",
    };

    public string OpenFilter =>
        "Görüntü Dosyaları|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|Tüm Dosyalar|*.*";

    public string SaveFilter =>
        "PNG Görüntüsü (*.png)|*.png|JPEG Görüntüsü (*.jpg)|*.jpg;*.jpeg|BMP Görüntüsü (*.bmp)|*.bmp|TIFF Görüntüsü (*.tif)|*.tif;*.tiff";

    public bool IsSupported(string path) =>
        !string.IsNullOrWhiteSpace(path) && SupportedExtensions.Contains(Path.GetExtension(path));

    public ImageData Load(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // OnLoad: dosya hemen belleğe okunur ve kilitlenmez (aynı dosyanın üzerine kaydedilebilir).
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.OnLoad);

        if (decoder.Frames.Count == 0)
        {
            throw new InvalidDataException("Dosyada okunabilir bir görüntü bulunamadı.");
        }

        return BitmapConverter.FromBitmapSource(decoder.Frames[0]);
    }

    public void Save(ImageData image, string path)
    {
        ArgumentNullException.ThrowIfNull(image);

        var (encoder, supportsAlpha) = CreateEncoder(Path.GetExtension(path));

        BitmapSource source = BitmapConverter.ToBitmapSource(image);
        if (!supportsAlpha)
        {
            source = new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0);
        }
        encoder.Frames.Add(BitmapFrame.Create(source));

        // Önce geçici dosyaya yaz, sonra taşı: yarıda kalan bir yazma hedef dosyayı bozmaz.
        string tempPath = path + ".tmp";
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                encoder.Save(stream);
            }
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    private static (BitmapEncoder Encoder, bool SupportsAlpha) CreateEncoder(string extension) =>
        extension.ToLowerInvariant() switch
        {
            ".png" => (new PngBitmapEncoder(), true),
            ".jpg" or ".jpeg" => (new JpegBitmapEncoder { QualityLevel = 95 }, false),
            ".bmp" => (new BmpBitmapEncoder(), false),
            ".tif" or ".tiff" => (new TiffBitmapEncoder { Compression = TiffCompressOption.Lzw }, true),
            ".gif" => (new GifBitmapEncoder(), true),
            _ => throw new NotSupportedException($"'{extension}' uzantısı kaydetme için desteklenmiyor."),
        };
}
