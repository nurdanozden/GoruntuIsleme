using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.IO;

public interface IImageFileService
{
    string OpenFilter { get; }

    string SaveFilter { get; }

    bool IsSupported(string path);

    ImageData Load(string path);

    void Save(ImageData image, string path);
}
