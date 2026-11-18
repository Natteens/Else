using System.Numerics;

namespace Else;

public sealed class Rigidbody2D : Component
{
    public BodyType2D Type = BodyType2D.Dynamic;
    public Vector2 InitialLinearVelocity;
    public float InitialAngularVelocity;
    public float GravityScale = 1;
    public float LinearDamping;
    public float AngularDamping;
    public bool FixedRotation;
    public bool AllowSleep = true;
    public bool Bullet;

    public PhysicsBody2D? Body { get; internal set; }

    public void Teleport(Vector2 position, float rotation) =>
        (Body ?? throw new InvalidOperationException("The rigidbody has not reached a physics boundary.")).Teleport(position, rotation);

    internal BodyDefinition2D Definition(SolverPose pose) => new()
    {
        Type = Type, Position = pose.Position, Rotation = pose.Rotation,
        LinearVelocity = InitialLinearVelocity, AngularVelocity = InitialAngularVelocity,
        GravityScale = GravityScale, LinearDamping = LinearDamping, AngularDamping = AngularDamping,
        FixedRotation = FixedRotation, AllowSleep = AllowSleep, Bullet = Bullet
    };
}

public abstract class Collider2D : Component
{
    public Vector2 Offset;
    public float Rotation;
    public float Density = 1;
    public float Friction = .6f;
    public float Restitution;
    public ulong Category = 1;
    public ulong Mask = ulong.MaxValue;
    public int Group;
    public bool IsSensor;
    public bool ContactEvents = true;
    public bool SensorEvents = true;
    public bool HitEvents;

    public ShapeSettings2D Settings
    {
        get => new()
        {
            Density = Density, Friction = Friction, Restitution = Restitution,
            Filter = new() { Category = Category, Mask = Mask, Group = Group },
            IsSensor = IsSensor, ContactEvents = ContactEvents, SensorEvents = SensorEvents, HitEvents = HitEvents
        };
        set
        {
            Density = value.Density;
            Friction = value.Friction;
            Restitution = value.Restitution;
            Category = value.Filter.Category;
            Mask = value.Filter.Mask;
            Group = value.Filter.Group;
            IsSensor = value.IsSensor;
            ContactEvents = value.ContactEvents;
            SensorEvents = value.SensorEvents;
            HitEvents = value.HitEvents;
        }
    }

    public PhysicsShape2D? Shape { get; internal set; }
    internal abstract ShapeGeometry2D Geometry { get; }
}

public sealed class BoxCollider2D : Collider2D
{
    public Vector2 Size = Vector2.One;
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Box, Offset, Rotation, Size);
}
public sealed class CircleCollider2D : Collider2D
{
    public float Radius = .5f;
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Circle, Offset, Rotation, Radius: Radius);
}
public sealed class CapsuleCollider2D : Collider2D
{
    public Vector2 Start = new(0, -.5f);
    public Vector2 End = new(0, .5f);
    public float Radius = .5f;
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Capsule, Offset, Rotation, Start, End, Radius);
}
public sealed class PolygonCollider2D : Collider2D
{
    public Vector2[] Vertices = [new(-.5f, -.5f), new(.5f, -.5f), new(0, .5f)];
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Polygon, Offset, Rotation, Points: Vertices);
}
public sealed class SegmentCollider2D : Collider2D
{
    public Vector2 Start = new(-.5f, 0);
    public Vector2 End = new(.5f, 0);
    internal override ShapeGeometry2D Geometry => new(ShapeKind2D.Segment, Offset, Rotation, Start, End);
}

internal static class PhysicsTransform2D
{
    public static SolverPose Read(GameObject obj)
    {
        var transform = obj.Transform;
        var rotation = transform.Rotation;
        if (transform.Parent is not null || transform.Scale != Vector3.One ||
            MathF.Abs(rotation.X) > 1e-5f || MathF.Abs(rotation.Y) > 1e-5f)
            throw new InvalidOperationException($"Physics object '{obj.Name}' requires a parentless transform, unit scale and rotation about Z. Put visual hierarchy below the body.");
        var position = new Vector2(transform.Position.X, transform.Position.Y);
        PhysicsValidation.Finite(position);
        return new(position, MathF.Atan2(2 * rotation.W * rotation.Z, 1 - 2 * rotation.Z * rotation.Z));
    }

    public static void Write(Transform transform, SolverPose pose)
    {
        transform.Position = new(pose.Position, transform.Position.Z);
        transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, pose.Rotation);
    }
}
