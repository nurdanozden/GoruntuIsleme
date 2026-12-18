using System.Globalization;

namespace GoruntuIsleme.ViewModels.Infrastructure;

/// <summary>Arama için metin sadeleştirme: "Işık" ile "isik", "Gölge" ile "golge" eşleşsin.</summary>
public static class TurkishText
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static string Fold(string text)
    {
        var chars = text.ToLower(Turkish).ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = chars[i] switch
            {
                'ı' => 'i',
                'ş' => 's',
                'ğ' => 'g',
                'ç' => 'c',
                'ö' => 'o',
                'ü' => 'u',
                'â' => 'a',
                'î' => 'i',
                _ => chars[i],
            };
        }
        return new string(chars);
    }
}
