# Else Platformer Playground

The authored movement course includes flat ground, two slope angles, a ledge,
a crouch passage, walls, a translating platform and a thin dash obstacle.
A translucent sensor tints the character when its capsule overlaps.

| Key | Action |
|---|---|
| A / D | Move left / right |
| Space | Jump. Release early for a shorter jump |
| S | Crouch. Release to stand when there is clearance |
| J | Dash in the facing direction |
| R | Reset |
| F | Toggle movement diagnostics |

The player controller implements input buffering, coyote time, air control,
acceleration, deceleration and wall sliding in sample code. Generated input
edges are read in fixed updates, so a frame without a fixed step does not
lose a press. A press is consumed by one fixed pass.

The scene references the persistent `Idle_00` and `Crouch_00` regions from
the existing RGBA sheets. Both use the original nearest sampling and
bottom-edge anchor. Eight persistent regions from the run sheet form a
static gallery above the crouch passage.
The terrain uses a white pixel texture tinted by authored colors. The
character and terrain render with or without the debug overlay.
The [asset notice](Assets/Character/NOTICE.md) documents the art provenance.

```sh
dotnet run --project samples/Else.Platformer -c Release
dotnet run --project samples/Else.Platformer -c Release -- direct3d12
dotnet run --project samples/Else.Platformer -c Release -- vulkan
dotnet run --project samples/Else.Platformer -c Release -- benchmark
```

The headless benchmark moves one or 100 capsules around solid floors, walls
and low ceilings, with occasional starting overlap and airtime. It warms up for 180 passes and measures 360. It times
movement and clearance checks separately and reports cast, plane, iteration
and capacity counts. It excludes ordinary Box2D stepping and rendering.

The camera follows in variable updates. Character position comes from the
fixed solver, so higher render rates can show repeated poses between steps.
See the [movement manual](../../docs/manual/character-movement.md).
