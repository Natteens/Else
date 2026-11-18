# Runtime ownership and graphics direction

Else develops the runtime first. The Avalonia editor remains an experimental host.
The host, device and surface boundaries are in use. Raylib remains the default
and the experimental SDL_GPU host uses the same game entry points and scene format.

## Ownership

| Owner | Responsibilities |
| --- | --- |
| Application run | Own the host window, event pump, input context and clock. Create the graphics device and window surface through the selected backend. Choose defaults at the game entry point. |
| Graphics device | Create typed textures, samplers, buffers and pipelines. Submit frame work and retire resources after outstanding GPU work completes. |
| Render surface | Represent a presentation target owned by a host. Provide drawable pixel dimensions and the current frame target. Resize or recreate it without recreating the World. |
| Content context | Resolve an AssetId and sub-resource through a project or shipped manifest. Own decoded data and explicitly request graphics uploads for a device. |
| World | Own objects, components, transforms and simulation systems. Keep mutation boundaries and fixed/variable scheduling semantics. |
| Renderer | Prepare frame data and record draw work. Expose the same low-level subsystem to procedural callers and gameplay components. |

Build defaults once per run. Advanced hosts can supply replacements at the composition
boundary through settings and constructor arguments. Add a typed registration hook only
when an actual extension needs one. Each owner starts its dependencies first and shuts down
in reverse order, including resources acquired before a startup failure. Stop simulation
and dispose Worlds before closing content and draining graphics. Release the surface before
the device and destroy the window last. Preserve the primary error if cleanup also fails.
Use typed events at ownership boundaries, for example surface resize or world contact
events after a simulation step. Publish them at a defined lifecycle phase and release
subscriptions with their owner.

Today the application already contains the frame loop, time provider, scoped input and
run state. World owns lifecycle ordering, deferred changes and live ObjectId lookup. Scene
read, validation and staged hydration should remain separate. The ProjectTool already owns
the preparation of shipped manifests, input source and imported textures. The former combined platform contract has been split into host, device and
surface. The renderer chooses the World view, wraps component callbacks in a
draw scope and presents through the surface. Asset resolution stays independent
of uploads. The graphics content scope uses explicit device ownership with a
thread-local convenience path for gameplay. See the
[implemented runtime boundaries](../development/architecture.md).

## Graphics and shader boundary

Pass backend-neutral render data from the World to a renderer. Create resources on
the device, record copy, render or compute commands against explicit targets, and submit
to the device. Present via the surface on its owning thread. Swapchain images belong
to the surface for the acquired frame. Keep synchronization, in-flight lifetimes and
resource cycling in the graphics implementation. Preserve Else's +Y-up world convention
and map it at the camera/viewport boundary. SDL_GPU screen coordinates and UVs are +Y-down,
while SDL_GPU normalized device coordinates are +Y-up with depth in [0, 1].

The [isolated SDL_GPU experiment](../../experiments/Else.SdlGpu/README.md) validated the basic APIs.
The [SDL_GPU Sandbox host](../../samples/Else.Sandbox.SdlGpu/README.md) now uses the
same runtime callbacks, content and projection as the Raylib game. SDL3 is a candidate for window and physical input separately
from the SDL_GPU backend decision. Native Wayland requires a suitable SDL build, compositor
and driver. A native SDL window and GPU device say nothing about sharing Avalonia-owned
surfaces, composition lifetimes or devices. Keep that integration a separate investigation.

Use HLSL as source and compile it at build time. The experiment uses DXC for DXIL and
SPIR-V. A Metal pipeline can evaluate SDL_shadercross to generate MSL from HLSL/SPIR-V,
then use Apple tooling for metallib. Keep shader compilers in the build toolchain. Validate
the input layout and resource-binding conventions for each binary. Retain a minimal
capability floor for the renderer rather than exposing every backend option.

[SDL GPU overview](https://wiki.libsdl.org/SDL3/CategoryGPU) ·
[SDL Wayland guide](https://wiki.libsdl.org/SDL3/README-wayland) ·
[SDL_shadercross](https://github.com/libsdl-org/SDL_shadercross) ·
[Godot renderer layers](https://docs.godotengine.org/en/stable/tutorials/rendering/renderers.html) ·
[Godot low-level servers](https://docs.godotengine.org/en/stable/tutorials/performance/using_servers.html)

## Future simulation systems

Physics 2D should validate Box2D 3 or a compatible integration behind a world-owned
simulation. Rigidbody2D and collider components should use the same bodies and shapes
as procedural calls. Evaluate Jolt and BepuPhysics separately for 3D.
For animation, define clips, sampling, blending and composition independently of any
state-machine editor. Unity Playables and Honami are design references. Use the platformer
character assets for future Aseprite import and sprite animation validation.

[Box2D simulation](https://box2d.org/documentation/md_simulation.html) ·
[Jolt](https://github.com/jrouwe/JoltPhysics) · [BepuPhysics](https://github.com/bepu/bepuphysics2) ·
[Unity Playables](https://docs.unity3d.com/Manual/Playables.html) ·
[Honami](https://github.com/loyal-studio/Honami-Animation-System)
