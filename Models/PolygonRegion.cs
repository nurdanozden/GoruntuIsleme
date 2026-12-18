namespace GoruntuIsleme.Models;

public readonly record struct PointD(double X, double Y);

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

    internal PointD[] VertexArray { get; }

    public double MinX { get; }
    public double MaxX { get; }
    public double MinY { get; }
    public double MaxY { get; }
}
