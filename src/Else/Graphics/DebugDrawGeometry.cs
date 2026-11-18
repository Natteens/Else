using System.Numerics;
using System.Runtime.InteropServices;
using static Else.DebugDrawCommands;

namespace Else;

/// <summary>A vertex of a solid debug triangle in logical screen pixels.</summary>
public readonly record struct DebugDrawVertex(Vector2 Position, Color32 Color);

/// <summary>Optional device capability for blending a triangle list over the current frame.</summary>
public interface IDebugDrawDevice
{
    /// <summary>Consumes vertices synchronously in groups of three, in submission order.</summary>
    void DrawDebugTriangles(ReadOnlySpan<DebugDrawVertex> vertices);
}

internal sealed class DebugDrawGeometry
{
    private const int ArcSteps = 16;
    private readonly List<DebugDrawVertex> _vertices = [];
    private bool _overflow;
    public ReadOnlySpan<DebugDrawVertex> Vertices => CollectionsMarshal.AsSpan(_vertices);

    public void Clear() => _vertices.Clear();
    public void Release() => _vertices.Capacity = 0;

    public bool TryAppend(Command command, ReadOnlySpan<Vector2> input, View2D view)
    {
        int start = _vertices.Count;
        _overflow = false;
        var a = view.Project(command.A);
        var b = view.Project(command.B);
        var color = command.Color;
        float thickness = command.Thickness;
        Span<Vector2> points = stackalloc Vector2[MaxPathPoints];
        switch (command.Shape)
        {
            case Shape.Line when input.IsEmpty:
                Stroke(a, b, thickness, color);
                break;
            case Shape.Line:
            case Shape.Polygon:
                for (int i = 0; i < input.Length; i++) points[i] = view.Project(input[i]);
                DrawPath(points[..input.Length], command.Shape == Shape.Polygon, command);
                break;
            case Shape.Box:
                if (command.B.X == 0 || command.B.Y == 0) break;
                var (sin, cos) = MathF.SinCos(command.Value);
                var x = new Vector2(cos, -sin) * (command.B.X * view.PixelsPerUnit * .5f);
                var y = new Vector2(-sin, -cos) * (command.B.Y * view.PixelsPerUnit * .5f);
                points[0] = a - x - y;
                points[1] = a + x - y;
                points[2] = a + x + y;
                points[3] = a - x + y;
                DrawPath(points[..4], true, command);
                break;
            case Shape.Circle:
            case Shape.Capsule:
                if (command.Value == 0) break;
                float radius = command.Value * view.PixelsPerUnit;
                int length;
                if (a == b)
                {
                    for (int i = 0; i < ArcSteps * 2; i++)
                        points[i] = a + Direction(i * MathF.PI / ArcSteps) * radius;
                    length = ArcSteps * 2;
                }
                else
                {
                    var delta = b - a;
                    float angle = MathF.Atan2(delta.Y, delta.X);
                    for (int i = 0; i <= ArcSteps; i++)
                    {
                        var offset = Direction(angle - MathF.PI / 2 + i * MathF.PI / ArcSteps) * radius;
                        points[i] = b + offset;
                        points[ArcSteps + 1 + i] = a - offset;
                    }
                    length = (ArcSteps + 1) * 2;
                }
                DrawPath(points[..length], true, command);
                break;
            case Shape.Point:
                var half = new Vector2(thickness * .5f);
                var diagonal = new Vector2(half.X, -half.Y);
                Triangle(a - half, a + diagonal, a + half, color);
                Triangle(a - half, a + half, a - diagonal, color);
                break;
            case Shape.Arrow:
                var direction = b - a;
                float distance = direction.Length();
                if (distance <= 0 || !float.IsFinite(distance)) break;
                direction /= distance;
                float head = Math.Min(distance * .45f, thickness * 5);
                var side = new Vector2(-direction.Y, direction.X) * head * .5f;
                var basePoint = b - direction * head;
                Stroke(a, basePoint, thickness, color);
                Triangle(b, basePoint + side, basePoint - side, color);
                break;
        }
        if (!_overflow) return true;
        _vertices.RemoveRange(start, _vertices.Count - start);
        return false;
    }

    private void DrawPath(ReadOnlySpan<Vector2> points, bool closed, Command command)
    {
        if (command.Filled)
        {
            for (int i = 1; i < points.Length - 1; i++)
                Triangle(points[0], points[i], points[i + 1], command.Color);
            return;
        }

        for (int i = 1; i < points.Length; i++)
            Stroke(points[i - 1], points[i], command.Thickness, command.Color);
        if (closed)
            Stroke(points[^1], points[0], command.Thickness, command.Color);
    }

    private void Stroke(Vector2 a, Vector2 b, float thickness, Color32 color)
    {
        var delta = b - a;
        float length = delta.Length();
        if (length <= 0 || !float.IsFinite(length)) return;
        var normal = new Vector2(-delta.Y, delta.X) / length * (thickness * .5f);
        Triangle(a + normal, b + normal, b - normal, color);
        Triangle(a + normal, b - normal, a - normal, color);
    }

    private void Triangle(Vector2 a, Vector2 b, Vector2 c, Color32 color)
    {
        double cross = Cross(a, b, c);
        if (!double.IsFinite(cross) || cross == 0) return;
        if (_vertices.Count >= MaxVertices)
        {
            _overflow = true;
            return;
        }
        if (cross > 0) (b, c) = (c, b);
        _vertices.Add(new(a, color));
        _vertices.Add(new(b, color));
        _vertices.Add(new(c, color));
    }

    internal static bool IsConvex(ReadOnlySpan<Vector2> points)
    {
        int winding = 0;
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            if (points[(i + 1)..].Contains(a)) return false;
            foreach (var c in points)
            {
                int sign = Math.Sign(Cross(a, b, c));
                if (sign == 0) continue;
                if (winding != 0 && winding != sign) return false;
                winding = sign;
            }
        }
        return winding != 0;
    }

    private static double Cross(Vector2 a, Vector2 b, Vector2 c) =>
        ((double)b.X - a.X) * ((double)c.Y - a.Y) - ((double)b.Y - a.Y) * ((double)c.X - a.X);

    private static Vector2 Direction(float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new(cos, sin);
    }
}
