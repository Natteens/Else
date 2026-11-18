# Testing

After building the solution, run the matching configuration:

```sh
dotnet test Else.slnx --no-build --no-restore
dotnet test Else.slnx -c Release --no-build --no-restore
```

`Else.Tests` uses xUnit with a controlled clock, simulated physical devices and a headless platform. The Sandbox integration test checks the positions sent to the renderer after simulated movement and reset. Headless CI builds and tests both configurations on Windows, Linux and macOS.

## Desktop smoke test

1. [Run the Sandbox](../getting-started/installation.md) from a graphical desktop.
2. Check that the sprite appears with its antenna at the top and the background visible around it. Move and reset it with the keyboard and then a physical gamepad.
3. Close the window. Confirm that Raylib reports normal cleanup and the process exits successfully.

Record the OS, architecture, driver and input devices alongside results. See [Platforms](platforms.md) for existing coverage.
