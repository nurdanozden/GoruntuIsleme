using System.IO;
using System.Text.RegularExpressions;

namespace GoruntuIsleme.Services.IO;

public static partial class SampleImages
{
    public static IReadOnlyList<(string Name, string Path)> Find()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Ornekler");
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".png" or ".jpg")
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(f => (OrderPrefix().Replace(Path.GetFileNameWithoutExtension(f), ""), f))
            .ToList();
    }

    [GeneratedRegex(@"^\d+\s+")]
    private static partial Regex OrderPrefix();
}
