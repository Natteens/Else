using System.Numerics;

namespace Else;

/// <summary>An opaque runtime body handle. Reference identity is never recycled by Else.</summary>
public sealed class PhysicsBody2D
{
    internal readonly List<PhysicsShape2D> MutableShapes = [];
    internal readonly ulong Key;
    private BodyDefinition2D _definition;
    private SolverMotion _suspendedMotion;
    private bool _wasAwake;

    internal PhysicsBody2D(PhysicsWorld2D world, ulong key, BodyDefinition2D definition, GameObject? gameObject)
    {
        World = world;
        Key = key;
        _definition = definition;
        GameObject = gameObject;
        Shapes = MutableShapes.AsReadOnly();
    }

    public PhysicsWorld2D World { get; }
    public GameObject? GameObject { get; private set; }
    public bool IsAlive { get; private set; } = true;
    public bool Enabled { get; private set; } = true;
    public IReadOnlyList<PhysicsShape2D> Shapes { get; }
    public BodyType2D Type => _definition.Type;
    public Vector2 Position => Pose.Position;
    public float Rotation => Pose.Rotation;
    public Vector2 CenterOfMass => Solver.Center(Key);
    public float Mass => Solver.Mass(Key);
    public bool IsAwake
    {
        get { var solver = Solver; return Enabled ? solver.IsAwake(Key) : _wasAwake; }
        set { var solver = Solver; if (Enabled) solver.SetAwake(Key, value); else _wasAwake = value; }
    }

    public Vector2 LinearVelocity
    {
        get => Motion.Linear;
        set { PhysicsValidation.Finite(value); Motion = Motion with { Linear = value }; }
    }

    public float AngularVelocity
    {
        get => Motion.Angular;
        set { PhysicsValidation.Finite(value); Motion = Motion with { Angular = value }; }
    }

    public float GravityScale { get => _definition.GravityScale; set => Configure(_definition with { GravityScale = value }); }
    public float LinearDamping { get => _definition.LinearDamping; set => Configure(_definition with { LinearDamping = value }); }
    public float AngularDamping { get => _definition.AngularDamping; set => Configure(_definition with { AngularDamping = value }); }
    public bool FixedRotation { get => _definition.FixedRotation; set => Configure(_definition with { FixedRotation = value }); }
    public bool AllowSleep { get => _definition.AllowSleep; set => Configure(_definition with { AllowSleep = value }); }
    public bool Bullet { get => _definition.Bullet; set => Configure(_definition with { Bullet = value }); }

    public PhysicsShape2D AddShape(ShapeDefinition2D shape, ShapeSettings2D? settings = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return World.AddShape(this, shape.Geometry, settings ?? new(), null);
    }

    public void Destroy() => World.DestroyBody(this);

    public void Teleport(Vector2 position, float rotation)
    {
        PhysicsValidation.Finite(position);
        PhysicsValidation.Finite(rotation);
        Solver.Teleport(Key, new(position, rotation));
        if (Type == BodyType2D.Dynamic && Enabled) IsAwake = true;
        if (GameObject is { } obj) PhysicsTransform2D.Write(obj.Transform, new(position, rotation));
    }

    public void ApplyForce(Vector2 force, bool wake = true)
    {
        PhysicsValidation.Finite(force);
        var solver = Solver;
        if (Enabled) solver.ApplyForce(Key, force, impulse: false, wake);
    }

    public void ApplyImpulse(Vector2 impulse, bool wake = true)
    {
        PhysicsValidation.Finite(impulse);
        var solver = Solver;
        if (Enabled) solver.ApplyForce(Key, impulse, impulse: true, wake);
    }

    private SolverMotion Motion
    {
        get { var solver = Solver; return Enabled ? solver.Motion(Key) : _suspendedMotion; }
        set { var solver = Solver; if (Enabled) solver.SetMotion(Key, value); else _suspendedMotion = value; }
    }

    internal SolverPose Pose => Solver.Pose(Key);
    internal IPhysicsSolver2D Solver => World.Access(this);

    internal void Configure(BodyDefinition2D definition)
    {
        var solver = Solver;
        definition = definition with { Position = default, Rotation = 0, LinearVelocity = default, AngularVelocity = 0 };
        var previous = _definition with { Position = default, Rotation = 0, LinearVelocity = default, AngularVelocity = 0 };
        if (definition == previous) return;
        definition.Validate();
        if (definition.Type == BodyType2D.Dynamic)
        {
            foreach (var shape in MutableShapes)
                if (shape.Geometry.Kind == ShapeKind2D.Segment)
                    throw new InvalidOperationException("A body with segments cannot become dynamic.");
        }
        solver.ConfigureBody(Key, definition);
        _definition = definition;
    }

    internal void SetInitialMotion(BodyDefinition2D definition) =>
        Solver.SetMotion(Key, new(definition.LinearVelocity, definition.AngularVelocity));

    internal void SetEnabled(bool enabled)
    {
        if (enabled == Enabled) return;
        var solver = Solver;
        if (enabled)
        {
            solver.SetEnabled(Key, true);
            solver.SetMotion(Key, _suspendedMotion);
            if (Type == BodyType2D.Dynamic) solver.SetAwake(Key, _wasAwake);
        }
        else
        {
            _suspendedMotion = solver.Motion(Key);
            _wasAwake = solver.IsAwake(Key);
            solver.SetEnabled(Key, false);
        }
        Enabled = enabled;
    }

    internal void Detach()
    {
        IsAlive = false;
        GameObject = null;
    }
}

public sealed class PhysicsShape2D
{
    internal PhysicsShape2D(PhysicsBody2D body, ulong key, ShapeGeometry2D geometry, ShapeSettings2D settings, Collider2D? collider)
    {
        Body = body;
        Key = key;
        Geometry = geometry;
        Settings = settings;
        Collider = collider;
    }
    internal ulong Key { get; }
    internal ShapeGeometry2D Geometry { get; }
    public PhysicsBody2D Body { get; }
    public Collider2D? Collider { get; private set; }
    public ShapeSettings2D Settings { get; }
    public bool IsAlive { get; private set; } = true;
    public Bounds2D Bounds => IsAlive ? Body.Solver.Bounds(Key) : throw new InvalidOperationException("The physics shape has been destroyed.");
    public void Destroy() => Body.World.DestroyShape(this);
    internal void DestroyIfAlive() { if (IsAlive) Destroy(); }
    internal void Detach()
    {
        IsAlive = false;
        if (Collider is { } collider && ReferenceEquals(collider.Shape, this)) collider.Shape = null;
        Collider = null;
    }
}
