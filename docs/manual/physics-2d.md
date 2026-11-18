# Physics Core 2D

Else uses native Box2D 3.1.0 through `Box2D.NET.Bindings.Release` and
`Box2D.NET.Native.Release`, both pinned to 3.1.0. The public API uses
`System.Numerics.Vector2` and Else-owned body and shape handles. Physics
uses meters, seconds, kilograms and radians, with +X right and +Y up.

## Independent simulations

```csharp
using System.Numerics;
using Else;

public static class PhysicsExample
{
    public static Vector2 PositionAfterOneStep()
    {
        using var physics = new PhysicsWorld2D(new() { Gravity = new(0, -9.81f) });
        var ground = physics.CreateBody(new() { Position = new(0, -1) });
        ground.AddShape(new BoxShape2D(20, 1));

        var body = physics.CreateBody(new()
        {
            Type = BodyType2D.Dynamic,
            Position = new(0, 5),
            FixedRotation = true
        });
        body.AddShape(new BoxShape2D(1, 2), new ShapeSettings2D { Friction = .4f });
        body.AddShape(new CircleShape2D(.3f) { Offset = new(0, 1) });
        body.ApplyImpulse(new(2, 0));
        physics.Step(1f / 60);
        return body.Position;
    }
}
```

Each simulation owns its bodies, shapes, event snapshots and solver resources.
Use it from its creating thread and dispose it when done. Body and shape
handles are live runtime references with identity unique to each instance.
`IsAlive` becomes false on destruction or simulation disposal. The solver
can recycle a slot while retained handles remain stale. Passing a handle
to another simulation's destruction API fails.

`BodyDefinition2D` sets the type, initial pose, velocity, gravity scale,
damping, fixed rotation, sleeping and bullet behavior. Use
`PhysicsBody2D.LinearVelocity`, `AngularVelocity`, `IsAwake`,
`ApplyForce`, `ApplyImpulse` and `Teleport` to control live motion.
`Teleport` sets position and rotation explicitly. Forces and impulses
act at the center of mass. Static bodies use their assigned pose,
kinematic bodies move by velocity, and dynamic bodies respond to forces,
gravity and collisions. World settings control sleeping, continuous collision
and the internal substep count, which defaults to four.

## Scene components and transform authority

Projects can author a `Rigidbody2D` and one or more `BoxCollider2D`,
`CircleCollider2D`, `CapsuleCollider2D`, `PolygonCollider2D` or
`SegmentCollider2D` components on the same object. Collider-only objects
use a shared implicit static body. Attachment order is immaterial. Multiple
rigidbodies on one object produce a diagnostic. Geometry, material, event
flags and collision filter fields are serialized. Missing fields retain the
component's declared defaults. Runtime handles and subscriptions are never
serialized.

Access `GameObject.World.Physics` to add procedural bodies to the same
simulation. The world creates physics on first access or when it reaches a
fixed boundary with authored physics components. Call `World.ConfigurePhysics`
before initialization to set its defaults. The simulation participates in each
executed fixed step:

1. Run gameplay `FixedUpdate` and commit deferred structural changes.
2. Reconcile components and mirror authored static poses.
3. Advance Box2D once with the fixed timestep and configured internal substeps.
4. Copy events, synchronize dynamic and kinematic poses, and dispatch events.
5. Commit structural changes queued by event handlers and reconcile them.

The scheduler determines when fixed steps run, including during headless
execution. World-owned simulations reject manual stepping. A component's
`Body` or `Shape` becomes available at reconciliation, after the first
`FixedUpdate` that sees it. Queries reflect the last reconciled physics
state. Apply gameplay changes to attached components at a fixed boundary.
A collider replacement creates a new shape handle.

Physics body roots must be parentless, use unit scale and rotate around Z.
Use child objects for visual transforms. Static bodies take their pose from
the root transform. The solver controls the XY position and Z rotation of
dynamic and kinematic bodies. Use `Rigidbody2D.Teleport` for a discontinuous
move, or set a kinematic body's velocity to move it during stepping. Writeback
preserves transform Z position. Visual interpolation is deferred.

Disabling a rigidbody or its object takes it out of collision and queries
while preserving the body handle, pose and motion until re-enabled. Forces
and impulses submitted to disabled bodies are ignored. A disabled collider
or removed collider loses its native shape at reconciliation. Removing a
rigidbody with remaining colliders converts the shared body to static.
Removing the object or its last physics component releases its native body.

## Shapes, filtering and events

Shapes accept local offsets and rotations. A body can have independently
configured shapes. Polygon boundaries must be strictly convex with three
to eight vertices in either winding order. Else rejects geometry that Box2D
would reduce to fewer vertices. Box dimensions, radii and segment or capsule
lengths must be at least 0.01 m. Segments can attach to static and kinematic
bodies. Box2D does not collide segments with other segments.

`ShapeSettings2D` controls mass density, friction, restitution, sensor mode,
event flags and 64-bit category and mask bits. The default category is 1
and the default mask accepts all categories. Matching nonzero group values
override masks. Positive groups force collision and negative groups suppress
it, subject to native body-type restrictions. Box2D handles contact response
between dynamic bodies and static, kinematic or dynamic bodies. Sensors
produce no physical response or mass and can detect eligible shapes using
the same filters.

Subscribe to `PhysicsWorld2D.Event` for contact begin/end, sensor begin/end
and optional hit events. Notifications are per shape pair. Sensors occupy
endpoint A in sensor events. Contact normals and hit normals point from A
to B. Contact and sensor events default on. Hit events are opt-in and use
the solver's speed threshold. Disabling or removing shapes can cause an end
notification. A removed endpoint can be retained as a stale handle with a
null collider. A destroyed body has a null GameObject. Managed notifications
run after each step in contact-begin, contact-end, hit, sensor-begin and
sensor-end groups. Else translates each native record once. Preserve gameplay logic across native ordering changes
within a group. `LastEvents` is a view of the most recent step, replaced by
the next step. Continuous stay events are deferred.

## Spatial queries

- `RaycastClosest(start, end, out hit)` returns the nearest valid hit.
- `Raycast(start, end, hits)` and `ShapeCast(shape, position, rotation, translation, hits)` write hits in ascending fraction order. Equal fractions use solver identifier order.
- `OverlapBounds(bounds, shapes)` returns unordered broadphase candidates.
- `OverlapShape(shape, position, rotation, shapes)` tests geometric overlap and returns unordered matches.

A cast starts outside the surfaces it is meant to hit. Box2D's world casts
ignore initial geometric overlap. Use a precise overlap when starting inside
a shape matters. Query filters have independent category and mask bits,
with sensors excluded by default. Pass a reusable result buffer; the result's
`Count` and `Truncated` describe the prefix written. A hit includes the
world point, normal, travel fraction, handles and optional scene owner.

```csharp
using System.Numerics;
using Else;

public sealed class ProbeContacts : Component
{
    public Rigidbody2D Rigidbody = null!;
    private readonly PhysicsHit2D[] _hits = new PhysicsHit2D[4];

    private void FixedUpdate()
    {
        if (Rigidbody.Body is not { } body) return;
        body.ApplyForce(new Vector2(12, 0));
        var start = body.Position;
        var end = start - new Vector2(0, 2);
        var result = GameObject.World.Physics.Raycast(start, end, _hits);
        if (result.Count > 0)
        {
            var hit = _hits[0];
            DebugDraw.Arrow(hit.Point, hit.Point + hit.Normal, new(255, 170, 100));
        }
    }
}
```

## Debug drawing and sample

`World.Physics.DebugEnabled` submits solver poses, shape outlines and fills,
centers of mass, sensors, and recent contact and hit points and normals to
[DebugDraw](debug-draw.md). `DebugBounds` adds solver AABBs. The pass also
requires an enabled debug sink and eligible camera. Grey represents static,
amber kinematic, green awake dynamic and purple sensor shapes. Rounded
polygon margins, labels and joint visualization are deferred.

[Run the physics sample](../../samples/Else.PhysicsSample/README.md) to see
procedural and authored shapes, filtering, sensors and actual query hits in
the same simulation. See [Character Movement 2D](character-movement.md) for geometric movement without a rigid body. Joints remain future work.
