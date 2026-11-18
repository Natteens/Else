# Build and run Else

Use a local checkout and the .NET 10 SDK. To run the Sandbox, use a graphical desktop with a working OpenGL driver. See [Platforms](../development/platforms.md) for native requirements and verification status.

From the checkout root, run:

```sh
dotnet restore Else.slnx
dotnet build Else.slnx --no-restore
dotnet run --project samples/Else.Sandbox --no-build --no-restore
```

Move the sprite with **WASD** or the first gamepad's left stick. Reset with **R** or the gamepad's south face button. Press **Escape** or close the window to exit.

[Write your first game](first-game.md)
