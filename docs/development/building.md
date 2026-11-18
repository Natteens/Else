# Building Else

Use the .NET 10 SDK. The repository's `NuGet.Config` supplies the restore source, and `Directory.Build.props` defines the shared version.

```sh
dotnet restore Else.slnx
dotnet build Else.slnx --no-restore
dotnet build Else.slnx -c Release --no-restore
```

## Repository layout

| Path | Responsibility |
| --- | --- |
| `src/Else/Core` | Application setup, loop, ownership and shutdown |
| `src/Else/Platform` | Native platform boundary and Raylib adapter |
| `src/Else/Timing` | Runtime clock and fixed-step scheduling |
| `src/Else/World` | Objects, components, transforms and callback dispatch |
| `src/Else/Input` | Physical snapshots, bindings, maps and actions |
| `src/Else/Projects` | Project configuration and game startup |
| `src/Else/Assets` | Asset IDs, sidecars, authoring and runtime lookup |
| `src/Else.ProjectTool` | Build-only input generation and content preparation |
| `src/Else/Graphics` | Public drawing surface |
| `src/Else/Serialization` | Component registry, member metadata and value codecs |
| `src/Else/Scenes` | Scene documents, validation, capture and instantiation |
| `samples/Else.Sandbox` | Desktop gameplay example |
| `tests/Else.Tests` | Headless unit and integration tests |

## Project builds

Set `ElseProjectFile` and `ElseProjectTool` in the gameplay executable's MSBuild project. Reference the tooling project with `ReferenceOutputAssembly="false"` and `Private="false"`, and import `Else.Project.targets`. See the [Sandbox project file](../../samples/Else.Sandbox/Else.Sandbox.csproj) for the working setup.

Run the authoring refresh after adding managed assets:

```sh
dotnet run --project src/Else.ProjectTool -- refresh samples/Else.Sandbox/Else.Sandbox.elseproject
```

A normal build validates existing sidecars and writes `Input.g.cs`, a runtime manifest and the supported content beneath the intermediate directory. MSBuild includes the generated source and copies the manifest and content to `ElseContent` for build and publish. Run a normal build after opening the project or changing the input schema to update IDE completion. The design-time build consumes the last generated file.

## API reference

Put non-obvious contracts next to public declarations in XML comments. Cover units, scope, lifecycle, invalid states and exceptions where relevant. The manual owns usage examples and cross-system behavior.

To produce XML for a future reference tool, build the engine with `dotnet build src/Else/Else.csproj -p:GenerateDocumentationFile=true`. The XML will be written alongside the assembly. Undocumented public members may produce CS1591 during this opt-in build.

[Conventions](../../CONTRIBUTING.md) · [Testing](testing.md)
