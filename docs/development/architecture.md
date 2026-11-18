# Runtime architecture

The application composes a per-run host, graphics device and render surface. It
owns the clock, input context and World. Standard game entry points compose the
Raylib implementation. An advanced host passes a `RuntimeBackend` to `Run` or
`RunProject`. The same composition cannot run concurrently. Keep the window,
graphics and World on the application thread.

```mermaid
flowchart TD
    Application --> RuntimeBackend
    Application --> World
    Application --> InputContext
    Application --> SceneRenderer
    RuntimeBackend --> IRuntimeHost
    RuntimeBackend --> IGraphicsDevice
    RuntimeBackend --> IRenderSurface
    IRuntimeHost --> IPhysicalInput
    InputContext --> IPhysicalInput
    SceneRenderer --> World
    SceneRenderer --> IRenderSurface
    SceneRenderer --> IGraphicsDevice
    GraphicsResources --> AssetDatabase
    GraphicsResources --> IGraphicsDevice
    World --> GameObject
    GameObject --> Component
    GameObject --> Transform
```

The host owns its native window, event pump and logical dimensions. The surface
reports drawable pixels separately from the logical drawing area. It may skip
a frame while minimized or when no drawable is available. The World keeps
running. The device implements the resource and draw operations that
`Graphics2D` actually uses. Raylib owns its implicit device and context through
the window. SDL_GPU owns an explicit device and claims the SDL window for
presentation. The two implementations use the same scene projection and
ordered draw callbacks.

## Frame phases

1. Pump host events, then sample the monotonic clock and physical input. The snapshot queries each bound control at most once per frame.
2. Run the due fixed passes. Commit pending world mutations between passes.
3. Run `IGame.Update(FrameTime)`, then the variable component pass.
4. Acquire a frame from the surface. If a frame is available, clear it, run the component render pass, and present. The draw context is cleared before applying render-pass mutations.

The application checks for an exit request between phases, including between fixed passes. Raylib's `EndDrawing` presents, applies frame pacing and polls input for the next frame. The engine clock uses `TimeProvider` and includes the previous frame's presentation and wait in its elapsed wall time. [Raylib 6.0 frame implementation](https://github.com/raysan5/raylib/blob/6.0/src/rcore.c#L827-L866)

## Ownership and failure

Settings are validated before startup. The application opens the host, opens the device, attaches the surface and enters the graphics content scope before game initialization. `Time`, generated input and draw access use thread-local convenience scopes.

[World mutations](../manual/game-objects.md) requested in callbacks drain in FIFO order, including requests issued by callbacks during the commit itself. If a callback fails, applied changes stand and queued changes are cancelled. The exception exits the loop and triggers cleanup.

Cleanup attempts game shutdown, World disposal, input closure, release of content textures, surface detach, device close and host close in that order. Game shutdown is conditional on initialization having been attempted. An attempted owner must accept cleanup after partial startup. Cleanup continues after individual failures. A single exception preserves its original stack. For multiple failures, the primary failure is first in the resulting `AggregateException`.

## Projects and assets

The editable project references startup content by asset GUID. Authoring derives its index from source and sidecar pairs. The build tool validates the index, emits a manifest and generates the selected input facade using the same input loader as runtime. Distributed games resolve content from the manifest. The registry discovers components in the host's selected assemblies during initialization.

Mutable input state remains per run. The thread-local input scope is active through scene instantiation and teardown. Generated members read the active context by stable asset, map and action GUIDs. The game loop performs neither discovery nor asset scanning.

## Texture importing and rendering

The PNG importer uses its identity and version, the source SHA-256 and sidecar settings to key an intermediate cache. Cache hits reuse the compressed artifact and descriptor. Misses validate chunks and reconstruct bounded RGBA8 scanlines using System.IO.Compression. The importer has no GPU dependency and introduces no additional package or third-party decoder license. The Raylib backend continues under its existing zlib license.

The manifest lists each imported PNG path, dimensions, settings, and the texture and sprite keys. The build task can reconstruct the cache from source. It validates all PNG imports before changing the runtime manifest. Files left in the intermediate directory after a source is deleted are outside the new manifest and copy list.

At application startup, scene hydration resolves typed resource references against a graphics resource context. That context decodes and uploads each unique asset once, then releases uploads after the world is disposed and before the backend closes. AssetDatabase resolves the source and decodes RGBA8 without native handles. The graphics content context uploads with the run-owned device and shares a texture across asset references. Backend texture values carry device identity, and a Texture2D becomes invalid when its content scope closes. The renderer submits backend-neutral quads through the device contract. Scene and input generation share the build tool, while texture content and settings leave the generated input source unchanged.

Persistent sprite regions are version 1 sidecar data. Their resource identity
combines the source asset ID and a region GUID. Prepare adds validated region
descriptors to the texture's runtime manifest entry, reusing the validated
image artifact on metadata-only edits. The graphics content context resolves
and caches the sprite objects per source while owning one texture upload.
The sprite API is independent of the importer and can also describe regions
backed by future derived textures. See [Textures and sprites](../manual/textures-and-sprites.md).

## Shader and material ownership

SpriteShader and SpriteMaterialDefinition are device-independent descriptions.
SpriteMaterial instances hold mutable parameters. The optional sprite-material
device contract records the current parameter values along with each draw. The
SDL backend owns device-local shader programs, samplers and buffers, and caches
pipelines by shader, render-target format and blend mode for the fixed sprite
layout.

The run-owned scene renderer captures prepared quads, sort keys and material
values during callbacks. Each screen-space rectangle flushes earlier sprites;
the scene renderer also flushes at the end of the frame. Sprites sort by order
and submission position within each range. SDL_GPU walks the resulting draw
stream in order, starting a new run whenever pipeline, texture, sampling or
captured parameter bytes change.

The device uploads a reusable 16-bit index buffer at startup. Each indexed draw
can address at most 4,096 quads from that buffer. Longer runs split using a
base-vertex offset into the frame's vertex buffer. The device reuses a staging
buffer and vertex buffer, cycling both for in-flight frames. Capacity grows
geometrically. A frame can contain 65,536 ordinary quads, including rectangles,
which fits in 8 MiB of vertex data.
Larger frames fail with a diagnostic. A failed growth allocation releases any
partial replacement and retains the previous pair. An empty frame clears and
presents without a vertex upload or draw. SDL submits once per ordinary frame.
An explicit capture uses an offscreen target and readback. Device shutdown drains
GPU work before destroying native resources. See the
[graphics sample](../../samples/Else.GraphicsSample/README.md).

## Runtime debug drawing

Each world owns its diagnostic sink. Application frame boundaries expire
timed commands using unscaled time and discard transients at the end of
the loop iteration even when a drawable is unavailable. SceneRenderer
projects commands using its existing view and submits a reusable triangle
list after ordinary callbacks and the pending sprite flush.

SDL_GPU appends debug vertices after ordinary vertices and uses the existing
white texture, alpha pipeline and cycling upload. A nonempty overlay adds
one non-indexed draw to the same render pass. Its independent budget is
98,304 vertices, in addition to 65,536 ordinary quads. The combined staging
and vertex buffers each have an upper bound of 11 MiB. Raylib submits the
same triangle list to its rlgl batch. DebugDraw adds no textures or shaders
of its own. See the [DebugDraw manual](../manual/debug-draw.md).

## Physics Core 2D

`PhysicsWorld2D` owns stable managed handles and event snapshots. It composes
an internal solver interface with `Box2DSolver2D`. The internal constructor
accepts a solver factory for substitution. Else pins the raw
`Box2D.NET.Bindings.Release` and `Box2D.NET.Native.Release` packages to 3.1.0
and checks the native solver version when creating a world. These MIT
packages supply matching C declarations and native libraries, including
Windows x64, Linux x64/arm64 and macOS x64/arm64. Windows x64 is the
verified runtime here. The [binding packages](https://github.com/BeanCheeseBurrito/Box2D.NET)
use generated interop; [HughPH.Box2D](https://www.nuget.org/packages/HughPH.Box2D/2026.7.22.2211)
also ships upstream native libraries with a higher-level wrapper.
[ikpil Box2D.NET](https://github.com/ikpil/Box2D.NET) is a managed port with
a separate behavior and performance profile. Using the raw packages keeps
Else responsible for its own resource and event contracts without another
body-wrapper layer or a new native build pipeline.

A `World` lazily owns the same simulation used by procedural code.
Component reconciliation runs between the fixed gameplay phase and the
solver step. Solver events are copied before transform writeback and managed
dispatch. Handles for shapes removed since the last step remain available to
resolve native end events without dereferencing their native IDs. Queries
use native synchronous callbacks that capture results and never invoke
gameplay across the interop boundary.

Else draws its supported shape geometry at solver poses using the shared
debug sink, along with native AABBs and copied native contact and hit data.
This gives Else control over colors, command budgets and callback ownership.
The native [Box2D debug callback table](https://github.com/erincatto/box2d/blob/v3.1.0/include/box2d/types.h)
also includes strings and rounded convex geometry. The current adapter
omits those features. See the [physics manual](../manual/physics-2d.md).

## Character movement

The geometry API in `PhysicsWorld2D` and `CharacterMotor2D` share the
same native simulation. The solver boundary owns mover queries and ABI
details. The world advances motors after physics events and their queued
changes have reconciled, using the current solid geometry. The motor owns
the capsule pose, while gameplay supplies the velocity request.
See [Character Movement 2D](../manual/character-movement.md).

## Runtime identity

A synchronized process-wide allocator issues opaque 64-bit IDs for objects and components. Exhaustion throws before a value can wrap. Each world owns its own live lookup tables. Commits update those tables, while ordered collections drive callback dispatch. The allocator holds only a counter and synchronization state. See the [runtime identity contract](../manual/game-objects.md#runtime-identity).

## Scene loading

[Scene files](../manual/scenes.md) contain data rather than runtime objects. The serializer validates identities and references through dictionaries and checks the parent graph before mutating the destination. It restores links and members in separate passes, then uses the world's commit queue for activation. Dynamic component attachment uses the existing immediate-or-deferred commit path.

The registry owns its type mappings, factories and member metadata. Keep it scoped to the gameplay version. Dropping the registry and any retained metadata releases their references to gameplay types. A running world separately owns its component instances and lifecycle delegates. See the [reload proposal](../design/gameplay-reload.md).

## Dispatch and performance

The world caches lifecycle method metadata and binds closed delegates during attachment. Passes traverse object and component lists in insertion order and invoke the bound delegates. Detaching a component clears its delegates. World disposal clears the metadata cache. See the [lifecycle contract](../manual/components.md) and the [reload proposal](../design/gameplay-reload.md).

World matrices are composed on demand. Profile deep hierarchies, component traversal and frame allocations with representative scenes before changing storage or adding caches.
