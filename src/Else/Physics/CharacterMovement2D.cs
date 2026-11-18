using System.Numerics;

namespace Else;

public sealed partial class PhysicsWorld2D
{
    private static readonly CharacterMoveSettings2D DefaultMover = new();
    private const float ContactSkin = .012f;
    private const float RecoveryTolerance = .007f;

    public CharacterMoveResult2D MoveCharacter(Vector2 position, Vector2 displacement, CharacterMoveSettings2D? settings = null)
    {
        var mover = settings ?? DefaultMover;
        return MoveCharacter(position, displacement, mover, default, allowSnap: displacement.Y <= 0);
    }

    internal CharacterMoveResult2D MoveCharacter(Vector2 start, Vector2 intent, CharacterMoveSettings2D settings,
        Vector2 carry, bool allowSnap)
    {
        CheckAccess();
        settings.Validate();
        PhysicsValidation.Finite(start);
        PhysicsValidation.Finite(intent);
        PhysicsValidation.Finite(carry);
        PhysicsValidation.Finite(start + intent + carry);
        var position = start;
        Vector2 remaining = intent + carry, clipped = intent, wall = default, ceiling = default, ground = default;
        PhysicsShape2D? support = null;
        int casts = 0, queries = 0, planeTotal = 0, solves = 0, filteredCasts = 0;
        bool limited = false;
        float walkableY = MathF.Cos(settings.MaxSlopeRadians);
        var filter = settings.Filter;
        Span<MoverPlane> buffer = stackalloc MoverPlane[settings.MaxPlanes];

        // Recover actual penetration first. Inflated planes are only used for contact classification.
        for (int i = 0; ; i++)
        {
            var read = Read(position, 0, buffer);
            if (read.Overflow)
            {
                position = start;
                return Finish(true);
            }
            var planes = buffer[..read.Count];
            bool penetrating = false;
            foreach (var plane in planes) penetrating |= plane.Offset > RecoveryTolerance;
            if (!penetrating) break;
            if (i == settings.MaxIterations)
            {
                position = start;
                return Finish(true);
            }
            var solved = _solver.SolveMover(position, planes);
            solves += solved.Iterations + 1;
            if (solved.Iterations >= 20 || Vector2.DistanceSquared(position, solved.Position) < 1e-10f)
            {
                position = start;
                return Finish(true);
            }
            position = solved.Position;
        }

        if (carry.LengthSquared() > 1e-10f)
        {
            float alreadyCarried = Math.Clamp(Vector2.Dot(position - start, carry) / carry.LengthSquared(), 0, 1);
            remaining -= carry * alreadyCarried;
        }

        for (int i = 0; i < settings.MaxIterations && remaining.LengthSquared() > 1e-10f; i++)
        {
            var contacts = Read(position, ContactSkin, buffer);
            if (contacts.Overflow) return Finish(true);
            Constrain(buffer[..contacts.Count], ref remaining, ref clipped, ref wall, ref ceiling, walkableY);
            if (remaining.LengthSquared() <= 1e-10f) break;

            float fraction = Sweep(position, remaining, contacts.Count != 0);
            position += remaining * fraction;
            if (fraction >= 1) break;
            remaining *= 1 - fraction;
            var hit = Read(position, ContactSkin, buffer);
            if (hit.Overflow) return Finish(true);
            var before = remaining;
            Constrain(buffer[..hit.Count], ref remaining, ref clipped, ref wall, ref ceiling, walkableY);
            if (Vector2.DistanceSquared(before, remaining) <= 1e-10f || i == settings.MaxIterations - 1)
            {
                limited = remaining.LengthSquared() > 1e-10f;
                break;
            }
        }

        var final = Read(position, ContactSkin, buffer);
        if (final.Overflow) return Finish(true);
        ReadGround(buffer[..final.Count], walkableY, ref ground, ref support);
        if (!allowSnap) { ground = default; support = null; }
        if (allowSnap && support is null && settings.GroundSnap > 0)
        {
            var down = new Vector2(0, -settings.GroundSnap);
            var candidate = position + down * Sweep(position, down, final.Count != 0);
            var probe = Read(candidate, ContactSkin, buffer);
            if (probe.Overflow) return Finish(true);
            ReadGround(buffer[..probe.Count], walkableY, ref ground, ref support);
            if (support is not null) position = candidate;
        }
        return Finish(limited);

        MoverPlaneRead Read(Vector2 center, float inflation, Span<MoverPlane> output)
        {
            var read = _solver.CollideMover(new(center, settings.HalfAxis, settings.Radius + inflation), filter, output);
            queries++;
            planeTotal += read.Count;
            return read;
        }

        float Sweep(Vector2 center, Vector2 motion, bool touching)
        {
            casts++;
            var capsule = new MoverCapsule(center, settings.HalfAxis, settings.Radius);
            bool useShapePairs = touching || HasMatchingSensors(capsule, motion, filter);
            if (useShapePairs) filteredCasts++;
            return _solver.CastMover(capsule, motion, filter, useShapePairs);
        }

        CharacterMoveResult2D Finish(bool capped) => new(position, position - start,
            capped ? Vector2.Zero : clipped, ground, wall, ceiling, support, capped, casts, queries, planeTotal, solves, filteredCasts);
    }

    private void Constrain(ReadOnlySpan<MoverPlane> planes, ref Vector2 remaining, ref Vector2 clipped,
        ref Vector2 wall, ref Vector2 ceiling, float walkableY)
    {
        if (planes.IsEmpty) return;
        foreach (var plane in planes)
        {
            if (Vector2.Dot(remaining, plane.Normal) >= -1e-6f) continue;
            if (plane.Normal.Y < -.5f) ceiling = plane.Normal;
            else if (plane.Normal.Y < walkableY && MathF.Abs(plane.Normal.X) > .15f) wall = plane.Normal;

            if (plane.Normal.Y > 0 && plane.Normal.Y < walkableY)
            {
                if (remaining.X * plane.Normal.X < 0) remaining.X = 0;
                if (clipped.X * plane.Normal.X < 0) clipped.X = 0;
            }
        }
        // A later corner plane can reintroduce inward motion against an earlier one.
        for (int i = 0; i < 3; i++)
        {
            remaining = _solver.ClipMover(remaining, planes);
            clipped = _solver.ClipMover(clipped, planes);
        }
        foreach (var plane in planes)
        {
            if (Vector2.Dot(remaining, plane.Normal) < -1e-5f) remaining = default;
            if (Vector2.Dot(clipped, plane.Normal) < -1e-5f) clipped = default;
        }
    }

    private void ReadGround(ReadOnlySpan<MoverPlane> planes, float minimumY, ref Vector2 normal, ref PhysicsShape2D? ground)
    {
        foreach (var plane in planes)
            if (plane.Normal.Y >= minimumY && plane.Normal.Y > normal.Y && _shapes.TryGetValue(plane.Shape, out var hit))
                (normal, ground) = (plane.Normal, hit);
    }

    private bool HasMatchingSensors(MoverCapsule capsule, Vector2 motion, QueryFilter2D filter)
    {
        if (_sensors.Count == 0) return false;
        var extent = new Vector2(capsule.Radius, capsule.Radius + capsule.HalfAxis) + new Vector2(ContactSkin);
        var min = Vector2.Min(capsule.Center, capsule.Center + motion) - extent;
        var max = Vector2.Max(capsule.Center, capsule.Center + motion) + extent;
        foreach (var shape in _sensors)
        {
            var other = shape.Settings.Filter;
            if (!shape.Body.Enabled || (other.Category & filter.Mask) == 0 || (other.Mask & filter.Category) == 0)
                continue;
            var bounds = shape.Bounds;
            if (min.X <= bounds.Max.X && max.X >= bounds.Min.X && min.Y <= bounds.Max.Y && max.Y >= bounds.Min.Y)
                return true;
        }
        return false;
    }

    public bool TryResizeCharacter(Vector2 position, CharacterMoveSettings2D current, float newHeight, out Vector2 resizedPosition)
    {
        CheckAccess();
        PhysicsValidation.Finite(position);
        current.Validate();
        var next = current with { Height = newHeight };
        next.Validate();
        var candidate = position + new Vector2(0, (newHeight - current.Height) * .5f);
        PhysicsValidation.Finite(candidate);
        resizedPosition = position;
        if (newHeight > current.Height)
        {
            Span<MoverPlane> planes = stackalloc MoverPlane[current.MaxPlanes];
            var read = _solver.CollideMover(new(candidate, next.HalfAxis, next.Radius), next.Filter, planes);
            if (read.Overflow) return false;
            foreach (var plane in planes[..read.Count])
                if (plane.Offset > RecoveryTolerance) return false;
        }
        resizedPosition = candidate;
        return true;
    }

    public PhysicsQueryResult2D OverlapCharacterSensors(Vector2 position, Span<PhysicsShape2D> sensors,
        CharacterMoveSettings2D? settings = null)
    {
        CheckAccess();
        PhysicsValidation.Finite(position);
        var mover = settings ?? DefaultMover;
        mover.Validate();
        var axis = new Vector2(0, mover.HalfAxis);
        var geometry = new ShapeGeometry2D(ShapeKind2D.Capsule, default, 0, -axis, axis, mover.Radius);
        int count = 0;
        foreach (var hit in _solver.Query(new(SolverQueryKind.Overlap, position, default, mover.Filter, geometry)))
        {
            if (!_shapes.TryGetValue(hit.Shape, out var shape) || !shape.Settings.IsSensor) continue;
            if (count == sensors.Length) return new(count, true);
            sensors[count++] = shape;
        }
        return new(count, false);
    }
}
