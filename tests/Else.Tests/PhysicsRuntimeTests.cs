using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class PhysicsRuntimeTests
{
    [Fact]
    public void SceneRoundTripUsesOneBodyPerObjectAndKeepsAuthoringDefaults()
    {
        using var original = new World();
        var entity = original.CreateGameObject("Authored compound");
        entity.Transform.Position = new(1, 4, 12);
        var circle = entity.AddComponent(new CircleCollider2D { Radius = .7f, Offset = new(.5f, 0) });
        circle.Settings = new() { Density = 3, Filter = new() { Category = 8, Mask = 7, Group = -2 } };
        entity.AddComponent<Rigidbody2D>();
        entity.AddComponent<BoxCollider2D>();
        var registry = new ComponentRegistry();
        registry.RegisterPhysics();
        var scene = SceneSerializer.Capture(original, registry, "Physics");
        scene.Data.Objects[0].Components[0].Values.Remove("SensorEvents");
        scene.Data.Objects[0].Components[0].Values.Remove("Friction");
        using var world = new World();
        SceneSerializer.InstantiateInto(world, scene, registry);

        var loaded = world.Objects[0];
        var rigidbody = loaded.GetComponent<Rigidbody2D>()!;
        var collider = loaded.GetComponent<CircleCollider2D>()!;
        Assert.Null(rigidbody.Body);
        Assert.Equal(8UL, collider.Settings.Filter.Category);
        Assert.Equal(-2, collider.Settings.Filter.Group);
        Assert.Equal(.7f, collider.Radius);
        Assert.True(collider.SensorEvents);
        Assert.Equal(.6f, collider.Friction);
        Assert.Equal(1, rigidbody.GravityScale);
        world.FixedUpdate();
        Assert.Same(rigidbody.Body, collider.Shape!.Body);
        Assert.Equal(2, rigidbody.Body!.Shapes.Count);
        Assert.Equal(12, loaded.Transform.Position.Z);
        Assert.True(loaded.Transform.Position.Y < 4);
        Assert.Throws<InvalidOperationException>(() => world.Physics.Step(1f / 60));

        rigidbody.Teleport(new(7, 8), .25f);
        Assert.Equal(new Vector3(7, 8, 12), loaded.Transform.Position);
        loaded.Transform.Position = new(32, 32, 12);
        world.FixedUpdate();
        Assert.InRange(loaded.Transform.Position.X, 6.99f, 7.01f);
    }

    [Fact]
    public void DisabledBodiesRetainMotionAndColliderRemovalReconciles()
    {
        using var world = new World();
        world.ConfigurePhysics(new() { Gravity = Vector2.Zero });
        var entity = world.CreateGameObject("Mover");
        var collider = entity.AddComponent<CircleCollider2D>();
        var rigidbody = entity.AddComponent(new Rigidbody2D { InitialLinearVelocity = new(3, 0) });
        world.FixedUpdate();
        var body = rigidbody.Body!;
        var shape = collider.Shape!;
        rigidbody.Enabled = false;
        world.FixedUpdate();
        Assert.False(body.Enabled);
        Assert.True(body.IsAlive);
        Assert.Equal(new Vector2(3, 0), body.LinearVelocity);
        Assert.False(world.Physics.RaycastClosest(new(-2,0), new(2,0), out _));
        rigidbody.Enabled = true;
        world.FixedUpdate();
        Assert.Same(body, rigidbody.Body);
        Assert.Equal(new Vector2(3, 0), body.LinearVelocity);
        Assert.True(world.Physics.RaycastClosest(new(-2,0), new(2,0), out _));

        entity.RemoveComponent(collider);
        world.FixedUpdate();
        Assert.False(shape.IsAlive);
        Assert.Empty(body.Shapes);
        entity.Destroy();
        world.FixedUpdate();
        Assert.False(body.IsAlive);
    }

    [Fact]
    public void ColliderOnlyBodiesAreStaticAndInvalidTransformOrDuplicatesAreReported()
    {
        using var world = new World();
        var parent = world.CreateGameObject("Inactive parent");
        parent.Active = false;
        var obj = world.CreateGameObject("Invalid child");
        obj.Transform.Parent = parent.Transform;
        var collider = obj.AddComponent<BoxCollider2D>();
        world.FixedUpdate();
        Assert.Null(collider.Shape);
        parent.Active = true;
        Assert.Contains("parentless", Assert.Throws<InvalidOperationException>(() => world.FixedUpdate()).Message);
        obj.Transform.Parent = null;
        world.FixedUpdate();
        Assert.Equal(BodyType2D.Static, collider.Shape!.Body.Type);
        obj.AddComponent<Rigidbody2D>();
        obj.AddComponent<Rigidbody2D>();
        Assert.Contains("more than one", Assert.Throws<InvalidOperationException>(() => world.FixedUpdate()).Message);
    }

    [Fact]
    public void StructuralChangesFromPhysicsEventsAreDeferredAndShareProceduralContacts()
    {
        using var world = new World();
        var authored = world.CreateGameObject("Authored solid");
        var collider = authored.AddComponent<BoxCollider2D>();
        var simulation = world.Physics;
        var procedural = simulation.CreateBody(new() { Type = BodyType2D.Dynamic });
        var other = procedural.AddShape(new CircleShape2D(.25f));
        bool seen = false;
        simulation.Event += item =>
        {
            if (item.Kind != PhysicsEventKind2D.ContactBegin) return;
            Assert.Contains(other, new[] { item.A, item.B });
            authored.RemoveComponent(collider);
            Assert.Same(collider, authored.GetComponent<BoxCollider2D>());
            Assert.True(collider.Shape!.IsAlive);
            seen = true;
        };
        world.FixedUpdate();
        Assert.True(seen);
        Assert.Null(authored.GetComponent<BoxCollider2D>());
        Assert.Null(collider.Shape);
        Assert.True(other.IsAlive);
    }

    [Fact]
    public void AutomaticStepsFollowFixedTimeEvenWithoutPresentation()
    {
        var game = new ClockGame();
        var backend = new Headless();
        new Application().Run(new() { FixedDeltaTime = .05f, MaxFixedSteps = 2 }, game,
            new(backend, backend, backend), new Clock());
        Assert.Equal(new ulong[] { 0, 2, 2, 2, 4 }, game.Steps);
        Assert.Equal(4, game.FixedCallbacks);
        Assert.Equal(new[] { 0f, .1f, .1f, .1f, .2f }, game.CharacterX);
        Assert.Equal(0, backend.Presentations);
    }

    [Fact]
    public void DiagnosticsUseTheDebugSinkAndRespectItsBudget()
    {
        using var world = new World();
        var physics = world.Physics;
        var circle = new CircleShape2D(.5f);
        for (int i = 0; i < 1400; i++)
            physics.CreateBody(new() { Position = new(i % 40, i / 40) }).AddShape(circle);
        var view = new View2D(Vector2.Zero, new(200, 200), 10);
        physics.DrawDebug(world.Debug);
        Assert.True(world.Debug.Prepare(view).IsEmpty);
        physics.DebugEnabled = true;
        physics.DrawDebug(world.Debug);
        var vertices = world.Debug.Prepare(view).Length;
        Assert.InRange(vertices, 3, DebugDrawCommands.MaxVertices);
        Assert.True(world.Debug.DroppedCommands > 0);
    }

    private sealed class Clock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => 8;
        public override long GetTimestamp() => _ticks++;
    }

    public sealed class FixedCounter : Component
    {
        public int Count;
        private void FixedUpdate() => Count++;
    }

    private sealed class ClockGame : IGame
    {
        private PhysicsWorld2D _physics = null!;
        private FixedCounter _counter = null!;
        private CharacterMotor2D _motor = null!;
        public List<ulong> Steps { get; } = [];
        public List<float> CharacterX { get; } = [];
        public int FixedCallbacks => _counter.Count;
        public void Initialize(World world, InputContext input)
        {
            _physics = world.Physics;
            _counter = world.CreateGameObject("Fixed").AddComponent<FixedCounter>();
            _motor = world.CreateGameObject("Motor").AddComponent<CharacterMotor2D>();
            _motor.Velocity = Vector2.UnitX;
        }
        public void Update(FrameTime time)
        {
            Steps.Add(_physics.StepCount);
            CharacterX.Add(MathF.Round(_motor.Position.X, 4));
            if (time.FrameNumber == 2) Time.TimeScale = 0;
            if (time.FrameNumber == 4) Time.TimeScale = 1;
        }
        public void Shutdown() { }
    }

    private sealed class Headless : IRuntimeHost, IRenderSurface, IGraphicsDevice
    {
        private int _frame;
        public int Presentations;
        public bool ShouldClose => _frame >= 6;
        public bool Focused => false;
        public Vector2 LogicalSize => Vector2.Zero;
        public Vector2 DrawingSize => Vector2.Zero;
        public Vector2 DrawableSize => Vector2.Zero;
        public void Open(ApplicationSettings settings) { }
        public void Open() { }
        public void Close() { }
        public void Attach() { }
        public void Detach() { }
        public void PumpEvents() => _frame++;
        public bool TryBeginFrame() => false;
        public void Present() => Presentations++;
        public bool IsDown(Key key) => false;
        public bool IsDown(int pad, GamepadButton button) => false;
        public float ReadAxis(int pad, GamepadAxis axis) => 0;
        public GraphicsTextureHandle UploadTexture(int width, int height, ReadOnlySpan<byte> rgba, TextureSampling sampling) => throw new NotSupportedException();
        public void ReleaseTexture(GraphicsTextureHandle resource) => throw new NotSupportedException();
        public void Clear(Color32 color) => throw new NotSupportedException();
        public void DrawSprite(GraphicsTextureHandle resource, in SpriteQuad quad, Color32 tint) => throw new NotSupportedException();
        public void FillRectangle(Vector2 position, Vector2 size, Color32 color) => throw new NotSupportedException();
    }
}
