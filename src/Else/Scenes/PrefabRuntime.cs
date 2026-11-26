namespace Else;

internal static class PrefabRuntime
{
    internal static GameObject Instantiate(World world, PrefabAsset prefab, ComponentRegistry registry, Transform? parent)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(registry);
        parent?.Owner.CheckAlive();
        if (parent is not null && parent.Owner.World != world)
            throw new ArgumentException("Prefab parent must belong to the target world.", nameof(parent));
        SceneValidator.Validate(prefab.Data, registry);
        var remapping = new ReferenceRemappingContext();
        var identity = new Dictionary<Guid, Guid>();
        var componentIdentity = new Dictionary<Guid, Guid>();
        var objects = prefab.Data.Objects.Select(item =>
        {
            var id = Guid.NewGuid(); identity.Add(item.Id, id);
            foreach (var component in item.Components) componentIdentity.Add(component.Id, Guid.NewGuid());
            return item with { Id = id, Parent = item.Parent is { } p ? identity.GetValueOrDefault(p) : null,
                Components = item.Components.Select(component => component with { Id = componentIdentity[component.Id] }).ToArray() };
        }).ToArray();
        for (var i = 0; i < objects.Length; i++)
            if (prefab.Data.Objects[i].Parent is { } sourceParent)
                objects[i] = objects[i] with { Parent = identity[sourceParent] };
        foreach (var pair in identity) remapping.Add(pair.Key, pair.Value, typeof(GameObject));
        foreach (var pair in componentIdentity) remapping.Add(pair.Key, pair.Value, typeof(Component));
        var clone = prefab.Data with { Id = Guid.NewGuid(), Name = prefab.Data.Name, Objects = objects };
        var instanceId = Guid.NewGuid();
        var origins = identity.ToDictionary(pair => pair.Value,
            pair => new PrefabOrigin(prefab.Id, prefab.Fingerprint, instanceId, pair.Key));
        GameObject? root = null;
        world.HydratePrefab(
            () => SceneRuntime.Hydrate(world, clone, registry, remapping, origins),
            () =>
            {
                root = world.Objects.Single(obj => origins.ContainsKey(obj.PersistentId) && obj.Transform.Parent is null);
                if (parent is not null) root.Transform.Parent = parent;
            });
        return root!;
    }
}
