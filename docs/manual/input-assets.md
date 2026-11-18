# Input Action assets

An `.input` file contains a JSON document with `version: 1` and ordered `maps`. Maps contain `id`, `name`, optional `identifier` and `enabled`, and `actions`. Actions contain persistent IDs, names, optional identifiers, a `kind`, and their `bindings`. Keep map, action and binding GUIDs when renaming or rebinding. See the [Sandbox controls](../../samples/Else.Sandbox/Assets/Input/Controls.input).

| Action kind | Generated value |
| --- | --- |
| `vector2` | `Vector2` |
| `scalar` | `float` |
| `button` | `InputAction<bool>` with press, hold and release queries |

Bindings carry a GUID, `kind` and `controls` list. Keyboard `key` and gamepad `button` accept one control name. `axis` accepts one axis and `stick` accepts two. `digital2d` takes left, right, up and down keys. Use `pad` on gamepad bindings, `deadZone` on analog bindings and `normalize` on digital composites. Control names use exact enum casing. The runtime validates dimensions, options, controls, IDs and names before configuring any maps.

Names become C# members by default. Provide a distinct `identifier` for display names with spaces, punctuation, leading digits, keywords or Unicode. Generated identifiers use ASCII letters, digits and underscores and start with an uppercase ASCII letter. This makes reserved keywords and invalid leading characters ineligible. Case-folded collisions and reserved helper names such as `Actions`, `Enable`, and `Disable` fail validation. Choose a generated namespace free of conflicting gameplay types.

## Gameplay

The project selects one asset for its generated facade. These members are generated for the Sandbox:

```csharp
using System.Numerics;
using Else.Sandbox;

static class InputExample
{
    public static Vector2 Move() => Input.Player.Move;
    public static float Throttle() => Input.Vehicle.Throttle;
    public static bool ResetPressed() => Input.Player.Reset.WasPressed;
}
```

Use `Input.Player.Actions.Move` for the underlying typed action, and `Input.Player.Enable()` and `Disable()` for map activation. Accessors resolve stable IDs against the active context on the application thread. They allocate no wrappers and capture no handles between runs. Outside an active run, access throws. Advanced hosts can load an input asset into a specific `InputContext` and retrieve handles explicitly.

Generated source changes when the exposed names, types, order or embedded identities change. Binding-only edits leave that source identical. Rebuild to refresh runtime content. [Build integration](../development/building.md#project-builds) · [Input sampling and edge semantics](input.md)
