# Write your first game

This guide creates a game from the Else starter template, runs it, and adds a component. It uses a checkout of this repository as the engine source.

## Requirements

- The .NET 10 SDK.
- A graphical desktop. Windows is the verified platform; see [platform status](../development/platforms.md).
- A checkout of this repository.

## Create the project

Install the starter template once from the checkout:

```bash
dotnet new install templates/Else.Game
```

Create a game in any folder. Pass the path of your checkout as `ElseRepository`:

```bash
dotnet new else -n MyGame -o ~/games/MyGame --ElseRepository /path/to/Else
```

The project name is used as the C# namespace, so it must be a valid C# identifier: letters, digits and underscores, not starting with a digit. `dotnet new` does not check this. A name such as `2D Game` generates a project that fails to build.

Build and run it:

```bash
cd ~/games/MyGame
dotnet run
```

The window shows a filled green disc at the origin, drawn by `DebugDraw` from the `Spinner` component. The disc is a circle, so its rotation is not visible. The startup scene has an orthographic camera and one spinner object.

## What the template creates

| File | Purpose |
| --- | --- |
| `MyGame.csproj` | An SDK project that references the engine and the project tool from `ElseRepository`. |
| `MyGame.elseproject` | The project manifest: name, asset root, startup scene and window settings. |
| `Program.cs` | The entry point. It runs the built runtime manifest from `ElseContent/`. |
| `Scripts/Spinner.cs` | A minimal component. Add your own components beside it. |
| `Assets/Scenes/Main.scene` | The startup scene, with a camera and a `Spinner` object. |
| `Assets/**/*.meta` | Persistent identities for the asset folders and scene. Keep them in version control. |

Each generated project receives its own identities, so independently created projects do not share scene or asset IDs.

The build prepares the asset manifest and copies the runtime content to `ElseContent/` next to the executable. Run `dotnet build` again after you add or change scenes, PNG files or inputs.

## Add a component

Any public class that derives from `Component` in the game assembly is discovered automatically. Create `Scripts/Mover.cs`:

```csharp
using System.Numerics;
using Else;

namespace MyGame;

public sealed class Mover : Component
{
    /// <summary>Movement speed in world units per second.</summary>
    public float Speed = 2;

    private void Update() => Transform.Position += new Vector3(Speed * Time.DeltaTime, 0, 0);
}
```

Attach it to an object in the scene. Use the editor's **Add Component** command, or add a component entry to `Main.scene` with a new GUID as its `id` and `"type": "MyGame.Mover"`. Run `dotnet run` again.

Lifecycle methods are optional. Declare `Awake`, `Start`, `Update`, `FixedUpdate` or `OnDestroy` as private, parameterless `void` methods. See [Components and lifecycle](../manual/components.md).

## The Sandbox sample

The repository's `samples/Else.Sandbox` project shows input actions and a player controller. Run it from the checkout root:

```bash
dotnet run --project samples/Else.Sandbox
```

[Game projects](../manual/projects.md) · [Components and lifecycle](../manual/components.md) · [Input Action assets](../manual/input-assets.md) · [Animation](../manual/animation.md)
