# DebugDraw

Draw temporary world-space diagnostics from gameplay with `DebugDraw`, or
pass `World.Debug` to a subsystem that owns its own diagnostic collection
calls. Both use the same world-owned `DebugDrawCommands` sink. Calls belong
on the world's owning thread. The static facade requires a running
application on that thread, and a retained sink becomes invalid when its
world is disposed.

```csharp
using System.Numerics;
using Else;

public sealed class ShowDirection : Component
{
    private void Update()
    {
        var position = new Vector2(Transform.Position.X, Transform.Position.Y);
        DebugDraw.Arrow(position, position + Vector2.UnitX, new(255, 170, 80));
        DebugDraw.Circle(position, 2, new(60, 200, 230, 80), filled: true);
    }

    private void OnContactMarker(Vector2 point, Vector2 normal)
    {
        var draw = GameObject.World.Debug;
        draw.Point(point, new(255, 255, 255), duration: 1, size: 8);
        draw.Arrow(point, point + normal, new(120, 230, 130), duration: 1);
    }
}
```

## Primitives and coordinates

- `Line(start, end, color)`, `Polyline(points, color)`, and `Polygon(points, color)` draw a segment, an open path, and a closed outline.
- `Circle(center, radius, color)`, `Rectangle(center, size, color)`, `Box(center, size, rotation, color)`, and `Capsule(start, end, radius, color)` draw outlines or accept `filled: true`.
- `Polygon` also accepts `filled: true` for a convex boundary supplied in either winding order.
- `Point(position, color)` draws a square marker. `Arrow(start, end, color)` draws a directed segment with a filled head.

All positions and shape sizes are world units with +Y up. Box rotation is in
radians, positive counterclockwise. Outline `thickness` defaults to two
logical screen pixels, and point `size` defaults to six logical pixels. Both
stay constant under camera zoom. Outlines use straight strokes with flat
ends. Translucent strokes may overlap at corners. Circles use 32 segments
and capsule ends use 16 segments each.

Paths accept at most 64 stored points. A polygon may repeat its first point at the end. Zero-length segments, zero-radius shapes
and zero-area boxes are skipped. A capsule whose endpoints coincide becomes
a circle. DebugDraw rejects nonfinite coordinates, negative dimensions
or duration, and nonpositive thickness. Filled polygons require a
nondegenerate convex boundary.

## Lifetime and order

Omit `duration` or use zero for a transient command. Submissions made in
initialization or during a frame's fixed, variable and render callbacks
reach the overlay for that frame if it has a surface and camera. Multiple
fixed passes contribute in submission order. Transient commands are then
discarded even if the frame had no drawable surface or eligible camera.
A transient issued when a deferred render mutation activates a component
comes after the overlay and is discarded with that frame.

Positive durations are in unscaled seconds sampled at the start of each
frame. Expiration continues during pause (`Time.TimeScale = 0`) and while a
window has no drawable surface. Minimized Raylib windows continue simulation
without presenting. Timed commands remain in submission order
until expiration. Drawing helpers do not change the world or camera.

The overlay uses the same [Camera2D](graphics-2d.md#camera2d) view as ordinary
sprites. It draws after all ordinary sprites and `Graphics2D` screen-space
draws and before presentation. A missing camera skips the world overlay.
`World.Debug.Enabled = false` clears pending and timed commands and avoids
geometry generation. The sink is enabled by default in Debug and Release.

## Limits and backends

The sink retains up to 4,096 commands and 32,768 copied path points. Each
overlay has a separate 98,304-vertex budget. Once the budget is reached, the
remaining geometry is skipped at command boundaries. `DroppedCommands`
counts storage rejections and frame-level geometry omissions, so an omitted
timed command can contribute again in later frames.

Raylib and SDL_GPU render the same triangle geometry. SDL_GPU uses a single
non-indexed debug draw for a nonempty overlay, sharing the sprite vertex
upload while keeping a separate vertex budget. Devices that don't implement
`IDebugDrawDevice` skip the overlay.

The [physics diagnostics](physics-2d.md#debug-drawing-and-sample) use the same sink.

Run the [graphics sample](../../samples/Else.GraphicsSample/README.md#debug-drawing)
with `debug raylib demo`, `debug direct3d12 demo` or `debug vulkan demo`.
Space toggles the overlay. The sample's hit marker and normal use authored
positions.
