using System.Numerics;

namespace Else;

public readonly record struct CharacterMoveSettings2D()
{
    public float Radius { get; init; } = .4f;
    public float Height { get; init; } = 1.6f;
    public float MaxSlopeRadians { get; init; } = MathF.PI / 4;
    public float GroundSnap { get; init; } = .12f;
    public ulong Category { get; init; } = 1;
    public ulong Mask { get; init; } = ulong.MaxValue;
    public int MaxIterations { get; init; } = 8;
    public int MaxPlanes { get; init; } = 16;

    internal void Validate()
    {
        PhysicsValidation.Finite(Radius);
        PhysicsValidation.Finite(Height);
        PhysicsValidation.Nonnegative(MaxSlopeRadians);
        PhysicsValidation.Nonnegative(GroundSnap);
        if (Radius <= .01f || Height - Radius * 2 < .01f || MaxSlopeRadians >= MathF.PI / 2 ||
            MaxIterations is < 1 or > 32 || MaxPlanes is < 1 or > 32)
            throw new ArgumentOutOfRangeException(nameof(CharacterMoveSettings2D),
                "Use a radius greater than 0.01 m, a capsule axis at least 0.01 m long, a slope below 90 degrees and budgets of 1–32.");
    }

    internal QueryFilter2D Filter => new() { Category = Category, Mask = Mask };
    internal float HalfAxis => Height * .5f - Radius;
}

public readonly record struct CharacterMoveResult2D(Vector2 Position, Vector2 Displacement, Vector2 ClippedMotion,
    Vector2 GroundNormal, Vector2 WallNormal, Vector2 CeilingNormal, PhysicsShape2D? GroundShape,
    bool Limited, int Casts, int PlaneQueries, int Planes, int SolverIterations, int FilteredCasts)
{
    public bool IsGrounded => GroundShape is not null;
    public PhysicsBody2D? Support => GroundShape?.Body;
}

internal readonly record struct MoverCapsule(Vector2 Center, float HalfAxis, float Radius);
internal readonly record struct MoverPlane(ulong Shape, Vector2 Normal, float Offset);
internal readonly record struct MoverPlaneRead(int Count, bool Overflow);
internal readonly record struct MoverSolve(Vector2 Position, int Iterations);
