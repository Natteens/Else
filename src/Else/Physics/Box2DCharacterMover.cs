using System.Numerics;
using System.Runtime.InteropServices;
using B2 = Box2D.NET.Bindings.B2;

namespace Else;

internal sealed unsafe partial class Box2DSolver2D
{
    private struct PlaneSink
    {
        public MoverPlane* Planes;
        public int Count, Capacity;
        public bool Overflow;
    }

    private struct FilteredCast
    {
        public B2.ShapeProxy Proxy;
        public B2.Vec2 Motion;
        public float Fraction;
    }

    public float CastMover(MoverCapsule capsule, Vector2 motion, QueryFilter2D filter, bool useShapePairs)
    {
        var native = Capsule(capsule);
        var query = MoverFilter(filter);
        if (!useShapePairs)
            return B2.WorldCastMover(_world, &native, Native(motion), query);

        // CastMover has no rejection callback in 3.1.0 and can miss a wall when starting
        // tangent to an adjacent shape. Cast each solid candidate with native encroachment.
        var extent = new Vector2(capsule.Radius, capsule.HalfAxis + capsule.Radius);
        var bounds = new B2.AABB
        {
            lowerBound = Native(Vector2.Min(capsule.Center, capsule.Center + motion) - extent),
            upperBound = Native(Vector2.Max(capsule.Center, capsule.Center + motion) + extent)
        };
        var proxy = new B2.ShapeProxy { count = 2, radius = native.radius };
        proxy.points[0] = native.center1;
        proxy.points[1] = native.center2;
        var data = new FilteredCast { Proxy = proxy, Motion = Native(motion), Fraction = 1 };
        var callback = (delegate* unmanaged<B2.ShapeId, void*, bool>)(delegate* unmanaged<B2.ShapeId, void*, byte>)&CastSolid;
        B2.WorldOverlapAABB(_world, bounds, query, callback, &data);
        return data.Fraction;
    }

    [UnmanagedCallersOnly]
    private static byte CastSolid(B2.ShapeId id, void* context)
    {
        if (B2.ShapeIsSensor(id)) return 1;
        var data = (FilteredCast*)context;
        var pair = new B2.ShapeCastPairInput
        {
            proxyA = ShapeProxy(id),
            proxyB = data->Proxy,
            transformA = B2.BodyGetTransform(B2.ShapeGetBody(id)),
            transformB = new() { q = new() { c = 1 } },
            translationB = data->Motion,
            maxFraction = data->Fraction,
            canEncroach = true
        };
        var output = B2.ShapeCast(&pair);
        if (output.hit && output.fraction > 0 && output.fraction < data->Fraction)
            data->Fraction = output.fraction;
        return 1;
    }

    private static B2.ShapeProxy ShapeProxy(B2.ShapeId id)
    {
        B2.ShapeProxy proxy = default;
        switch (B2.ShapeGetType(id))
        {
            case B2.ShapeType.circleShape:
                var circle = B2.ShapeGetCircle(id);
                proxy.count = 1;
                proxy.points[0] = circle.center;
                proxy.radius = circle.radius;
                break;
            case B2.ShapeType.capsuleShape:
                var capsule = B2.ShapeGetCapsule(id);
                proxy.count = 2;
                proxy.points[0] = capsule.center1;
                proxy.points[1] = capsule.center2;
                proxy.radius = capsule.radius;
                break;
            case B2.ShapeType.polygonShape:
                var polygon = B2.ShapeGetPolygon(id);
                proxy.count = polygon.count;
                proxy.radius = polygon.radius;
                for (int i = 0; i < polygon.count; i++) proxy.points[i] = polygon.vertices[i];
                break;
            default:
                var segment = B2.ShapeGetType(id) == B2.ShapeType.chainSegmentShape
                    ? B2.ShapeGetChainSegment(id).segment : B2.ShapeGetSegment(id);
                proxy.count = 2;
                proxy.points[0] = segment.point1;
                proxy.points[1] = segment.point2;
                break;
        }
        return proxy;
    }

    public MoverPlaneRead CollideMover(MoverCapsule capsule, QueryFilter2D filter, Span<MoverPlane> planes)
    {
        var native = Capsule(capsule);
        fixed (MoverPlane* destination = planes)
        {
            var sink = new PlaneSink { Planes = destination, Capacity = planes.Length };
            var callback = (delegate* unmanaged<B2.ShapeId, B2.PlaneResult*, void*, bool>)
                (delegate* unmanaged<B2.ShapeId, B2.PlaneResult*, void*, byte>)&ReadPlane;
            B2.WorldCollideMover(_world, &native, MoverFilter(filter), callback, &sink);
            return new(sink.Count, sink.Overflow);
        }
    }

    [UnmanagedCallersOnly]
    private static byte ReadPlane(B2.ShapeId shape, B2.PlaneResult* result, void* context)
    {
        if (B2.ShapeIsSensor(shape)) return 1;
        var sink = (PlaneSink*)context;
        if (sink->Count >= sink->Capacity) { sink->Overflow = true; return 0; }
        sink->Planes[sink->Count++] = new(ShapeKey(shape), Managed(result->plane.normal), result->plane.offset);
        return 1;
    }

    public MoverSolve SolveMover(Vector2 position, ReadOnlySpan<MoverPlane> planes)
    {
        B2.CollisionPlane* native = stackalloc B2.CollisionPlane[planes.Length];
        for (int i = 0; i < planes.Length; i++)
            native[i] = new() { plane = new() { normal = Native(planes[i].Normal), offset = planes[i].Offset }, pushLimit = float.MaxValue };
        var result = B2.SolvePlanes(Native(position), native, planes.Length);
        return new(Managed(result.position), result.iterationCount);
    }

    public Vector2 ClipMover(Vector2 motion, ReadOnlySpan<MoverPlane> planes)
    {
        B2.CollisionPlane* native = stackalloc B2.CollisionPlane[planes.Length];
        for (int i = 0; i < planes.Length; i++)
            native[i] = new() { plane = new() { normal = Native(planes[i].Normal) }, push = 1, clipVelocity = true };
        return Managed(B2.ClipVector(Native(motion), native, planes.Length));
    }

    private static B2.QueryFilter MoverFilter(QueryFilter2D filter) =>
        new() { categoryBits = filter.Category, maskBits = filter.Mask };

    private static B2.Capsule Capsule(MoverCapsule capsule) => new()
    {
        center1 = Native(capsule.Center - new Vector2(0, capsule.HalfAxis)),
        center2 = Native(capsule.Center + new Vector2(0, capsule.HalfAxis)),
        radius = capsule.Radius
    };
}
