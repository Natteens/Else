# Prefabs

A prefab is a versioned snapshot of a GameObject hierarchy. In a project, create one through the asset database so its `.prefab` file and `.meta` identity are indexed together, then load and instantiate it:

```csharp
using Else;

public static class EnemyFactory
{
    public static GameObject Spawn(World world, AssetDatabase assets, ComponentRegistry components, AssetId prefabId)
    {
        var prefab = assets.LoadPrefab(prefabId, components);
        return prefab.Instantiate(world, components);
    }
}
```

Create the file with `assets.CreatePrefab("Prefabs/Enemy.prefab", root, components)`. `PrefabSerializer.Save` is also available when a tool already manages the persistent `AssetId` and destination path.

Capture uses the scene serializer's component schemas. Object and component references within the captured hierarchy are remapped for each instance. References outside the hierarchy are rejected. External asset references and ordinary strings are retained as serialized. Supported reference shapes include component members, arrays, lists and nested serializable structs.

Each instance receives new persistent GameObject and Component IDs. Instantiate prefabs while the world is idle. Its scene provenance records the source asset ID, source object IDs, instance object IDs and a source fingerprint. The scene stores the full current hierarchy. Saving and loading that scene uses the snapshot and does not read or rewrite the source prefab. Existing scenes without provenance remain valid.

Changes to an instance are saved with the scene snapshot. They do not update the source prefab, and edits to the source do not propagate to saved scenes. Missing source assets do not prevent scene loading. Nested prefabs, override tracking and update propagation are not implemented.
