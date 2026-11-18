# Else Engine

Else is a lightweight, open-source, cross-platform game engine for C# developers. The current development version includes a desktop application loop, component-based game objects, hierarchical transforms, fixed and variable updates, typed input actions, world-space sprite rendering and versioned scenes. The Sandbox loads its initial world from a scene asset.

## Quick start

Install the .NET 10 SDK. To run the Sandbox, use a graphical desktop with an OpenGL-capable driver.

```sh
dotnet restore Else.slnx
dotnet build Else.slnx --no-restore
dotnet run --project samples/Else.Sandbox --no-build --no-restore
```

Move the sprite with **WASD** or the first gamepad's left stick. Reset with **R** or the gamepad's south face button. Close the window or press **Escape** to exit.

Components use optional lifecycle methods. This component draws a square at its object's world position:

```csharp
using System.Numerics;
using Else;

sealed class Marker : Component
{
    private void Render()
    {
        var position = Transform.WorldPosition;
        Graphics2D.FillRectangle(new Vector2(position.X, position.Y),
            new Vector2(40, 40), new Color32(78, 209, 171));
    }
}
```

[Documentation](docs/index.md) · [Scene editor](docs/getting-started/editor.md) · [First game](docs/getting-started/first-game.md) · [Platform verification](docs/development/platforms.md) · [Contributing](CONTRIBUTING.md)
