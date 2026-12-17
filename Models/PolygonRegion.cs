namespace GoruntuIsleme.Models;

/// <summary>Görüntü piksel koordinatlarında bir nokta (alt piksel hassasiyetinde).</summary>
public readonly record struct PointD(double X, double Y);

/// <summary>
/// Kapalı bir çokgen (ROI — ilgi bölgesi). Köşeler görüntü piksel koordinatlarındadır. Değişmez.
/// </summary>
public sealed class PolygonRegion
{
    public PolygonRegion(IEnumerable<PointD> vertices)
    {
        ArgumentNullException.ThrowIfNull(vertices);

        VertexArray = vertices.ToArray();
        if (VertexArray.Length < 3)
        {
            throw new ArgumentException("Bir çokgen en az 3 köşe gerektirir.", nameof(vertices));
        }

        MinX = VertexArray.Min(p => p.X);
        MaxX = VertexArray.Max(p => p.X);
        MinY = VertexArray.Min(p => p.Y);
        MaxY = VertexArray.Max(p => p.Y);
    }

    public IReadOnlyList<PointD> Vertices => VertexArray;

    /// <summary>Sıcak döngülerde arayüz çağrısı maliyetinden kaçınmak için doğrudan dizi erişimi.</summary>
    internal PointD[] VertexArray { get; }

    // Sınır kutusu: maske oluştururken yalnızca bu alan taranır.
    public double MinX { get; }
    public double MaxX { get; }
    public double MinY { get; }
    public double MaxY { get; }
}
