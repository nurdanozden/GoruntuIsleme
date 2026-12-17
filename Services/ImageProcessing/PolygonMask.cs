using GoruntuIsleme.Models;

namespace GoruntuIsleme.Services.ImageProcessing;

/// <summary>Ray Casting (Point-in-Polygon) ile çokgen içi testi ve piksel maskesi üretimi.</summary>
public static class PolygonMask
{
    /// <summary>
    /// Ray Casting (çift–tek kuralı): (x, y) noktasından +x yönünde yatay bir ışın gönderilir ve
    /// ışının çokgen kenarlarını kaç kez kestiği sayılır. Kesişim sayısı tekse nokta çokgenin içindedir.
    /// </summary>
    public static bool Contains(IReadOnlyList<PointD> polygon, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(polygon);
        return polygon is PointD[] array ? Contains(array, x, y) : Contains(polygon.ToArray(), x, y);
    }

    private static bool Contains(PointD[] polygon, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            PointD a = polygon[i];
            PointD b = polygon[j];

            // Kenar, ışının yüksekliğini (y) kesiyor mu? (Yatay kenarlar bu koşulu sağlamaz → sıfıra bölme olmaz.)
            if ((a.Y > y) != (b.Y > y))
            {
                // Kenarın y yüksekliğindeki x kesişimi; ışın sağa gittiği için x < kesişim ise sayılır.
                double crossX = a.X + (y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                if (x < crossX)
                {
                    inside = !inside;
                }
            }
        }
        return inside;
    }

    /// <summary>
    /// width × height boyutunda maske üretir: çokgen içindeki pikseller 1, dışındakiler 0.
    /// Her pikselin merkezi (x + 0.5, y + 0.5) test edilir; yalnızca çokgenin sınır kutusu taranır
    /// ve satırlar paralel işlenir.
    /// </summary>
    public static byte[] Create(PolygonRegion region, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(region);

        var mask = new byte[width * height];
        int x0 = Math.Max(0, (int)Math.Floor(region.MinX));
        int x1 = Math.Min(width - 1, (int)Math.Ceiling(region.MaxX));
        int y0 = Math.Max(0, (int)Math.Floor(region.MinY));
        int y1 = Math.Min(height - 1, (int)Math.Ceiling(region.MaxY));
        if (x0 > x1 || y0 > y1)
        {
            return mask;
        }

        PointD[] polygon = region.VertexArray;
        Parallel.For(y0, y1 + 1, y =>
        {
            double cy = y + 0.5;
            int row = y * width;
            for (int x = x0; x <= x1; x++)
            {
                if (Contains(polygon, x + 0.5, cy))
                {
                    mask[row + x] = 1;
                }
            }
        });

        return mask;
    }
}
