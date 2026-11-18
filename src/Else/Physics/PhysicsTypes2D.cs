using System.Numerics;

namespace Else;

public enum BodyType2D { Static, Kinematic, Dynamic }

public sealed record PhysicsSettings2D
{
    public Vector2 Gravity { get; init; } = new(0, -9.81f);
    public int Substeps { get; init; } = 4;
    public bool EnableSleeping { get; init; } = true;
    public bool EnableContinuous { get; init; } = true;
}

public readonly record struct BodyDefinition2D()
{
    public BodyType2D Type { get; init; }
    public Vector2 Position { get; init; }
    public float Rotation { get; init; }
    public Vector2 LinearVelocity { get; init; }
    public float AngularVelocity { get; init; }
    public float GravityScale { get; init; } = 1;
    public float LinearDamping { get; init; }
    public float AngularDamping { get; init; }
    public bool FixedRotation { get; init; }
    public bool AllowSleep { get; init; } = true;
    public bool Bullet { get; init; }

    internal void Validate()
    {
        if (!Enum.IsDefined(Type)) throw new ArgumentOutOfRangeException(nameof(Type));
        PhysicsValidation.Finite(Position);
        PhysicsValidation.Finite(LinearVelocity);
        PhysicsValidation.Finite(Rotation);
        PhysicsValidation.Finite(AngularVelocity);
        PhysicsValidation.Finite(GravityScale);
        PhysicsValidation.Nonnegative(LinearDamping);
        PhysicsValidation.Nonnegative(AngularDamping);
    }
}

[SerializableValue]
public record struct CollisionFilter2D()
{
    public ulong Category = 1;
    public ulong Mask = ulong.MaxValue;
    public int Group;
}

[SerializableValue]
public record struct ShapeSettings2D()
{
    public float Density = 1;
    public float Friction = .6f;
    public float Restitution;
    public CollisionFilter2D Filter = new();
    public bool IsSensor;
    public bool ContactEvents = true;
    public bool SensorEvents = true;
    public bool HitEvents;

    internal readonly void Validate()
    {
        PhysicsValidation.Nonnegative(Density);
        PhysicsValidation.Nonnegative(Friction);
        PhysicsValidation.Nonnegative(Restitution);
        if (Restitution > 1) throw new ArgumentOutOfRangeException(nameof(Restitution));
    }
}

public readonly record struct QueryFilter2D()
{
    public ulong Category { get; init; } = 1;
    public ulong Mask { get; init; } = ulong.MaxValue;
    public bool IncludeSensors { get; init; }
}

public readonly record struct Bounds2D(Vector2 Min, Vector2 Max);
public readonly record struct PhysicsHit2D(PhysicsShape2D Shape, Vector2 Point, Vector2 Normal, float Fraction)
{
    public PhysicsBody2D Body => Shape.Body;
    public GameObject? GameObject => Body.GameObject;
    public Collider2D? Collider => Shape.Collider;
}
public readonly record struct PhysicsQueryResult2D(int Count, bool Truncated);

public enum PhysicsEventKind2D { ContactBegin, ContactEnd, Hit, SensorBegin, SensorEnd }
public readonly record struct PhysicsEvent2D(PhysicsEventKind2D Kind, PhysicsShape2D A, PhysicsShape2D B,
    Vector2 Point = default, Vector2 Normal = default, float ApproachSpeed = 0);

internal static class PhysicsValidation
{
    internal static void Finite(Vector2 value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? name = null)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y)) throw new ArgumentOutOfRangeException(name);
    }

    internal static void Finite(float value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? name = null)
    {
        if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(name);
    }

    internal static void Nonnegative(float value, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(value))] string? name = null)
    {
        if (!float.IsFinite(value) || value < 0) throw new ArgumentOutOfRangeException(name);
    }
}
