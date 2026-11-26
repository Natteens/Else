namespace Else;

internal static class SceneRuntime
{
    public static SceneData Capture(World world, ComponentRegistry registry, Guid id, string name,
        IReadOnlyList<GameObject>? selection = null)
    {
        var selected = selection ?? world.Objects;
        var members = new Dictionary<object, Guid>(ReferenceEqualityComparer.Instance);
        foreach (var obj in selected)
        {
            members.Add(obj, obj.PersistentId);
            foreach (var component in obj.Components)
                members.Add(component, component.PersistentId);
        }

        var objects = new ObjectData[selected.Count];
        var provenance = selected.Where(obj => obj.PrefabOrigin is not null).GroupBy(obj => obj.PrefabOrigin!.InstanceId)
            .Select(group => new PrefabInstanceData
            {
                SourceAsset = group.First().PrefabOrigin!.SourceAsset, InstanceId = group.Key,
                SourceFingerprint = group.First().PrefabOrigin!.SourceFingerprint,
                Objects = group.Select(obj => new PrefabObjectIdentity
                    { Source = obj.PrefabOrigin!.SourceObjectId, Instance = obj.PersistentId }).ToArray()
            }).ToArray();
        var scene = new SceneData { Version = SceneSerializer.CurrentVersion, Id = id, Name = name, Objects = objects,
            PrefabInstances = provenance };
        for (var i = 0; i < objects.Length; i++)
        {
            var obj = selected[i];
            var transform = obj.Transform;
            var position = transform.Position;
            var rotation = transform.Rotation;
            var scale = transform.Scale;
            var data = new ObjectData
            {
                Id = obj.PersistentId, Name = obj.Name, Active = obj.Active,
                Parent = transform.Parent is { } parent && members.ContainsKey(parent.Owner) ? parent.Owner.PersistentId : null,
                Transform = new TransformData
                {
                    Position = [position.X, position.Y, position.Z],
                    Rotation = [rotation.X, rotation.Y, rotation.Z, rotation.W],
                    Scale = [scale.X, scale.Y, scale.Z]
                },
                Components = new ComponentData[obj.Components.Count]
            };
            objects[i] = data;
            for (var j = 0; j < obj.Components.Count; j++)
            {
                var component = obj.Components[j];
                ComponentMetadata metadata;
                try { metadata = registry.Get(component.GetType()); }
                catch (InvalidOperationException error)
                {
                    throw new InvalidDataException($"{SceneValidator.ObjectPath(scene, data)}, component '{component.GetType()}' ({component.PersistentId}): {error.Message}", error);
                }
                var componentData = new ComponentData
                {
                    Id = component.PersistentId, Type = metadata.Id, Enabled = component.Enabled, Values = []
                };
                var path = SceneValidator.ComponentPath(scene, data, componentData);
                data.Components[j] = componentData with
                {
                    Values = ValueCodec.CaptureMembers(component, metadata.Schema, registry, ReferenceId, path)
                };
            }
        }
        return scene;

        Guid ReferenceId(object target) => members.TryGetValue(target, out var targetId) ? targetId :
            throw new InvalidDataException("Reference target is outside the captured scene or was removed.");
    }

    public static void Hydrate(World world, SceneData scene, ComponentRegistry registry,
        ReferenceRemappingContext? remapping = null, IReadOnlyDictionary<Guid, PrefabOrigin>? origins = null)
    {
        var objects = new Dictionary<Guid, GameObject>();
        var components = new Dictionary<Guid, Component>();
        foreach (var definition in scene.Objects)
        {
            var obj = world.StageObject(definition.Name, definition.Id, definition.Active);
            if (origins is not null && origins.TryGetValue(definition.Id, out var origin)) obj.PrefabOrigin = origin;
            if (scene.PrefabInstances is { } instances)
                foreach (var provenance in instances)
                    foreach (var identity in provenance.Objects)
                        if (identity.Instance == definition.Id)
                            obj.PrefabOrigin = new PrefabOrigin(provenance.SourceAsset, provenance.SourceFingerprint, provenance.InstanceId, identity.Source);
            objects.Add(definition.Id, obj);
            var transform = definition.Transform;
            obj.Transform.RestoreLocal(SceneValidator.VectorFrom(transform.Position),
                SceneValidator.QuaternionFrom(transform.Rotation), SceneValidator.VectorFrom(transform.Scale));
        }

        foreach (var definition in scene.Objects)
        {
            var obj = objects[definition.Id];
            if (definition.Parent is { } parent)
                obj.Transform.SetParent(objects[parent].Transform);
            foreach (var entry in definition.Components)
            {
                registry.TryResolve(entry.Type, out var metadata);
                var errors = new CleanupErrors();
                Component? component = null;
                try
                {
                    component = metadata.Construct();
                    if (component is null || component.GetType() != metadata.ClrType)
                        throw new InvalidOperationException($"Factory for '{metadata.Id}' must return a new instance of {metadata.ClrType.FullName}.");
                    if (component.HasOwner)
                        throw new InvalidOperationException("A component factory returned an instance that already belongs to an object.");
                    obj.StageComponent(component, entry.Id, entry.Enabled);
                }
                catch (Exception error)
                {
                    var path = SceneValidator.ComponentPath(scene, definition, entry);
                    errors.Add(new InvalidDataException($"{path}: construction failed: {error.GetBaseException().Message}", error));
                    if (component is { HasOwner: false } && component is IDisposable cleanup)
                        errors.Run(cleanup.Dispose);
                    errors.Throw();
                    throw;
                }
                components.Add(entry.Id, component);
            }
        }

        foreach (var definition in scene.Objects)
            foreach (var entry in definition.Components)
            {
                registry.TryResolve(entry.Type, out var metadata);
                ValueCodec.RestoreMembers(components[entry.Id], entry.Values, metadata.Schema, registry,
                    Resolve, SceneValidator.ComponentPath(scene, definition, entry), remapping);
            }

        object Resolve(Guid id, Type type) => type == typeof(GameObject) ? objects[id] : components[id];
    }
}
