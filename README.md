# Else

Else is a C# game engine for .NET 10. Game code is built from `GameObject`s and `Component`s, with scenes, typed input, 2D rendering, Box2D physics and animation. The engine is under active development, and its API may change.

## Try a sample

Clone the repository, install the .NET 10 SDK, then run the Platformer:

```sh
dotnet run --project samples/Else.Platformer
```

The sample includes a small movement course and a character animated from Aseprite tags. Use **A/D** to move, **Space** to jump, **S** to crouch, **J** to dash and **R** to reset. The default Raylib backend needs a desktop with an OpenGL 3.3 driver. SDL_GPU's Direct3D 12 and Vulkan backends are experimental.

## Write gameplay code

This snippet shows only the movement portion of the [Sandbox player controller](samples/Else.Sandbox/Assets/Scripts/PlayerController.cs). In the full controller, `Move` is populated from the generated `Input.Player.Move` action before this step:

```csharp
using System.Numerics;
using Else;

public sealed class PlayerController : Component
{
    public float Speed = 3.5f;

    public Vector2 Move;

    private void Update() =>
        Transform.Position += new Vector3(Move.X, -Move.Y, 0) * Speed * Time.DeltaTime;
}
```

In the sample, Else generates `Input.Player.Move` from an input asset that maps keys and a gamepad stick. The [first game guide](docs/getting-started/first-game.md) walks through creating a project and adding a component.

## Create a game

The starter template is installed from this checkout and references the engine source here. Else is not published as a `dotnet new` package.

```sh
dotnet new install templates/Else.Game
dotnet new else -n MyGame -o ./MyGame --ElseRepository /path/to/Else
cd MyGame
dotnet run
```

Use a valid C# identifier for `MyGame`. See the [project guide](docs/manual/projects.md) for the generated project and asset workflow.

## Explore and contribute

The [Platformer](samples/Else.Platformer/README.md), [Physics sample](samples/Else.PhysicsSample/README.md) and [Graphics sample](samples/Else.GraphicsSample/README.md) demonstrate current runtime workflows. Start with the [documentation index](docs/index.md) for the manual and architecture, or read [CONTRIBUTING.md](CONTRIBUTING.md) to build and contribute to the repository.

Else's editor is experimental. Windows is the only platform with runtime verification so far. See [platform status](docs/development/platforms.md) for backend and platform details.

## License

Else is released under the [MIT License](LICENSE). Copyright (c) 2026 Nathan Miranda. Third-party code and sample assets have separate terms. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
