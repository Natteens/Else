# Contributing to Else

Use the .NET 10 SDK and run these commands from the repository root:

```sh
dotnet restore Else.slnx
dotnet build Else.slnx --no-restore
dotnet test Else.slnx --no-build --no-restore
```

Keep changes focused and follow the surrounding C# style. Use PascalCase for public members, `_camelCase` for private fields, and descriptive names. Keep nullable reference types enabled. Write code and documentation in English.

For behavior changes, add or update a test that exercises the public behavior or a relevant invariant. Use the headless test platform for deterministic runtime coverage. Changes to windowing, rendering or device support also need a desktop smoke test on the affected platform where available.

Update the manual when a public contract changes. Record design proposals separately under `docs/design/`. Include the motivation, affected behavior and verification results when submitting a change.

Run `python3 tools/check-docs.py` to check local Markdown links and compile C# examples. The desktop CI matrix builds Debug and Release, runs runtime and editor logic tests, and checks that published games exclude editor dependencies. Use the [desktop editor guide](docs/getting-started/editor.md) for interactive verification and the [packaging guide](docs/development/releases.md) for package preparation.

[Build and layout](docs/development/building.md) · [Testing](docs/development/testing.md)
