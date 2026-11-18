# Scenes

A `.scene` file describes a world as versioned JSON. Load the data with a component registry, then instantiate its content into a world. Loading validates data without creating gameplay instances.

The [Else Editor](../getting-started/editor.md) edits the same scene format without running gameplay. Ordinary saves retain the scene identity. Save As creates a fresh scene identity and asset sidecar while retaining the persistent identities of objects and components inside the copy.

## Register and load

Register each component once per registry. Use a public parameterless constructor or provide a factory that returns a fresh instance of the registered type. Use a factory to supply runtime dependencies such as typed input handles.

```csharp
using Else;

static class SceneExample
{
    public static void LoadInto(World world, string path)
    {
        var registry = new ComponentRegistry();
        registry.Register<Marker>("Example.Marker", aliases: ["Example.LegacyMarker"]);
        var asset = SceneSerializer.Load(path, registry);
        SceneSerializer.InstantiateInto(world, asset, registry);
    }
}

public sealed class Marker : Component
{
    public float Size = 24f;
}
```

Call the helper from `IGame.Initialize` with the supplied empty world. The explicit type ID is independent of the CLR type name and assembly version. Omitting the ID uses the CLR full name, so a CLR rename needs an alias or a scene migration. Abstract and generic component types cannot register. Only registered types can be constructed.

`SceneSerializer.Instantiate(asset, registry)` creates a separate world owned by the caller. `InstantiateInto(world, asset, registry)` requires an idle, empty destination with no assigned scene identity. Load or instantiate a candidate separately to keep an existing running world available if validation or activation fails.

## Capture and save

Call `SceneSerializer.Capture(world, registry, "Main")` on the idle world's owning thread, then `SceneSerializer.Save(path, asset, registry)`. Capture requires every attached component type to be registered. Save validates the document, writes and flushes a temporary file beside the destination, then moves it over the target. A failed validation or serialization leaves the original file intact. Replacement guarantees depend on the filesystem.

Version 1 stores `version`, `id`, `name`, and an ordered `objects` array. Each object stores its GUID, name, active flag, parent GUID or null, local transform arrays, and ordered `components`. Each component stores its GUID, registered `type`, enabled flag, and `values` object. See the [Sandbox asset](../../samples/Else.Sandbox/Assets/Scenes/Main.scene) for the complete shape. Unknown versions, types or members, duplicate keys or IDs, invalid transforms and unresolved references fail validation.

A scene's GUID identifies the asset and is carried by its runtime world. Capturing a new world assigns a scene GUID on the first successful capture. Object and component GUIDs are stable within their separate identity scopes in a scene. Loading copies those identities into each independent world, where they resolve to that world's instances. Each instantiated object and component receives a fresh [runtime ObjectId](game-objects.md#runtime-identity). `GameObject.PersistentId` and `Component.PersistentId` identify serialized instances. The registered type key identifies the component type. Future assets and prefab source-to-instance relationships need separate identity contracts.

## Lifecycle

Instantiation validates identities, hierarchy and serialized values before construction. It creates all objects and components, links transforms, restores values and resolves references before calling `Awake`. Scene attachment traverses roots in document order, then parents before children. Components on each object attach in document order. Scene activation fields are local. A component under an inactive ancestor still receives `Awake`. Each component runs `Awake` followed by `OnEnable` if effectively active. `Start` waits for the first eligible update. The usual deferred mutation rules apply during activation.

If construction or activation fails, the destination is disposed. Components that entered `Awake` receive normal teardown. Staged components that never entered `Awake` skip gameplay callbacks and are disposed if they implement `IDisposable`. Release normal gameplay resources through lifecycle cleanup. User factories, setters and callbacks can have external side effects that survive a failed load.

[Component lifecycle](components.md) · [Serialization and references](serialization.md)
