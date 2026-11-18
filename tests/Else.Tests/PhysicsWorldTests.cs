using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class PhysicsWorldTests
{
    [Fact]
    public void NativeGravityAndCompoundShapesWorkWithoutAnApplication()
    {
        using var world = new PhysicsWorld2D();
        using var independent = new PhysicsWorld2D(new() { Gravity = Vector2.Zero });
        var floor = world.CreateBody(new() { Position = new(0, -1) });
        floor.AddShape(new BoxShape2D(12, 2));
        var body = world.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(0, 4) });
        body.AddShape(new BoxShape2D(1, 1));
        body.AddShape(new CircleShape2D(.25f) { Offset = new(.5f, 0) });
        var still = independent.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(0, 4) });
        still.AddShape(new CircleShape2D(1));
        for (int i = 0; i < 180; i++) { world.Step(1f / 60); independent.Step(1f / 60); }
        Assert.InRange(body.Position.Y, .45f, .60f);
        Assert.Equal(4, still.Position.Y);
        Assert.Equal(2, body.Shapes.Count);
    }

    [Fact]
    public void ShapesAndBodiesRejectStaleAndForeignOwnership()
    {
        using var a = new PhysicsWorld2D();
        using var b = new PhysicsWorld2D();
        var body = a.CreateBody(new() { Type = BodyType2D.Dynamic });
        Assert.Throws<ArgumentException>(() => b.DestroyBody(body));
        Assert.Throws<ArgumentOutOfRangeException>(() => body.AddShape(new CircleShape2D(float.NaN)));
        Assert.Throws<ArgumentException>(() => body.AddShape(new SegmentShape2D(Vector2.Zero, Vector2.One)));
        Assert.Empty(body.Shapes);
        var shape = body.AddShape(new CircleShape2D(1), new ShapeSettings2D { Density = 2, Friction = .2f, Restitution = .3f });
        Assert.InRange(body.Mass, 6.2f, 6.4f);
        Assert.Equal(.2f, shape.Settings.Friction);
        Assert.Throws<ArgumentException>(() => b.DestroyShape(shape));
        body.Destroy();
        var replacement = a.CreateBody(new());
        Assert.True(replacement.IsAlive);
        Assert.False(shape.IsAlive);
        Assert.False(body.IsAlive);
        Assert.Throws<InvalidOperationException>(() => body.Teleport(Vector2.Zero, 0));
        Assert.Throws<InvalidOperationException>(() => shape.Destroy());
        a.Dispose();
        Assert.False(replacement.IsAlive);
    }

    [Fact]
    public void KinematicVelocityAndDynamicForcesUseTheNativeSolver()
    {
        using var world = new PhysicsWorld2D(new() { Gravity = Vector2.Zero });
        var kinematic = world.CreateBody(new() { Type = BodyType2D.Kinematic, LinearVelocity = new(2, 0) });
        kinematic.AddShape(new BoxShape2D(1, 1));
        var body = world.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(0, 5), FixedRotation = true, Bullet = true });
        body.AddShape(new BoxShape2D(1, 1));
        body.IsAwake = false;
        Assert.False(body.IsAwake);
        body.ApplyImpulse(new(1, 0));
        Assert.True(body.IsAwake);
        body.ApplyForce(new(6, 0));
        for (int i = 0; i < 30; i++) world.Step(1f / 60);
        Assert.InRange(kinematic.Position.X, .99f, 1.01f);
        Assert.InRange(body.Position.X, .53f, .56f);
        Assert.InRange(body.LinearVelocity.X, 1.09f, 1.11f);
        Assert.Equal(0, body.AngularVelocity);
    }

    [Fact]
    public void QueriesSortHitsFilterSensorsDistinguishBoundsAndExcludeInitialOverlap()
    {
        using var world = new PhysicsWorld2D();
        var far = world.CreateBody(new() { Position = new(8, 0) });
        var near = world.CreateBody(new() { Position = new(4, 0) });
        var sensor = world.CreateBody(new() { Position = new(2, 0) });
        far.AddShape(new BoxShape2D(1, 1));
        var nearShape = near.AddShape(new CircleShape2D(1));
        var trigger = sensor.AddShape(new CircleShape2D(.4f), new ShapeSettings2D { IsSensor = true });
        PhysicsHit2D[] hits = new PhysicsHit2D[1];
        Assert.True(world.RaycastClosest(Vector2.Zero, new(10, 0), out var first));
        Assert.Same(nearShape, first.Shape);
        Assert.InRange(first.Fraction, .299f, .301f);
        Assert.Equal(new(1, true), world.Raycast(Vector2.Zero, new(10, 0), hits));
        Assert.Same(nearShape, hits[0].Shape);
        Assert.True(world.RaycastClosest(Vector2.Zero, new(10, 0), out var withSensor, new QueryFilter2D { IncludeSensors = true }));
        Assert.Same(trigger, withSensor.Shape);
        Assert.True(world.RaycastClosest(new(4, 0), new(10, 0), out var outside));
        Assert.Same(far, outside.Body);
        Assert.Equal(new(1, false), world.ShapeCast(new CircleShape2D(.25f), new(4, 0), 0, new(6, 0), hits));
        Assert.Same(far, hits[0].Body);
        Assert.InRange(hits[0].Fraction, .53f, .55f);

        PhysicsShape2D[] overlaps = new PhysicsShape2D[4];
        Assert.Equal(1, world.OverlapBounds(new(new(4.85f, .85f), new(4.9f, .9f)), overlaps).Count);
        Assert.Equal(0, world.OverlapShape(new CircleShape2D(.05f), new(4.9f, .9f), 0, overlaps).Count);
        Assert.Equal(1, world.OverlapShape(new CircleShape2D(.2f), new(4, 0), 0, overlaps).Count);
        Assert.Equal(0, world.OverlapShape(new CircleShape2D(.2f), new(4, 0), 0, overlaps, new QueryFilter2D { Mask = 2 }).Count);
    }

    [Fact]
    public void NativeContactsAndSensorsReportRemovedEndpointWithoutReusingIt()
    {
        using var world = new PhysicsWorld2D(new() { Gravity = Vector2.Zero });
        var solid = world.CreateBody(new());
        var rock = solid.AddShape(new BoxShape2D(3, 3));
        var trigger = world.CreateBody(new() { Position = new(4, 0) }).AddShape(new BoxShape2D(3, 3), new ShapeSettings2D { IsSensor = true });
        var body = world.CreateBody(new() { Type = BodyType2D.Dynamic });
        var visitor = body.AddShape(new CircleShape2D(.4f));
        var reported = new List<PhysicsEvent2D>();
        world.Event += reported.Add;
        world.Step(1f / 60);
        Assert.Contains(reported, e => e.Kind == PhysicsEventKind2D.ContactBegin && (e.A == rock || e.B == rock));
        rock.Destroy();
        body.Teleport(new(4, 0), 0);
        for (int i = 0; i < 2; i++) world.Step(1f / 60);
        Assert.Contains(reported, e => e.Kind == PhysicsEventKind2D.ContactEnd && (e.A == rock || e.B == rock));
        Assert.Contains(reported, e => e.Kind == PhysicsEventKind2D.SensorBegin && e.A == trigger && e.B == visitor);
        Assert.InRange(body.Position.X, 3.99f, 4.01f);
        body.Destroy();
        var replacement = world.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(10, 0) });
        replacement.AddShape(new CircleShape2D(.4f));
        for (int i = 0; i < 2; i++) world.Step(1f / 60);
        Assert.Contains(reported, e => e.Kind == PhysicsEventKind2D.SensorEnd && e.A == trigger && e.B == visitor && !e.B.IsAlive);
    }
    [Fact]
    public void NativeGroupsOverrideMasksAndContinuousMotionStopsAtThinWalls()
    {
        using var world = new PhysicsWorld2D(new() { Gravity = Vector2.Zero });
        var wall = world.CreateBody(new() { Position = new(0, 0) });
        wall.AddShape(new BoxShape2D(.12f, 2), new ShapeSettings2D { Filter = new() { Category = 4, Mask = 0, Group = 3 } });
        var ignore = world.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(-2, .5f), LinearVelocity = new(300, 0), Bullet = true });
        ignore.AddShape(new CircleShape2D(.14f), new ShapeSettings2D { Filter = new() { Mask = 0, Group = -3 } });
        var hit = world.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(-2, -.5f), LinearVelocity = new(300, 0), Bullet = true });
        hit.AddShape(new CircleShape2D(.14f), new ShapeSettings2D { Filter = new() { Mask = 0, Group = 3 } });
        world.Step(1f / 60);
        Assert.True(ignore.Position.X > 1);
        Assert.InRange(hit.Position.X, -.25f, -.10f);
    }

    [Fact]
    public void ConvexPolygonUsesLocalOffsetAndRotationAndRejectsConcavity()
    {
        using var world = new PhysicsWorld2D();
        var body = world.CreateBody(new() { Position = new(4, 0) });
        var polygon = new PolygonShape2D([new(-1, -.25f), new(-1, .25f), new(1, .25f), new(1, -.25f)])
        {
            Offset = Vector2.UnitX,
            Rotation = MathF.PI / 2
        };
        var shape = body.AddShape(polygon);
        Assert.True(world.RaycastClosest(Vector2.Zero, new(10, 0), out var hit));
        Assert.Same(shape, hit.Shape);
        Assert.InRange(hit.Point.X, 4.74f, 4.76f);
        Assert.Throws<ArgumentException>(() => new PolygonShape2D(
            [new(-1, -1), new(1, -1), Vector2.Zero, new(1, 1), new(-1, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PolygonShape2D(new Vector2[9]));
        Assert.Single(body.Shapes);
    }

}
