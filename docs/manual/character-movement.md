# Character Movement 2D

Use a geometric vertical capsule to move a platformer or action-game character.
The capsule owns a pose and queries an existing simulation. It has no native
rigid body, mass, impulse exchange or body/sensor events. Ordinary physics
queries cannot see it. Static, kinematic and dynamic shapes can obstruct it
according to its category and mask. A dynamic obstacle receives no pushing force.

## Procedural movement

```csharp
using System.Numerics;
using Else;

public static class CharacterExample
{
    public static Vector2 MoveOnce()
    {
        using var physics = new PhysicsWorld2D();
        physics.CreateBody(new() { Position = new(0, -.5f) })
            .AddShape(new BoxShape2D(10, 1));

        var settings = new CharacterMoveSettings2D
        {
            Radius = .35f, Height = 1.5f, GroundSnap = .15f
        };
        var move = physics.MoveCharacter(new(0, .75f), new(.12f, -.03f), settings);
        return move.Position;
    }
}
```

Positions and displacement use world meters with +Y up. The query runs on
the owning physics thread and is valid for the simulation's lifetime. The
caller stores the returned pose. `CharacterMoveResult2D` includes actual
displacement, clipped input motion, support shape and body, ground, wall and
ceiling normals, a limit flag and query counters. Normals are world-space.
Blocking normals describe contacts encountered while moving. Support describes
the final pose. Procedural callers handle velocity integration and any platform motion.

## Collision resolution

Else uses the experimental Box2D 3.1.0 character mover through the pinned
native bindings. It collects contact planes with `b2World_CollideMover`,
uses `b2SolvePlanes` for initial penetration and applies `b2ClipVector`
to motion against active planes. `b2World_CastMover` provides swept collision
in free space. For sweeps that begin in contact, or overlap a matching sensor's
swept bounds, Else uses the native encroaching `b2ShapeCast` per solid broadphase
candidate. This handles a 3.1.0 tangent-corner miss and skips sensors, which
the world mover cast cannot filter through a callback. See the
[upstream mover guide](https://github.com/erincatto/box2d/blob/v3.1.0/docs/character.md)
and [official sample](https://github.com/erincatto/box2d/blob/v3.1.0/samples/sample_character.cpp).

The default budgets are eight motion/recovery iterations and 16 contact planes.
Each stage is bounded. Invalid dimensions or nonfinite values throw. The
radius must exceed 0.01 m and the capsule axis must be at least 0.01 m long.
A capacity or iteration limit stops the remaining motion and sets `Limited`.
Unresolved starting penetration returns the original pose. The engine does
not step up stairs or implement crushing and depenetration policies for
impossible configurations.

Grounding compares contact normals to world up and the configured slope limit.
A non-walkable incline cannot support the capsule. Wallward motion is blocked
on steep faces without converting horizontal intent into an uphill climb.
Walkable slopes project incident motion onto the surface, so actual horizontal
and surface speeds can differ. Ground snap searches downward over `GroundSnap`
when the requested movement is level or downward. It is suspended while jumping
upward.

## CharacterMotor2D

Attach one motor to an upright, parentless, unit-scale object. Keep rigidbodies
and colliders off its root. Child sprites can use independent visual transforms.
`Radius` and `Height` initialize the capsule on its first active fixed step.
Before then, gameplay can set `Velocity` and read the authored spawn position.
Afterward the motor owns the XY transform and preserves its Z position. Use
`Teleport` for discontinuous moves. A removed motor rejects movement operations.

`Velocity` is requested meters per second. `ResolvedVelocity` is the clipped
request and can feed the next gameplay update. `ActualVelocity` includes
ground snap, overlap recovery and platform carry. The motor supplies collision
resolution. Gameplay supplies gravity, acceleration, jumps and other intent.

The runtime runs motors once per fixed step after physics pose writeback,
event dispatch and event-driven reconciliation. `FixedUpdate` reads the previous
motor result and supplies the next intent. Variable updates can observe the
latest result. Pausing the fixed scheduler pauses motors, independent of rendering.

`TryResize(height)` preserves the capsule bottom. Shrinking is allowed after
initialization. Expansion checks the candidate capsule against solid geometry
and keeps the old pose on failure. `CurrentHeight` and `CurrentRadius` describe
the live capsule. Ground support is refreshed on the next movement pass.

A walkable shape on a translating kinematic body can carry the motor by its
last measured displacement. Carry participates in collision resolution,
is included in actual velocity and stops on upward intent or when the support
is disabled, destroyed or lost. Rotation, automatic inherited momentum and
crushing behavior are deferred. Use `OverlapSensors` or
`PhysicsWorld2D.OverlapCharacterSensors` for precise, filtered sensor matches.

`DebugEnabled` submits the capsule, desired and actual displacement, contact
normals, ground probe, platform support and resize preview through
[DebugDraw](debug-draw.md). See the [playground](../../samples/Else.Platformer/README.md)
for a gameplay controller and generated input bindings.
