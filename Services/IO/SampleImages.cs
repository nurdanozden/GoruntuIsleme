using System.IO;
using System.Text.RegularExpressions;

namespace GoruntuIsleme.Services.IO;

/// <summary>Programın yanındaki "Ornekler" klasöründeki görüntüler.</summary>
public static partial class SampleImages
{
    /// <summary>Dosya adı sırasıyla; baştaki sıra numarası ("03 ") ada katılmaz. Klasör yoksa boş liste.</summary>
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
