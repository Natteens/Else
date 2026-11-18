using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class CharacterMoverTests
{
    [Fact]
    public void SweptMovementStopsAtThinWallAndPassesSensor()
    {
        using var space = new PhysicsWorld2D();
        space.CreateBody(new() { Position = new(2, 1) }).AddShape(new BoxShape2D(.2f, 4), new ShapeSettings2D { IsSensor = true });
        space.CreateBody(new() { Position = new(5, 1) }).AddShape(new BoxShape2D(.05f, 4));
        var result = space.MoveCharacter(new(0, 1), new(20, 0));
        Assert.InRange(result.Position.X, 4.5f, 4.65f);
        Assert.True(result.WallNormal.X < -.9f);
    }

    [Fact]
    public void FlatGroundLandingDepartureAndWallSlideUseActualGeometry()
    {
        using var space = new PhysicsWorld2D();
        var ground = space.CreateBody(new() { Position = new(0, -.5f) }).AddShape(new BoxShape2D(6, 1));
        space.CreateBody(new() { Position = new(-3.1f, 1.5f) }).AddShape(new BoxShape2D(.2f, 3));
        var fall = space.MoveCharacter(new(0, 4), new(0, -8));
        Assert.Same(ground, fall.GroundShape);
        Assert.InRange(fall.Position.Y, .78f, .82f);
        var along = space.MoveCharacter(fall.Position, new(2, 0));
        Assert.True(along.IsGrounded);
        Assert.InRange(along.Position.Y, .78f, .82f);
        var ledge = space.MoveCharacter(along.Position, new(2, 0));
        Assert.False(ledge.IsGrounded);
        var jump = space.MoveCharacter(along.Position, new(0, .09f));
        Assert.False(jump.IsGrounded);
        var slide = space.MoveCharacter(new(-2, 2), new(-2, -.5f));
        Assert.InRange(slide.Position.X, -2.62f, -2.57f);
        Assert.InRange(slide.Position.Y, 1.48f, 1.52f);
        Assert.True(slide.WallNormal.X > .9f);
    }

    [Fact]
    public void WalkableSlopeTransitionsAndSteepSurfaceDoesNotGround()
    {
        using var space = new PhysicsWorld2D();
        space.CreateBody(new()).AddShape(new SegmentShape2D(new(-4, 0), Vector2.Zero));
        space.CreateBody(new()).AddShape(new SegmentShape2D(Vector2.Zero, new(4, 2)));
        space.CreateBody(new()).AddShape(new SegmentShape2D(new(4, 2), new(6, 2)));
        var pose = new Vector2(-1, .8f);
        CharacterMoveResult2D motion = default;
        for (int i = 0; i < 30; i++)
        {
            motion = space.MoveCharacter(pose, new(.2f, -.01f));
            pose = motion.Position;
        }
        Assert.InRange(pose.X, 3.8f, 5);
        Assert.True(motion.IsGrounded);
        Assert.True(pose.Y > 2.65f);
        for (int i = 0; i < 34; i++) pose = space.MoveCharacter(pose, new(-.2f, -.01f)).Position;
        Assert.InRange(pose.Y, .78f, .84f);

        using var steep = new PhysicsWorld2D();
        steep.CreateBody(new()).AddShape(new SegmentShape2D(Vector2.Zero, new(1, 3)));
        var against = steep.MoveCharacter(new(-1, 1.3f), new(2, -.05f));
        Assert.False(against.IsGrounded);
        Assert.InRange(against.Position.Y, 1.08f, 1.31f);
    }

    [Fact]
    public void ResizeKeepsFeetAndRejectsLowCeiling()
    {
        using var space = new PhysicsWorld2D();
        var settings = new CharacterMoveSettings2D();
        var roof = space.CreateBody(new() { Position = new(0, 1.55f) }).AddShape(new BoxShape2D(3, .4f));
        Assert.True(space.TryResizeCharacter(new(0, .8f), settings, 1, out var crouch));
        Assert.Equal(.5f, crouch.Y, 4);
        Assert.False(space.TryResizeCharacter(crouch, settings with { Height = 1 }, 1.6f, out var blocked));
        Assert.Equal(crouch, blocked);
        roof.Destroy();
        Assert.True(space.TryResizeCharacter(crouch, settings with { Height = 1 }, 1.6f, out var standing));
        Assert.Equal(.8f, standing.Y, 4);
    }

    [Fact]
    public void RecoversOverlapStopsOnCeilingsAndCapsPlaneOverflow()
    {
        using var space = new PhysicsWorld2D();
        space.CreateBody(new() { Position = new(0, -.5f) }).AddShape(new BoxShape2D(5, 1));
        var recovered = space.MoveCharacter(new(0, .65f), Vector2.Zero);
        Assert.InRange(recovered.Position.Y, .78f, .81f);
        Assert.True(recovered.IsGrounded);
        var oneSolve = space.MoveCharacter(new(0, .65f), Vector2.Zero, new CharacterMoveSettings2D { MaxIterations = 1 });
        Assert.False(oneSolve.Limited);
        Assert.InRange(oneSolve.Position.Y, .78f, .81f);
        space.CreateBody(new() { Position = new(0, 2.5f) }).AddShape(new BoxShape2D(5, .5f));
        var hit = space.MoveCharacter(recovered.Position, new(0, 3));
        Assert.InRange(hit.Position.Y, 1.43f, 1.47f);
        Assert.True(hit.CeilingNormal.Y < -.9f);
        space.CreateBody(new() { Position = new(0, -.5f) }).AddShape(new BoxShape2D(5, 1));
        var limited = space.MoveCharacter(new(0, .795f), new(1, 0), new CharacterMoveSettings2D { MaxPlanes = 1 });
        Assert.True(limited.Limited);
        Assert.Equal(0, limited.Displacement.X);
        Assert.Throws<ArgumentOutOfRangeException>(() => space.MoveCharacter(Vector2.Zero, Vector2.One, new CharacterMoveSettings2D { Radius = .01f }));
    }

    [Fact]
    public void MotorCarriesOnKinematicPlatformAndStopsAfterItsRemoval()
    {
        using var world = new World();
        var physics = world.Physics;
        var platform = physics.CreateBody(new() { Type = BodyType2D.Kinematic, LinearVelocity = new(2, 0) });
        platform.AddShape(new BoxShape2D(6, 1));
        var character = world.CreateGameObject("Character");
        character.Transform.Position = new(0, 1.3f, 5);
        var motor = character.AddComponent<CharacterMotor2D>();
        world.FixedUpdate();
        Assert.Same(platform, motor.Support);
        for (int i = 0; i < 30; i++) world.FixedUpdate();
        Assert.InRange(motor.Position.X, .98f, 1.02f);
        Assert.InRange(motor.ActualVelocity.X, 1.95f, 2.05f);
        Assert.Equal(5, character.Transform.Position.Z);
        platform.Destroy();
        world.FixedUpdate();
        Assert.Null(motor.Support);
        Assert.InRange(motor.Position.X, .98f, 1.02f);
        motor.Enabled = false;
        motor.Velocity = Vector2.UnitX;
        world.FixedUpdate();
        Assert.InRange(motor.Position.X, .98f, 1.02f);
    }

    [Fact]
    public void DynamicBodiesBlockWithoutBeingPushedAndSensorsCanBeQueried()
    {
        using var world = new PhysicsWorld2D();
        var obstacle = world.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(3, 1) });
        obstacle.AddShape(new BoxShape2D(1, 3), new ShapeSettings2D { Filter = new() { Category = 4 } });
        var sensor = world.CreateBody(new() { Position = new(1, 1) }).AddShape(new BoxShape2D(1, 2),
            new ShapeSettings2D { IsSensor = true });
        Assert.InRange(world.MoveCharacter(new(0, 1), new(8, 0)).Position.X, 2.08f, 2.12f);
        Assert.Equal(new Vector2(3, 1), obstacle.Position);
        Assert.Equal(Vector2.Zero, obstacle.LinearVelocity);
        Assert.Equal(new Vector2(8, 1), world.MoveCharacter(new(0, 1), new(8, 0),
            new CharacterMoveSettings2D { Mask = 1 }).Position);
        PhysicsShape2D[] hits = new PhysicsShape2D[1];
        Assert.Equal(1, world.OverlapCharacterSensors(new(1, 1), hits).Count);
        Assert.Same(sensor, hits[0]);
    }

    [Fact]
    public void CornerClipsBothPlanesAndIterationCapStopsAtSweptPose()
    {
        using var world = new PhysicsWorld2D();
        world.CreateBody(new() { Position = new(2.25f, 2) }).AddShape(new BoxShape2D(.5f, 6));
        world.CreateBody(new() { Position = new(0, 3.5f) }).AddShape(new BoxShape2D(5, 1));
        var start = new Vector2(0, 1);
        var motion = new Vector2(5, 6);
        var result = world.MoveCharacter(start, motion);
        Assert.InRange(result.Position.X, 1.58f, 1.62f);
        Assert.InRange(result.Position.Y, 2.18f, 2.22f);
        Assert.True(result.WallNormal.X < -.9f);
        Assert.True(result.CeilingNormal.Y < -.9f);
        var capped = world.MoveCharacter(start, motion, new CharacterMoveSettings2D { MaxIterations = 1 });
        Assert.True(capped.Limited);
        Assert.InRange(capped.Position.Y, 2.18f, 2.22f);
        Assert.True(capped.Position.X < result.Position.X);
    }

    [Fact]
    public void MotorSerializesConfigurationAndRejectsOtherPhysicalComponents()
    {
        using var source = new World();
        var player = source.CreateGameObject("Player");
        player.Transform.Position = new(2, 1, 3);
        var original = player.AddComponent(new CharacterMotor2D { Radius = .3f, Height = 1.3f, DebugEnabled = true });
        original.Velocity = new(4, 0);
        var registry = new ComponentRegistry();
        registry.RegisterPhysics();
        var scene = SceneSerializer.Capture(source, registry, "Motor");
        using var world = new World();
        SceneSerializer.InstantiateInto(world, scene, registry);
        var root = world.Objects[0];
        var motor = root.GetComponent<CharacterMotor2D>()!;
        Assert.Equal(.3f, motor.Radius);
        Assert.Equal(1.3f, motor.Height);
        Assert.Equal(Vector2.Zero, motor.Velocity);
        world.FixedUpdate();
        world.DrawPhysicsDiagnostics();
        Assert.False(world.Debug.Prepare(new View2D(Vector2.Zero, new(320, 180), 30)).IsEmpty);
        world.Debug.EndFrame();
        motor.DebugEnabled = false;
        world.DrawPhysicsDiagnostics();
        Assert.True(world.Debug.Prepare(new View2D(Vector2.Zero, new(320, 180), 30)).IsEmpty);
        root.Transform.Scale = new(2, 1, 1);
        Assert.Contains("unit scale", Assert.Throws<InvalidOperationException>(() => world.FixedUpdate()).Message);
        root.Transform.Scale = Vector3.One;
        root.AddComponent<BoxCollider2D>();
        Assert.Contains("no Rigidbody2D or Collider2D", Assert.Throws<InvalidOperationException>(() => world.FixedUpdate()).Message);
        root.RemoveComponent(motor);
        Assert.Throws<InvalidOperationException>(() => motor.Teleport(Vector2.Zero));
        world.FixedUpdate();
        Assert.NotNull(root.GetComponent<BoxCollider2D>()!.Shape);
    }

    [Fact]
    public void PlatformCarryRespectsWallAndStopsWhenDisabled()
    {
        using var world = new World();
        var deck = world.CreateGameObject("Deck");
        deck.AddComponent(new BoxCollider2D { Size = new(8, 1) });
        var player = world.CreateGameObject("Player");
        player.Transform.Position = new(0, 1.3f, 0);
        var motor = player.AddComponent<CharacterMotor2D>();
        var rigidbody = deck.AddComponent(new Rigidbody2D { Type = BodyType2D.Kinematic, InitialLinearVelocity = new(2, 0) });
        world.Physics.CreateBody(new() { Position = new(1.7f, 2) }).AddShape(new BoxShape2D(.4f, 4));
        for (int i = 0; i < 60; i++) world.FixedUpdate();
        Assert.Same(rigidbody.Body, motor.Support);
        Assert.InRange(motor.Position.X, 1.08f, 1.12f);
        Assert.InRange(motor.ActualVelocity.X, -.01f, .01f);
        rigidbody.Enabled = false;
        world.FixedUpdate();
        Assert.Null(motor.Support);
        Assert.InRange(motor.Position.X, 1.08f, 1.12f);
    }
}
