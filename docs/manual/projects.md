# Game projects

A game project pairs an ordinary .NET executable with an editable `.elseproject` JSON file. Use relative paths within the project. The [Sandbox project](../../samples/Else.Sandbox/Else.Sandbox.elseproject) is a complete example.

| Field | Purpose |
| --- | --- |
| `version` | Project schema version, currently 1 |
| `name` | Display name |
| `assetRoot` | Portable path to the managed asset directory, relative to the project file |
| `startupScene` | Asset GUID of the startup scene |
| `input` | Optional GUID of the default Input Action asset |
| `inputNamespace` | C# namespace for generated input when `input` is set |
| `settings` | Optional [application settings](application.md) |

Select gameplay assemblies explicitly at the host entry point. The startup path is relative to the executable, or an absolute path supplied by the host.

```csharp
using Else;
using System.Reflection;

new Application().RunProject("ElseContent/Project.runtime.json", Assembly.GetExecutingAssembly());
```

The built manifest lists native runtime content. It travels beside an `Assets` directory under `ElseContent`. Runtime startup resolves the selected scene and input, discovers components in the assemblies passed to the host, validates the documents and enters the usual application loop. The default input context is populated before scene callbacks run. Startup from an editable `.elseproject` reads its sidecars without creating any. Use the manifest in distributed builds.

## Component discovery

Public concrete, non-generic component classes in the selected assemblies are discovered, including nested classes whose declaring types are public. Eligible classes need a public parameterless constructor or an explicit factory registered first. Discovery inspects metadata without constructing components. The default serialized key is the CLR full name. Collisions between assemblies fail registration.

Use `[ComponentType("Stable.Key", "Former.Key")]` to keep a stable key or recognize an earlier key. The Sandbox uses this attribute to preserve its existing scene key. A source file's `AssetId` identifies the file independently of the types in it. Renaming a CLR type using the default key requires an alias or a scene migration.

For factories, tests or custom initialization, use `ComponentRegistry.Register<T>()`, then `Discover(assemblies)` to register the remaining types. Explicit registrations take precedence for their CLR type. Use [IGame](application.md) for a custom host.

[First game](../getting-started/first-game.md) · [Assets](assets.md) · [Build integration](../development/building.md#project-builds)
