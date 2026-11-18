using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using B2 = Box2D.NET.Bindings.B2;

namespace Else;

internal sealed unsafe partial class Box2DSolver2D : IPhysicsSolver2D
{
    // Box2D allocates world slots in a shared native pool.
    private static readonly object WorldSlots = new();
    private B2.WorldId _world;
    private readonly List<SolverEvent> _events = [];
    private readonly List<SolverHit> _hits = [];
    private Exception? _queryError;

    internal Box2DSolver2D(PhysicsSettings2D settings)
    {
        var version = B2.GetVersion();
        if (version.major != 3 || version.minor != 1 || version.revision != 0)
            throw new InvalidOperationException($"Expected Box2D 3.1.0 for the pinned bindings, got {version.major}.{version.minor}.{version.revision}.");
        var definition = B2.DefaultWorldDef();
        definition.gravity = Native(settings.Gravity);
        definition.enableSleep = settings.EnableSleeping;
        definition.enableContinuous = settings.EnableContinuous;
        lock (WorldSlots) _world = B2.CreateWorld(&definition);
        if (_world.index1 == 0) throw new InvalidOperationException("Box2D could not allocate a simulation.");
    }

    public Vector2 Gravity { get => Managed(B2.WorldGetGravity(_world)); set => B2.WorldSetGravity(_world, Native(value)); }
    public ReadOnlySpan<SolverEvent> Events => CollectionsMarshal.AsSpan(_events);

    public ulong CreateBody(BodyDefinition2D definition)
    {
        var native = B2.DefaultBodyDef();
        native.type = ToBodyType(definition.Type);
        native.position = Native(definition.Position);
        native.rotation = B2.MakeRot(definition.Rotation);
        native.linearVelocity = Native(definition.LinearVelocity);
        native.angularVelocity = definition.AngularVelocity;
        native.enableSleep = definition.AllowSleep;
        native.linearDamping = definition.LinearDamping;
        native.angularDamping = definition.AngularDamping;
        native.gravityScale = definition.GravityScale;
        native.fixedRotation = definition.FixedRotation;
        native.isBullet = definition.Bullet;
        var id = B2.CreateBody(_world, &native);
        if (id.index1 == 0) throw new InvalidOperationException("Box2D could not create a body.");
        return Unsafe.BitCast<B2.BodyId, ulong>(id);
    }

    public ulong CreateShape(ulong body, ShapeGeometry2D geometry, ShapeSettings2D settings)
    {
        var native = B2.DefaultShapeDef();
        native.density = settings.IsSensor ? 0 : settings.Density;
        native.material.friction = settings.Friction;
        native.material.restitution = settings.Restitution;
        native.filter = new() { categoryBits = settings.Filter.Category, maskBits = settings.Filter.Mask, groupIndex = settings.Filter.Group };
        native.isSensor = settings.IsSensor;
        native.enableContactEvents = settings.ContactEvents;
        native.enableSensorEvents = settings.SensorEvents;
        native.enableHitEvents = settings.HitEvents;

        B2.ShapeId result;
        var owner = Body(body);
        var first = Native(geometry.LocalPoint(geometry.A));
        var second = Native(geometry.LocalPoint(geometry.B));
        switch (geometry.Kind)
        {
            case ShapeKind2D.Box:
                var box = B2.MakeOffsetBox(geometry.A.X * .5f, geometry.A.Y * .5f, Native(geometry.Offset), B2.MakeRot(geometry.Rotation));
                result = B2.CreatePolygonShape(owner, &native, &box);
                break;
            case ShapeKind2D.Circle:
                var circle = new B2.Circle { center = Native(geometry.Offset), radius = geometry.Radius };
                result = B2.CreateCircleShape(owner, &native, &circle);
                break;
            case ShapeKind2D.Capsule:
                var capsule = new B2.Capsule { center1 = first, center2 = second, radius = geometry.Radius };
                result = B2.CreateCapsuleShape(owner, &native, &capsule);
                break;
            case ShapeKind2D.Segment:
                var segment = new B2.Segment { point1 = first, point2 = second };
                result = B2.CreateSegmentShape(owner, &native, &segment);
                break;
            default:
                B2.Vec2* points = stackalloc B2.Vec2[PolygonShape2D.MaxVertices];
                for (int i = 0; i < geometry.Points.Length; i++) points[i] = Native(geometry.Points.Span[i]);
                var hull = B2.ComputeHull(points, geometry.Points.Length);
                if (hull.count != geometry.Points.Length || !B2.ValidateHull(&hull))
                    throw new ArgumentException("Box2D rejected the polygon hull. Spread the points farther apart.");
                var polygon = B2.MakeOffsetPolygon(&hull, Native(geometry.Offset), B2.MakeRot(geometry.Rotation));
                result = B2.CreatePolygonShape(owner, &native, &polygon);
                break;
        }

        if (result.index1 == 0) throw new InvalidOperationException("Box2D could not create a shape.");
        return ShapeKey(result);
    }

    public void DestroyBody(ulong body) => B2.DestroyBody(Body(body));
    public void DestroyShape(ulong shape) => B2.DestroyShape(Shape(shape), true);
    public void SetEnabled(ulong body, bool enabled)
    {
        var id = Body(body);
        if (enabled) B2.BodyEnable(id);
        else B2.BodyDisable(id);
    }

    public void ConfigureBody(ulong body, BodyDefinition2D definition)
    {
        var id = Body(body);
        var type = ToBodyType(definition.Type);
        if (B2.BodyGetType(id) != type) B2.BodySetType(id, type);
        B2.BodySetGravityScale(id, definition.GravityScale);
        B2.BodySetLinearDamping(id, definition.LinearDamping);
        B2.BodySetAngularDamping(id, definition.AngularDamping);
        if (B2.BodyIsFixedRotation(id) != definition.FixedRotation) B2.BodySetFixedRotation(id, definition.FixedRotation);
        B2.BodyEnableSleep(id, definition.AllowSleep);
        B2.BodySetBullet(id, definition.Bullet);
    }

    public SolverPose Pose(ulong body)
    {
        var pose = B2.BodyGetTransform(Body(body));
        return new(Managed(pose.p), MathF.Atan2(pose.q.s, pose.q.c));
    }

    public void Teleport(ulong body, SolverPose pose) =>
        B2.BodySetTransform(Body(body), Native(pose.Position), B2.MakeRot(pose.Rotation));

    public SolverMotion Motion(ulong body)
    {
        var id = Body(body);
        return new(Managed(B2.BodyGetLinearVelocity(id)), B2.BodyGetAngularVelocity(id));
    }

    public void SetMotion(ulong body, SolverMotion motion)
    {
        var id = Body(body);
        B2.BodySetLinearVelocity(id, Native(motion.Linear));
        B2.BodySetAngularVelocity(id, motion.Angular);
    }

    public bool IsAwake(ulong body) => B2.BodyIsAwake(Body(body));
    public void SetAwake(ulong body, bool awake) => B2.BodySetAwake(Body(body), awake);
    public float Mass(ulong body) => B2.BodyGetMass(Body(body));
    public Vector2 Center(ulong body) => Managed(B2.BodyGetWorldCenterOfMass(Body(body)));

    public Bounds2D Bounds(ulong shape)
    {
        var bounds = B2.ShapeGetAABB(Shape(shape));
        return new(Managed(bounds.lowerBound), Managed(bounds.upperBound));
    }

    public void ApplyForce(ulong body, Vector2 force, bool impulse, bool wake)
    {
        if (impulse) B2.BodyApplyLinearImpulseToCenter(Body(body), Native(force), wake);
        else B2.BodyApplyForceToCenter(Body(body), Native(force), wake);
    }

    public void Step(float seconds, int substeps)
    {
        B2.WorldStep(_world, seconds, substeps);
        _events.Clear();
        var contacts = B2.WorldGetContactEvents(_world);
        for (int i = 0; i < contacts.beginCount; i++)
        {
            var e = contacts.beginEvents[i];
            Vector2 point = e.manifold.pointCount == 0 ? default : Managed(e.manifold.points[0].point);
            _events.Add(new(PhysicsEventKind2D.ContactBegin, ShapeKey(e.shapeIdA), ShapeKey(e.shapeIdB), point, Managed(e.manifold.normal)));
        }
        for (int i = 0; i < contacts.endCount; i++)
        {
            var e = contacts.endEvents[i];
            _events.Add(new(PhysicsEventKind2D.ContactEnd, ShapeKey(e.shapeIdA), ShapeKey(e.shapeIdB)));
        }
        for (int i = 0; i < contacts.hitCount; i++)
        {
            var e = contacts.hitEvents[i];
            _events.Add(new(PhysicsEventKind2D.Hit, ShapeKey(e.shapeIdA), ShapeKey(e.shapeIdB), Managed(e.point), Managed(e.normal), e.approachSpeed));
        }
        var sensors = B2.WorldGetSensorEvents(_world);
        for (int i = 0; i < sensors.beginCount; i++)
        {
            var e = sensors.beginEvents[i];
            _events.Add(new(PhysicsEventKind2D.SensorBegin, ShapeKey(e.sensorShapeId), ShapeKey(e.visitorShapeId)));
        }
        for (int i = 0; i < sensors.endCount; i++)
        {
            var e = sensors.endEvents[i];
            _events.Add(new(PhysicsEventKind2D.SensorEnd, ShapeKey(e.sensorShapeId), ShapeKey(e.visitorShapeId)));
        }
    }

    public ReadOnlySpan<SolverHit> Query(SolverQuery query)
    {
        _hits.Clear();
        _queryError = null;
        var handle = GCHandle.Alloc(this);
        try
        {
            void* context = (void*)GCHandle.ToIntPtr(handle);
            var filter = new B2.QueryFilter { categoryBits = query.Filter.Category, maskBits = query.Filter.Mask };
            // Box2D's C bool is a byte. The generated callback uses managed bool in its signature.
            var overlap = (delegate* unmanaged<B2.ShapeId, void*, bool>)(delegate* unmanaged<B2.ShapeId, void*, byte>)&OverlapHit;
            switch (query.Kind)
            {
                case SolverQueryKind.Ray:
                    B2.WorldCastRay(_world, Native(query.Position), Native(query.EndOrTranslation), filter, &CastHit, context);
                    break;
                case SolverQueryKind.Bounds:
                    var aabb = new B2.AABB { lowerBound = Native(query.Position), upperBound = Native(query.EndOrTranslation) };
                    B2.WorldOverlapAABB(_world, aabb, filter, overlap, context);
                    break;
                default:
                    Span<Vector2> points = stackalloc Vector2[PolygonShape2D.MaxVertices];
                    int count = query.Geometry.GetCorePoints(points);
                    B2.Vec2* native = stackalloc B2.Vec2[PolygonShape2D.MaxVertices];
                    for (int i = 0; i < count; i++)
                    {
                        var worldPoint = query.Position + ShapeGeometry2D.Rotate(points[i], query.Rotation);
                        PhysicsValidation.Finite(worldPoint);
                        native[i] = Native(worldPoint);
                    }
                    var proxy = B2.MakeProxy(native, count, query.Geometry.Radius);
                    if (query.Kind == SolverQueryKind.Overlap)
                        B2.WorldOverlapShape(_world, &proxy, filter, overlap, context);
                    else
                        B2.WorldCastShape(_world, &proxy, Native(query.EndOrTranslation), filter, &CastHit, context);
                    break;
            }
        }
        finally { handle.Free(); }
        if (_queryError is { } error) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
        if (query.Kind is SolverQueryKind.Ray or SolverQueryKind.Cast)
            _hits.Sort(static (a, b) => a.Fraction == b.Fraction ? a.Shape.CompareTo(b.Shape) : a.Fraction.CompareTo(b.Fraction));
        return CollectionsMarshal.AsSpan(_hits);
    }

    [UnmanagedCallersOnly]
    private static float CastHit(B2.ShapeId shape, B2.Vec2 point, B2.Vec2 normal, float fraction, void* context)
    {
        var solver = (Box2DSolver2D)GCHandle.FromIntPtr((nint)context).Target!;
        try { solver._hits.Add(new(ShapeKey(shape), Managed(point), Managed(normal), fraction)); }
        catch (Exception error) { solver._queryError = error; return 0; }
        return 1;
    }

    [UnmanagedCallersOnly]
    private static byte OverlapHit(B2.ShapeId shape, void* context)
    {
        var solver = (Box2DSolver2D)GCHandle.FromIntPtr((nint)context).Target!;
        try { solver._hits.Add(new(ShapeKey(shape), default, default, 0)); }
        catch (Exception error) { solver._queryError = error; return 0; }
        return 1;
    }

    public void Dispose()
    {
        if (_world.index1 == 0) return;
        lock (WorldSlots) B2.DestroyWorld(_world);
        _world = default;
    }

    private static B2.BodyType ToBodyType(BodyType2D type) => type switch
    {
        BodyType2D.Dynamic => B2.BodyType.dynamicBody,
        BodyType2D.Kinematic => B2.BodyType.kinematicBody,
        _ => B2.BodyType.staticBody
    };
    private static B2.BodyId Body(ulong value) => Unsafe.BitCast<ulong, B2.BodyId>(value);
    private static B2.ShapeId Shape(ulong value) => Unsafe.BitCast<ulong, B2.ShapeId>(value);
    private static ulong ShapeKey(B2.ShapeId value) => Unsafe.BitCast<B2.ShapeId, ulong>(value);
    private static B2.Vec2 Native(Vector2 value) => new() { x = value.X, y = value.Y };
    private static Vector2 Managed(B2.Vec2 value) => new(value.x, value.y);
}
