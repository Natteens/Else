# Input actions

Game projects normally use [Input Action assets and generated input](input-assets.md). The manual setup below is available to advanced hosts.

In `IGame.Initialize`, call `InputContext.CreateMap(name)` and register actions with the map. Keep the returned `InputAction<T>` handles in game code and pass them to components. The project host builds the same runtime actions from the selected input asset.

| Action | Value | Binding factories |
| --- | --- | --- |
| `AddButton` | `bool` | `Key`, `Button`, `Axis` |
| `AddAxis` | `float` | `Key`, `Button`, `Axis` |
| `AddVector2` | `Vector2` | `Digital2D`, `Stick` |

Map names are unique within the context and action names are unique within their map. Names are case-sensitive. Register at least one binding per action. An action uses the strongest binding by squared magnitude, breaking ties by declaration order. Digital diagonals normalize by default. Sticks use radial dead zones and cap magnitude at one. Scalar axes use an absolute dead zone. Gamepad triggers return values from zero to one.

`Value` is the latest sample. `IsHeld` means the value is nonzero. `WasPressed` and `WasReleased` indicate transitions between zero and nonzero. Unfocused or unavailable devices read neutral. A held control on focus return can generate a new press. Disabling a map clears values and edges immediately. Re-enabling it seeds held state at the next sample without a press. Run shutdown resets all handles to neutral.

Variable updates see the edges of the current frame. The first available fixed pass sees pending edges accumulated since the previous fixed pass. All listeners in that pass see the same edges. A press and a release can both be true, and repeated transitions of the same kind coalesce. Later fixed passes in the same frame have no edges. A tap that starts and ends between samples can be missed.

[Complete input and movement example](../getting-started/first-game.md)
