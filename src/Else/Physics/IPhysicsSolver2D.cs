using System.Numerics;

namespace Else;

internal readonly record struct SolverPose(Vector2 Position, float Rotation);
internal readonly record struct SolverMotion(Vector2 Linear, float Angular);
internal readonly record struct SolverEvent(PhysicsEventKind2D Kind, ulong A, ulong B, Vector2 Point = default, Vector2 Normal = default, float Speed = 0);
internal readonly record struct SolverHit(ulong Shape, Vector2 Point, Vector2 Normal, float Fraction);
internal enum SolverQueryKind { Ray, Bounds, Overlap, Cast }
internal readonly record struct SolverQuery(SolverQueryKind Kind, Vector2 Position, Vector2 EndOrTranslation,
    QueryFilter2D Filter, ShapeGeometry2D Geometry = default, float Rotation = 0);

internal interface IPhysicsSolver2D : IDisposable
{
    Vector2 Gravity { get; set; }
    ulong CreateBody(BodyDefinition2D definition);
    void DestroyBody(ulong body);
    ulong CreateShape(ulong body, ShapeGeometry2D geometry, ShapeSettings2D settings);
    void DestroyShape(ulong shape);
    void ConfigureBody(ulong body, BodyDefinition2D definition);
    void SetEnabled(ulong body, bool enabled);
    SolverPose Pose(ulong body);
    void Teleport(ulong body, SolverPose pose);
    SolverMotion Motion(ulong body);
    void SetMotion(ulong body, SolverMotion motion);
    bool IsAwake(ulong body);
    void SetAwake(ulong body, bool awake);
    float Mass(ulong body);
    Vector2 Center(ulong body);
    Bounds2D Bounds(ulong shape);
    void ApplyForce(ulong body, Vector2 force, bool impulse, bool wake);
    void Step(float seconds, int substeps);
    ReadOnlySpan<SolverEvent> Events { get; }
    ReadOnlySpan<SolverHit> Query(SolverQuery query);
    float CastMover(MoverCapsule capsule, Vector2 motion, QueryFilter2D filter, bool useShapePairs);
    MoverPlaneRead CollideMover(MoverCapsule capsule, QueryFilter2D filter, Span<MoverPlane> planes);
    MoverSolve SolveMover(Vector2 position, ReadOnlySpan<MoverPlane> planes);
    Vector2 ClipMover(Vector2 motion, ReadOnlySpan<MoverPlane> planes);
}
