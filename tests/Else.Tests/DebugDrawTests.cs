using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class DebugDrawTests
{
    private static readonly View2D View = new(Vector2.Zero, new(200, 100), 10);
    private static readonly Color32 Color = new(20, 40, 60, 128);

    [Fact]
    public void LifetimesUseUnscaledFrameTimeAndPreparationPreservesOrder()
    {
        using var world = new World();
        var draw = world.Debug;
        draw.BeginFrame(1);
        draw.Line(Vector2.Zero, Vector2.UnitX, Color);
        draw.Point(Vector2.Zero, new(255, 0, 0), duration: 2);
        var geometry = draw.Prepare(View).ToArray();
        Assert.Equal(12, geometry.Length);
        Assert.Equal(Color, geometry[0].Color);
        Assert.Equal(new Vector2(100, 51), geometry[0].Position);

        draw.EndFrame();
        draw.BeginFrame(2);
        Assert.Equal(6, draw.Prepare(View).Length);
        draw.BeginFrame(3);
        Assert.True(draw.Prepare(View).IsEmpty);
    }

    [Fact]
    public void InvalidAndDegenerateCommandsAreHandledBeforeRendering()
    {
        using var world = new World();
        var draw = world.Debug;
        Assert.Throws<ArgumentOutOfRangeException>(() => draw.Circle(Vector2.Zero, float.NaN, Color));
        Assert.Throws<ArgumentOutOfRangeException>(() => draw.Line(Vector2.Zero, Vector2.One, Color, duration: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => draw.Line(new(float.PositiveInfinity, 0), Vector2.One, Color));
        draw.Line(Vector2.Zero, Vector2.Zero, Color);
        draw.Circle(Vector2.Zero, 0, Color);
        Assert.True(draw.Prepare(View).IsEmpty);
        draw.Point(Vector2.Zero, Color, duration: 3);
        draw.Enabled = false;
        Assert.Throws<ArgumentOutOfRangeException>(() => draw.Point(new(0, float.NaN), Color));
        draw.Point(Vector2.Zero, Color, duration: 3);
        draw.Enabled = true;
        Assert.True(draw.Prepare(View).IsEmpty);
    }

    [Fact]
    public void ShapesGenerateWoundTrianglesWithCameraScaleAndLogicalThickness()
    {
        using var world = new World();
        var draw = world.Debug;
        draw.Box(Vector2.Zero, new(4, 2), MathF.PI / 2, Color, filled: true);
        var box = draw.Prepare(View).ToArray();
        Assert.Equal(6, box.Length);
        NearBounds(box, new(90, 30), new(110, 70));
        draw.EndFrame();

        draw.Circle(Vector2.Zero, 2, Color, filled: true);
        draw.Capsule(new(-2, 0), new(2, 0), 1, Color, filled: true);
        var round = draw.Prepare(View).ToArray();
        Assert.Equal(90 + 96, round.Length);
        NearBounds(round[..90], new(80, 30), new(120, 70));
        NearBounds(round[90..], new(70, 40), new(130, 60));

        for (int i = 0; i < round.Length; i += 3)
        {
            var ab = round[i + 1].Position - round[i].Position;
            var ac = round[i + 2].Position - round[i].Position;
            Assert.True(ab.X * ac.Y - ab.Y * ac.X < 0);
        }

        draw.EndFrame();
        draw.Line(-Vector2.UnitX, Vector2.UnitX, Color, thickness: 4);
        NearBounds(draw.Prepare(View).ToArray(), new(90, 48), new(110, 52));
        NearBounds(draw.Prepare(View with { PixelsPerUnit = 20 }).ToArray(), new(80, 48), new(120, 52));
    }

    [Fact]
    public void PathsAreCopiedAndCompactedInOrderAndOnlyConvexPolygonsCanBeFilled()
    {
        using var world = new World();
        var draw = world.Debug;
        Vector2[] square = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
        draw.Polyline(square, Color);
        draw.Polygon(square, Color, duration: 1);
        square[0] = new(99, 99);
        Assert.Equal(18 + 24, draw.Prepare(View).Length);
        draw.EndFrame();
        var outline = draw.Prepare(View).ToArray();
        Assert.Equal(24, outline.Length);
        Assert.Contains(outline, vertex => vertex.Position == new Vector2(89, 40));
        Vector2[] concave = [new(-1, -1), new(1, -1), Vector2.Zero, new(1, 1), new(-1, 1)];
        Assert.Throws<ArgumentException>(() => draw.Polygon(concave, Color, filled: true));
        Assert.Throws<ArgumentException>(() => draw.Polygon([Vector2.Zero, Vector2.UnitX, Vector2.One,
            Vector2.Zero, Vector2.UnitX, Vector2.One], Color, filled: true));
        Assert.Throws<ArgumentOutOfRangeException>(() => draw.Polyline(new Vector2[65], Color));
    }

    [Fact]
    public void StorageAndGeometryHaveIndependentLimitsAndNeverEmitPartialShapes()
    {
        using var world = new World();
        var draw = world.Debug;
        for (int i = 0; i <= DebugDrawCommands.MaxCommands; i++)
            draw.Point(Vector2.Zero, Color);
        Assert.Equal(1, draw.DroppedCommands);
        Assert.Equal(DebugDrawCommands.MaxCommands * 6, draw.Prepare(View).Length);
        draw.EndFrame();
        for (int i = 0; i < DebugDrawCommands.MaxVertices / 192; i++)
            draw.Circle(Vector2.Zero, 1, Color);
        draw.Point(Vector2.Zero, Color);
        Assert.Equal(DebugDrawCommands.MaxVertices, draw.Prepare(View).Length);
        Assert.Equal(2, draw.DroppedCommands);
        draw.EndFrame();

        for (int i = 0; i < DebugDrawCommands.MaxVertices / 192 - 1; i++)
            draw.Circle(Vector2.Zero, 1, Color);
        draw.Point(Vector2.Zero, Color);
        draw.Circle(Vector2.Zero, 1, Color);
        Assert.Equal(DebugDrawCommands.MaxVertices - 186, draw.Prepare(View).Length);
        Assert.Equal(3, draw.DroppedCommands);
    }

    private static void NearBounds(DebugDrawVertex[] vertices, Vector2 min, Vector2 max)
    {
        Assert.Equal(min.X, vertices.Min(v => v.Position.X), 4);
        Assert.Equal(min.Y, vertices.Min(v => v.Position.Y), 4);
        Assert.Equal(max.X, vertices.Max(v => v.Position.X), 4);
        Assert.Equal(max.Y, vertices.Max(v => v.Position.Y), 4);
    }

    [Fact]
    public void FacadeRequiresScopeAndDisposedWorldReleasesCommands()
    {
        Assert.Throws<InvalidOperationException>(() => DebugDraw.Line(Vector2.Zero, Vector2.One, Color));
        using var world = new World();
        var draw = world.Debug;
        draw.Line(Vector2.Zero, Vector2.One, Color, duration: 2);
        world.Dispose();
        Assert.Throws<ObjectDisposedException>(() => draw.Point(Vector2.Zero, Color));
        using var independent = new World();
        Assert.True(independent.Debug.Prepare(View).IsEmpty);
    }
}
