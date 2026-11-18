# Roadmap

Else develops the runtime first. The desktop runtime includes ordered
component callbacks, hierarchical transforms, fixed and variable updates,
typed input, world-space sprites, PNG importing, and versioned scenes.
Raylib remains the default. The experimental SDL_GPU host runs the same Sandbox
on Direct3D 12 and Vulkan on Windows x64 with SDL 3.4.20. Programmatic sprite
materials share compiled shaders and keep independent parameters. Compatible
SDL_GPU sprites batch in draw order. [DebugDraw](../manual/debug-draw.md)
provides a runtime diagnostic overlay on Raylib and SDL_GPU.
[Physics Core 2D](../manual/physics-2d.md) connects procedural and component
physics to one Box2D simulation.

1. **Backend validation.** Validate Linux and native Wayland, the Metal shader build and macOS surface, fractional DPI, and physical controllers. Keep the standalone and headless Raylib regressions.
2. **Animation Core.** Add typed tracks, clip sampling, playback, events and composition. Use persistent sprite regions in the first gameplay examples.
3. **Aseprite importing.** Publish derived sprite textures and map source frames, tags and durations to clips.
4. **Later runtime directions.** Evaluate rendering and physics 3D, advanced animation and [C# gameplay reload](gameplay-reload.md) in separate milestones.

The Avalonia editor remains a frozen experimental host. Its render-surface
integration will need separate validation. See the
[runtime ownership and graphics direction](runtime-graphics.md).
