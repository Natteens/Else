# Editor architecture

`Else.Editor` is a .NET 10 desktop executable. It references Else, Avalonia Desktop and Fluent 12.1.6, and Dock 12.1.5 with its MVVM model and Fluent theme. The runtime and published games have no editor references. The resolved desktop dependency graph includes SkiaSharp 3.119.4, HarfBuzzSharp 8.3.1.3, platform bindings such as the Windows ANGLE package, and Dock's MVVM support. See the [third-party notices](../../src/Else.Editor/THIRD-PARTY-NOTICES.md).

For sandboxed builds that cannot write to Avalonia’s per-user build diagnostics directory, set the package’s supported opt-out `AVALONIA_TELEMETRY_OPTOUT=1`. CI and the documentation checker set it explicitly.

## Authored document

The editor reads the actual project index without creating sidecars. It validates the authored scene structure before deriving a hierarchy and sprite preview from stored values. Gameplay type discovery is optional and scoped to the trusted assembly supplied by the user. That assembly is loaded from a stream into a collectible context so the build output can be replaced while the editor is open. Metadata discovery does not instantiate components or call property setters. The assembly load context provides lifetime isolation and is not a security boundary.

`SceneDocument` owns the asset path, AssetId, scene snapshot, revision, undo/redo and saved-state marker. Commands replace only the changed object and component records and their enclosing arrays. Validation runs before a new snapshot is accepted. Undo and redo restore snapshots and retain persistent IDs. Deletion checks the surviving data for the removed IDs, including opaque values, so a potentially referenced subtree cannot be removed until references are cleared. Edit-mode selection uses persistent IDs. Runtime ObjectId is allocated when the standalone scene is instantiated.

Save validates structure and available serialization metadata while preserving keys and values the editor cannot interpret. Runtime scene loading retains its stricter registration and schema checks. Save writes a temporary file beside the source, flushes it, rechecks the sidecar and compares a disk hash immediately before replacement. This detects ordinary external edits without assuming an OS lock shared with other programs. Save As creates a fresh scene and sidecar identity and preserves the content IDs and history. The first save after opening does not require a running World.

One bounded background operation prepares project data and PNG rasters. Opening another project cancels obsolete work at scan and preparation checkpoints. A failed or canceled load leaves the last successful project on screen. The UI thread owns presentation, swaps the completed results, and keeps Hierarchy and Assets in virtualized lists. The hierarchy uses a flat depth outline so Avalonia can recycle visible rows. Asset thumbnails are deferred to a later milestone. Preview raster data has a 64 MiB cap and includes only visible sprite components in the authored scene, independent of viewport culling. Individual file reads and PNG decode complete synchronously on the worker.

The runtime and editor share transform composition, sprite quad preparation and projection. The editor uses Avalonia's drawing context and one premultiplied bitmap per texture and tint pair. The bitmap is uploaded by Avalonia and reused across pan, zoom and resize. The compositor handles logical-to-framebuffer scaling. The viewport skips empty bounds and invalidates on user or data changes, without a preview frame pump. Bitmaps are disposed on scene replacement or shutdown.

## Rendering integration

The current Raylib platform couples window creation and input, context initialization, back-buffer presentation and timing. Raylib's `EndDrawing` flushes the render batch, swaps the native buffers and polls input in the normal build. Render textures created through Raylib still belong to its context. The editor's current Avalonia presentation uses shared engine geometry, without a hidden Raylib window or a recurring readback. [Raylib frame lifecycle](https://github.com/raysan5/raylib/blob/6.0/src/rcore.c)

At the lower level, `rlgl` exposes function loading, initialization, framebuffer controls, render batch flush and teardown. A host can supply OpenGL entry points to that layer. The existing Else backend would need a distinct surface adapter to use it: the compositor must make the context current, provide the destination framebuffer and physical pixel size, and retain presentation ownership. The adapter must create and destroy all resources in that same context, flush inside the callback, restore graphics state on exit and handle context recreation. Avalonia's `OpenGlControlBase` restricts GL access to its lifecycle callbacks, so a texture handle from a separate Raylib window is not a valid exchange mechanism. This integration has not been verified on a native compositor. [rlgl API](https://github.com/raysan5/raylib/blob/6.0/src/rlgl.h) · [Avalonia OpenGL lifecycle](https://docs.avaloniaui.net/api/avalonia/opengl/controls/openglcontrolbase)

Keep the host, device/context, render surface, scene render data and presentation as distinct responsibilities. A narrowly scoped next rendering test would draw a shared Else quad into the Avalonia-owned framebuffer through a compatible low-level GL adapter. If GL profiles or context restoration prevent a portable implementation, evaluate an explicit graphics device and surface backend that can service both hosts. Validate initialization, resize, physical DPI, state restoration and context loss on Windows, Linux and macOS before adopting either route.

The Inspector keeps its controls for single field commits. Hierarchy uses an observable outline and applies individual row updates for common renames, insertions, removals and moves. Structural changes may replace the visible outline. Scene updates compare changes in render inputs independently of the document dirty state, keep the editor camera position and reuse unchanged raster bitmaps. The initial load stays on a background worker. Edits that introduce a preview texture and scene writes can still incur synchronous work.

## Theme and tools

Palette constants in `EditorTheme` distinguish the canvas, dock panels, raised controls, recessed inputs, borders, text, focus accents and warnings. Styles extend Avalonia Fluent and Dock Fluent. Native window decorations and platform fonts remain in use. The editor uses original monochrome semantic glyphs. A gameplay component can supply `[ComponentIcon("heart")]` as neutral Else metadata. The editor resolves keys such as `heart`, `camera`, `sprite` and `component`, with a generic fallback for unknown keys. The attribute adds no editor dependency to gameplay assemblies.

A tool supplies an ID, title and retained Avalonia control. Register the definition in `EditorWorkspace` from editor code and bind a menu or toolbar action to open its ID. Dock closes the view and disposes it if it implements `IDisposable`.

```csharp
using Avalonia.Controls;
using Else.Editor;

public sealed class NotesTool : DockableEditorTool
{
    public override string Id => "notes";
    public override string Title => "Notes";
    public override Control Build() => EditorUI.TextField("", "Tool notes");
}
```

Dock provides proportional splits, tab groups and docking. The prototype resets to a known layout and keeps preferences in memory. Floating windows and persisted layouts are deferred until their lifecycle and behavior can be exercised on each desktop.

## Graph prototype

Open the dialogue canvas from **Tools > Experimental dialogue canvas**. The experimental tool uses an isolated Avalonia canvas with retained node controls and custom-drawn connections. The model has GUID node identities and semantic port keys, separate from canvas positions and selection. Flow and text ports have independent types. Connection rules reject missing endpoints, incompatible types, duplicates and already occupied inputs. Deleting a node removes its incident edges. The domain does not impose a general acyclicity rule. There is no evaluator or serialized graph format.

[Nodify.Avalonia 2.0.0](https://www.nuget.org/packages/Nodify.Avalonia/2.0.0) declares Avalonia 12.0.5+ and .NET 8. [NodeEditor.Base 12.1.5](https://www.nuget.org/packages/NodeEditor.Base/12.1.5) is a candidate in the same Avalonia generation. [FlowGraph.Avalonia 0.8.0](https://www.nuget.org/packages/FlowGraph.Avalonia/0.8.0) declares Avalonia 11.3 dependencies and brings ReactiveUI. The isolated canvas keeps this four-node prototype independent of a graph package's models and theme. Large graphs will require viewport-aware node realization and cached connection geometry before deciding whether to retain the canvas.

## Platform scope

Windows x64 is the native prototype target. Linux and macOS builds and logic tests are intended for the desktop CI matrix. The configured Avalonia platform discovery uses X11 or XWayland on Linux. Avalonia 12.1 also has an opt-in native Wayland backend with early-stage limitations, which this prototype has not enabled or tested. Hyprland, fractional display scaling, native macOS windows and graphics behavior need separate desktop runs. [Avalonia desktop Linux guide](https://docs.avaloniaui.net/docs/platform-specific-guides/linux)

The Sandbox disables nullable analysis for its gameplay example. Runtime, editor and tooling retain nullable analysis. Required scene references need explicit validation independent of C# annotations.

[Edit a scene](../getting-started/editor.md) · [Packaging](releases.md)
