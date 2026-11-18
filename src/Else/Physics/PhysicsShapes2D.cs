using System.Numerics;

namespace Else;

public abstract record ShapeDefinition2D
{
    public Vector2 Offset { get; init; }
    public float Rotation { get; init; }
    internal abstract ShapeGeometry2D Geometry { get; }
}
public sealed record BoxShape2D(float Width, float Height) : ShapeDefinition2D
{
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Box, Offset, Rotation, new(Width, Height));
}
public sealed record CircleShape2D(float Radius) : ShapeDefinition2D
{
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Circle, Offset, Rotation, Radius: Radius);
}
public sealed record CapsuleShape2D(Vector2 Start, Vector2 End, float Radius) : ShapeDefinition2D
{
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Capsule, Offset, Rotation, Start, End, Radius);
}
public sealed record SegmentShape2D(Vector2 Start, Vector2 End) : ShapeDefinition2D
{
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Segment, Offset, Rotation, Start, End);
}
public sealed record PolygonShape2D : ShapeDefinition2D
{
    public const int MaxVertices = 8;
    private readonly Vector2[] _vertices;
    public PolygonShape2D(ReadOnlySpan<Vector2> vertices)
    {
        ShapeGeometry2D.ValidatePolygon(vertices);
        _vertices = vertices.ToArray();
    }
    public ReadOnlySpan<Vector2> Vertices => _vertices;
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Polygon, Offset, Rotation, Points: _vertices);
}

internal enum ShapeKind2D { Box, Circle, Capsule, Polygon, Segment }
internal readonly record struct ShapeGeometry2D(ShapeKind2D Kind, Vector2 Offset, float Rotation,
    Vector2 A = default, Vector2 B = default, float Radius = 0, ReadOnlyMemory<Vector2> Points = default)
{
    private const float MinLength = .01f;

    public void Validate()
    {
        PhysicsValidation.Finite(Offset);
        PhysicsValidation.Finite(Rotation);
        PhysicsValidation.Finite(A);
        PhysicsValidation.Finite(B);
        PhysicsValidation.Finite(Radius);
        if (Kind == ShapeKind2D.Box && (A.X < MinLength || A.Y < MinLength))
            throw new ArgumentOutOfRangeException(nameof(A), "Box dimensions must be at least 0.01 m.");
        if (Kind is ShapeKind2D.Circle or ShapeKind2D.Capsule && Radius < MinLength)
            throw new ArgumentOutOfRangeException(nameof(Radius), "Radius must be at least 0.01 m.");
        if (Kind is ShapeKind2D.Capsule or ShapeKind2D.Segment &&
            Vector2.DistanceSquared(A, B) < MinLength * MinLength)
            throw new ArgumentException("Segment and capsule endpoints must be at least 0.01 m apart.");
        if (Kind == ShapeKind2D.Polygon) ValidatePolygon(Points.Span);
        Span<Vector2> points = stackalloc Vector2[PolygonShape2D.MaxVertices];
        int count = GetCorePoints(points);
        for (int i = 0; i < count; i++)
        {
            PhysicsValidation.Finite(points[i]);
            PhysicsValidation.Finite(points[i] + new Vector2(Radius));
            PhysicsValidation.Finite(points[i] - new Vector2(Radius));
        }
    }

    internal static void ValidatePolygon(ReadOnlySpan<Vector2> points)
    {
        if (points.Length is < 3 or > PolygonShape2D.MaxVertices)
            throw new ArgumentOutOfRangeException(nameof(points), "Use three through eight convex boundary vertices.");
        foreach (var point in points) PhysicsValidation.Finite(point);
        int winding = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            if (Vector2.DistanceSquared(a, b) < MinLength * MinLength)
                throw new ArgumentException("Polygon edges must be at least 0.01 m long.", nameof(points));
            for (int j = 0; j < points.Length; j++)
            {
                if (j == i || j == (i + 1) % points.Length) continue;
                var c = points[j];
                double cross = ((double)b.X - a.X) * ((double)c.Y - a.Y) - ((double)b.Y - a.Y) * ((double)c.X - a.X);
                int sign = Math.Sign(cross);
                if (sign == 0 || winding != 0 && sign != winding)
                    throw new ArgumentException("Use a strictly convex polygon boundary in either winding order.", nameof(points));
                winding = sign;
            }
        }
    }

    public Vector2 LocalPoint(Vector2 point) => Offset + Rotate(point, Rotation);

    public int GetCorePoints(Span<Vector2> output)
    {
        int count;
        switch (Kind)
        {
            case ShapeKind2D.Box:
                var half = A * .5f;
                output[0] = -half;
                output[1] = new(half.X, -half.Y);
                output[2] = half;
                output[3] = new(-half.X, half.Y);
                count = 4;
                break;
            case ShapeKind2D.Polygon:
                Points.Span.CopyTo(output);
                count = Points.Length;
                break;
            case ShapeKind2D.Circle:
                output[0] = default;
                count = 1;
                break;
            default:
                output[0] = A;
                output[1] = B;
                count = 2;
                break;
        }
        for (int i = 0; i < count; i++) output[i] = LocalPoint(output[i]);
        return count;
    }

    public static Vector2 Rotate(Vector2 point, float radians)
    {
        var (sin, cos) = MathF.SinCos(radians);
        return new(cos * point.X - sin * point.Y, sin * point.X + cos * point.Y);
    }

    public bool Matches(ShapeGeometry2D other) =>
        (this with { Points = default }) == (other with { Points = default }) && Points.Span.SequenceEqual(other.Points.Span);
}
