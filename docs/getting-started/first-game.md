# Write your first game

Use the [Sandbox project](../../samples/Else.Sandbox/Else.Sandbox.elseproject) and its [.NET project file](../../samples/Else.Sandbox/Else.Sandbox.csproj) as a starting point. The executable selects the gameplay assembly, and the project file sets the startup scene and input asset. Run the usual .NET build to prepare the manifest and generated input.

A gameplay component can be an ordinary public class with optional lifecycle methods:

```csharp
using System.Numerics;
using Else;

namespace MyGame;

public sealed class Marker : Component
{
    /// <summary>Square side length in screen pixels.</summary>
    public float Size = 40;
    /// <summary>The camera that maps this object's world position to the screen.</summary>
    public Camera2D? Camera;

    private void Render()
    {
        if (Camera is null)
            return;
        var world = Transform.WorldPosition;
        var center = Camera.WorldToScreen(new Vector2(world.X, world.Y), Graphics2D.DrawingSize);
        Graphics2D.FillRectangle(center - new Vector2(Size, Size) / 2,
            new Vector2(Size, Size), new Color32(78, 209, 171));
    }
}
```

Save the class as `samples/Else.Sandbox/Assets/Scripts/Marker.cs`. The SDK project compiles every `.cs` file under its folder, so no extra step is needed for code; build with `dotnet build samples/Else.Sandbox`. Run the [authoring refresh](../development/building.md#project-builds) only after adding or changing managed assets such as scenes, inputs or PNG files. Open the project in the [editor](editor.md) with the built gameplay DLL passed to `--assembly`. Select an object in **Hierarchy**, search for **Marker** under **Add Component**, and attach it. Assign the scene's **Camera2D** to **Camera**; without it the marker draws nothing. **Size** is in screen pixels, so the marker keeps its size when the camera zooms. Set the object's local position and save the scene.

For world-space movement, see the [Sandbox Player Controller](../../samples/Else.Sandbox/Assets/Scripts/PlayerController.cs). To use your own art, add a PNG with [texture metadata](../manual/textures-and-sprites.md), attach **Sprite Renderer** to an object and choose the PNG's sprite in the Inspector. The scene needs a Camera2D to draw sprites in the standalone player.

## Run the game

From the checkout root:

```sh
dotnet run --project samples/Else.Sandbox
```

The build prepares the current startup scene, imported resources and generated inputs for distribution.

[Game projects](../manual/projects.md) · [Components and lifecycle](../manual/components.md) · [Input Action assets](../manual/input-assets.md)
