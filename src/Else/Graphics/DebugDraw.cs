using System.Numerics;

namespace Else;

/// <summary>World-space diagnostics for the current application run.</summary>
public static class DebugDraw
{
    [ThreadStatic] internal static DebugDrawCommands? Active;

    public static DebugDrawCommands Current => Active ??
        throw new InvalidOperationException("DebugDraw requires an active application on this thread.");

    public static void Line(Vector2 start, Vector2 end, Color32 color, float duration = 0, float thickness = 2) =>
        Current.Line(start, end, color, duration, thickness);

    public static void Polyline(ReadOnlySpan<Vector2> points, Color32 color, float duration = 0, float thickness = 2) =>
        Current.Polyline(points, color, duration, thickness);

    public static void Polygon(ReadOnlySpan<Vector2> points, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Current.Polygon(points, color, filled, duration, thickness);

    public static void Circle(Vector2 center, float radius, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Current.Circle(center, radius, color, filled, duration, thickness);

    public static void Rectangle(Vector2 center, Vector2 size, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Current.Rectangle(center, size, color, filled, duration, thickness);

    public static void Box(Vector2 center, Vector2 size, float rotation, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Current.Box(center, size, rotation, color, filled, duration, thickness);

    public static void Capsule(Vector2 start, Vector2 end, float radius, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Current.Capsule(start, end, radius, color, filled, duration, thickness);

    public static void Point(Vector2 position, Color32 color, float duration = 0, float size = 6) =>
        Current.Point(position, color, duration, size);

    public static void Arrow(Vector2 start, Vector2 end, Color32 color, float duration = 0, float thickness = 2) =>
        Current.Arrow(start, end, color, duration, thickness);
}
