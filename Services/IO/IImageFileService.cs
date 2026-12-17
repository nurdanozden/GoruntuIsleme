using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.IO;

public interface IImageFileService
{
    /// <summary>Dosya iletişim kutuları için "Aç" filtresi.</summary>
    string OpenFilter { get; }

    /// <summary>Dosya iletişim kutuları için "Kaydet" filtresi.</summary>
    string SaveFilter { get; }

    bool IsSupported(string path);

    ImageData Load(string path);

    /// <summary>Biçim, dosya uzantısından belirlenir (.png, .jpg, .bmp, .tif, .gif).</summary>
    void Save(ImageData image, string path);
}
