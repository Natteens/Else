using System.Numerics;
using System.Runtime.InteropServices;

namespace Else;

/// <summary>A thread-affine, world-owned sink for runtime diagnostics.</summary>
public sealed class DebugDrawCommands
{
    public const int MaxCommands = 4096;
    public const int MaxPathPoints = 64;
    public const int MaxVertices = 98304;
    private const int MaxStoredPoints = MaxCommands * 8;

    private readonly Thread _owner = Thread.CurrentThread;
    private readonly List<Command> _commands = [];
    private readonly List<Vector2> _points = [];
    private readonly DebugDrawGeometry _geometry = new();
    private double _now;
    private bool _enabled = true;
    private bool _disposed;
    private long _droppedCommands;

    internal DebugDrawCommands() { }

    public bool Enabled
    {
        get { CheckAccess(); return _enabled; }
        set
        {
            CheckAccess();
            _enabled = value;
            if (!value) Clear();
        }
    }

    /// <summary>Commands omitted due to storage limits or the frame geometry budget.</summary>
    public long DroppedCommands { get { CheckAccess(); return _droppedCommands; } }

    public void Line(Vector2 start, Vector2 end, Color32 color, float duration = 0, float thickness = 2) =>
        Add(Shape.Line, start, end, 0, color, false, duration, thickness);

    public void Polyline(ReadOnlySpan<Vector2> points, Color32 color, float duration = 0, float thickness = 2) =>
        Path(Shape.Line, points, color, false, duration, thickness);

    public void Polygon(ReadOnlySpan<Vector2> points, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Path(Shape.Polygon, points, color, filled, duration, thickness);

    public void Circle(Vector2 center, float radius, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Add(Shape.Circle, center, center, radius, color, filled, duration, thickness);

    public void Rectangle(Vector2 center, Vector2 size, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Box(center, size, 0, color, filled, duration, thickness);

    public void Box(Vector2 center, Vector2 size, float rotation, Color32 color, bool filled = false, float duration = 0, float thickness = 2)
    {
        if (size.X < 0 || size.Y < 0) throw new ArgumentOutOfRangeException(nameof(size));
        Add(Shape.Box, center, size, rotation, color, filled, duration, thickness);
    }

    public void Capsule(Vector2 start, Vector2 end, float radius, Color32 color, bool filled = false, float duration = 0, float thickness = 2) =>
        Add(Shape.Capsule, start, end, radius, color, filled, duration, thickness);

    public void Point(Vector2 position, Color32 color, float duration = 0, float size = 6) =>
        Add(Shape.Point, position, default, 0, color, true, duration, size);

    public void Arrow(Vector2 start, Vector2 end, Color32 color, float duration = 0, float thickness = 2) =>
        Add(Shape.Arrow, start, end, 0, color, false, duration, thickness);

    private void Add(Shape shape, Vector2 a, Vector2 b, float value, Color32 color, bool filled, float duration, float thickness)
    {
        ValidateStyle(duration, thickness);
        Validate(a);
        Validate(b);
        if (!float.IsFinite(value) || (shape is Shape.Circle or Shape.Capsule && value < 0))
            throw new ArgumentOutOfRangeException(nameof(value));
        if (!_enabled) return;
        Queue(new(shape, a, b, value, color, filled, thickness, Expiration(duration), 0, 0), []);
    }

    private void Path(Shape shape, ReadOnlySpan<Vector2> points, Color32 color, bool filled, float duration, float thickness)
    {
        ValidateStyle(duration, thickness);
        if (shape == Shape.Polygon && points.Length > 3 && points[0] == points[^1])
            points = points[..^1];
        int min = shape == Shape.Polygon ? 3 : 2;
        if (points.Length < min || points.Length > MaxPathPoints)
            throw new ArgumentOutOfRangeException(nameof(points), $"Use {min} to {MaxPathPoints} points.");
        foreach (var point in points) Validate(point);
        if (filled && !DebugDrawGeometry.IsConvex(points))
            throw new ArgumentException("Filled polygons require a convex boundary in winding order.", nameof(points));
        if (!_enabled) return;
        Queue(new(shape, default, default, 0, color, filled, thickness, Expiration(duration), _points.Count, points.Length), points);
    }

    private void ValidateStyle(float duration, float thickness)
    {
        CheckAccess();
        if (!float.IsFinite(duration) || duration < 0) throw new ArgumentOutOfRangeException(nameof(duration));
        if (!float.IsFinite(thickness) || thickness <= 0) throw new ArgumentOutOfRangeException(nameof(thickness));
    }

    private void Queue(Command command, ReadOnlySpan<Vector2> points)
    {
        if (_commands.Count == MaxCommands || points.Length > MaxStoredPoints - _points.Count)
        {
            _droppedCommands++;
            return;
        }
        _points.AddRange(points);
        _commands.Add(command);
    }

    private double Expiration(float duration) => duration == 0 ? -1 : _now + duration;

    private static void Validate(Vector2 value)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y))
            throw new ArgumentOutOfRangeException(nameof(value), "Debug coordinates must be finite.");
    }

    private void CheckAccess()
    {
        if (Thread.CurrentThread != _owner) throw new InvalidOperationException("Use DebugDraw on the world's owning thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    internal void BeginFrame(double now)
    {
        _now = now;
        Compact(discardTransient: false);
    }

    internal void EndFrame() => Compact(discardTransient: true);

    private void Compact(bool discardTransient)
    {
        var points = CollectionsMarshal.AsSpan(_points);
        int retained = 0, pointCount = 0;
        for (int i = 0; i < _commands.Count; i++)
        {
            var command = _commands[i];
            if (command.ExpiresAt < 0 ? discardTransient : command.ExpiresAt <= _now) continue;
            if (command.Length != 0)
            {
                points.Slice(command.Offset, command.Length).CopyTo(points[pointCount..]);
                command = command with { Offset = pointCount };
                pointCount += command.Length;
            }
            _commands[retained++] = command;
        }
        _commands.RemoveRange(retained, _commands.Count - retained);
        _points.RemoveRange(pointCount, _points.Count - pointCount);
    }

    internal ReadOnlySpan<DebugDrawVertex> Prepare(View2D view)
    {
        _geometry.Clear();
        if (!_enabled) return [];
        var points = CollectionsMarshal.AsSpan(_points);
        for (int i = 0; i < _commands.Count; i++)
        {
            var command = _commands[i];
            if (_geometry.TryAppend(command, points.Slice(command.Offset, command.Length), view)) continue;
            _droppedCommands += _commands.Count - i;
            break;
        }
        return _geometry.Vertices;
    }

    private void Clear()
    {
        _commands.Clear();
        _points.Clear();
        _geometry.Clear();
    }

    internal void Close()
    {
        _disposed = true;
        Clear();
        _commands.Capacity = 0;
        _points.Capacity = 0;
        _geometry.Release();
    }

    internal enum Shape { Line, Polygon, Circle, Box, Capsule, Point, Arrow }
    internal readonly record struct Command(Shape Shape, Vector2 A, Vector2 B, float Value, Color32 Color,
        bool Filled, float Thickness, double ExpiresAt, int Offset, int Length);
}
