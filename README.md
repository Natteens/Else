# Else

Else is a C# game engine for .NET 10. It gives game code a GameObject and Component model, hierarchical transforms, fixed and variable updates, typed input, versioned scenes, persistent asset identities, 2D rendering, native Box2D physics and typed animation, without requiring code to know about the native backends underneath.

The engine is in active development. Its public API changes between versions, and several areas are experimental. See [Current limitations](#current-limitations).

## Design

- **Runtime first.** Games reference `Else`. Backends, the asset importer, the project tool and the editor are separate assemblies that games do not need at runtime.
- **Composition.** Behavior is a `Component` added to a `GameObject`. Components are discovered from the game assembly, so ordinary game code needs no registration.
- **Explicit ownership.** A `World` owns its objects and their components. Physics simulations, graphics resources and input contexts have documented lifetimes and are released in a defined order.
- **Persistent identity.** Scenes and assets reference each other by GUID, stored in sidecar `.meta` files that belong in version control.
- **Typed data.** Animation tracks, scene values and generated input actions are strongly typed. Gameplay code reads actions such as `Input.Player.Move`, not raw key codes.

## Capabilities

| Area | Status | Notes |
| --- | --- | --- |
| GameObjects, components, transforms | Implemented | Deferred structural changes at a defined commit boundary. |
| Scenes and serialization | Implemented | Versioned scene files; typed value codecs; component references. |
| Assets and sprites | Implemented | PNG import, sprite regions, spritesheet slicing, manifests for shipped builds. |
| Input | Implemented | Input Action assets with generated typed access. |
| 2D rendering | Implemented | Sprites, cameras, screen-space rectangles, DebugDraw. |
| Physics | Implemented | Native Box2D 3.1.0 bodies, shapes, queries and events; geometric `CharacterMotor2D`. |
| Animation | Implemented, first version | Typed clips, interpolation, events, persistent `.anim` assets, blending by weight. See [the animation manual](docs/manual/animation.md). |
| Raylib backend | Supported | Default backend. OpenGL 3.3 through GLFW. |
| SDL_GPU backend | Experimental | Direct3D 12 and Vulkan. Custom sprite materials are available only here. |
| Editor | Experimental | Avalonia scene editor. Not required by games. |
| Aseprite import | Implemented subset | Build-time import of RGBA documents with normal layers, raw, compressed and linked cels, and tags. Other features are rejected. See [the Aseprite manual](docs/manual/aseprite.md). |
| Starter template | Implemented, repository-local | `dotnet new else` creates a standalone game project from a checkout. See [first game](docs/getting-started/first-game.md). |
| Audio, UI, networking, 3D rendering | Not implemented | Outside the current scope. |

## Example

```csharp
using System.Numerics;
using Else;

namespace MyGame;

public sealed class Mover : Component
{
    public float Speed = 4;

    private void Update() =>
        Transform.Position += new Vector3(Speed * Time.DeltaTime, 0, 0);
}
```

`Update` runs once per frame on the object's world thread. `Speed` is serialized with the component, so it can be authored in a scene.

## Build and run

Requirements: the .NET 10 SDK and a graphical desktop with an OpenGL 3.3 driver for the default backend.

```bash
dotnet restore Else.slnx
dotnet build Else.slnx --no-restore
dotnet test Else.slnx --no-build --no-restore
```

Run the Platformer, which includes animated character states and a playground scene:

```bash
dotnet run --project samples/Else.Platformer --no-restore -- raylib
dotnet run --project samples/Else.Platformer --no-restore -- direct3d12
dotnet run --project samples/Else.Platformer --no-restore -- vulkan
```

The Platformer controls are **A**/**D** to move, **Space** to jump, **S** to crouch, **J** to dash and **R** to reset.

## Start a game

Install the starter template from a checkout of this repository, then create a project in any folder:

```bash
dotnet new install templates/Else.Game
dotnet new else -n MyGame -o ~/games/MyGame --ElseRepository /path/to/Else
cd ~/games/MyGame
dotnet run
```

[Write your first game](docs/getting-started/first-game.md) explains the generated files and adds a component. The [project manual](docs/manual/projects.md) describes game projects, asset roots and the build integration.

## Samples

| Sample | Shows |
| --- | --- |
| `samples/Else.Sandbox` | Scene loading, input actions, a player controller. |
| `samples/Else.Platformer` | Character movement, a sprite-based animation state machine and a playground scene. |
| `samples/Else.PhysicsSample` | Dynamic and kinematic bodies, sensors, compound bodies and physics queries. |
| `samples/Else.GraphicsSample` | Sprites, a shared custom material and DebugDraw on SDL_GPU. |
| `samples/Else.Sandbox.SdlGpu` | The experimental SDL_GPU backend. |

## Documentation

- [Documentation index](docs/index.md)
- [Getting started](docs/getting-started/introduction.md)
- [Manual: scripting, scenes, assets, rendering, physics, animation](docs/index.md#user-manual)
- [Architecture for contributors](docs/development/architecture.md)
- [Building and repository layout](docs/development/building.md)

## Platform validation

| Platform | Build | Runtime |
| --- | --- | --- |
| Windows 10 x64 | Debug and Release verified | Raylib (OpenGL 3.3), SDL_GPU Direct3D 12 and Vulkan verified on an AMD Radeon GPU. |
| Linux x64 | Defined in CI, not verified here | Not verified. |
| macOS ARM64 and x64 | Defined in CI, not verified here | Not verified. |

The CI workflow in `.github/workflows/ci.yml` builds and tests on Windows, Linux and macOS. Results on Linux and macOS depend on that workflow run. Wayland, Metal and physical gamepads are not verified. See [platform status](docs/development/platforms.md).

## Current limitations

- The public API is pre-1.0 and can change between versions.
- Animation has no state machine, layers or reverse playback. Switch clips from code.
- The geometric `CharacterMotor2D` is not a Box2D body and does not appear in ordinary physics queries.
- Physics and rendering have no visual interpolation yet.
- Custom sprite materials exist only on SDL_GPU and are not persistent assets.
- The Aseprite importer supports only the subset listed in its manual. Groups, tilemaps, other blend modes, indexed color and tag repeat counts are rejected.
- The starter template is installed from a repository checkout. Packages and external template sources are not published.

## Contributing

Read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request. Changes need tests for the behavior they change. Documentation examples are compiled by `tools/check-docs.py`.

## License

Else is released under the [MIT License](LICENSE). Copyright (c) 2026 Nathan Miranda.

Dependencies keep their own licenses, which the MIT License does not change. Raylib and Raylib-cs are zlib-licensed, SDL3 is zlib-licensed, and Box2D is MIT-licensed. The Platformer character sheets are CC0 1.0. Some other sample art has no recorded source and is not covered by the MIT License. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for every dependency and asset, and the notices linked from it.
