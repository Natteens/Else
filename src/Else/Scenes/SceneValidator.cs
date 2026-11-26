using System.Numerics;

namespace Else;

internal static class SceneValidator
{
    public static void Validate(SceneData scene, ComponentRegistry? registry)
    {
        string path = $"Scene '{scene.Name}' ({scene.Id})";
        if (scene.Version != SceneSerializer.CurrentVersion)
            throw Error(path, $"unsupported scene version {scene.Version}.");
        if (scene.Id == Guid.Empty || string.IsNullOrWhiteSpace(scene.Name) || scene.Objects is null)
            throw Error(path, "a nonempty id, name and objects array are required.");

        var objects = new Dictionary<Guid, ObjectData>();
        var components = new Dictionary<Guid, ComponentMetadata?>();
        foreach (var obj in scene.Objects)
        {
            if (obj is null)
                throw Error(path, "objects cannot contain null.");
            string objectPath = ObjectPath(scene, obj);
            if (obj.Id == Guid.Empty || !objects.TryAdd(obj.Id, obj))
                throw Error(objectPath, "empty or duplicate object id.");
            if (string.IsNullOrWhiteSpace(obj.Name) || obj.Components is null)
                throw Error(objectPath, "a name and components array are required.");

            ValidateTransform(obj.Transform, objectPath);
            foreach (var component in obj.Components)
            {
                if (component is null)
                    throw Error(objectPath, "components cannot contain null.");
                string componentPath = ComponentPath(scene, obj, component);
                ComponentMetadata? metadata = null;
                if (string.IsNullOrWhiteSpace(component.Type) || registry is not null && !registry.TryResolve(component.Type, out metadata))
                    throw Error(componentPath, "component type is missing or not registered.");
                if (component.Id == Guid.Empty || !components.TryAdd(component.Id, metadata))
                    throw Error(componentPath, "empty or duplicate component id.");
                if (component.Values is null)
                    throw Error(componentPath, "a values object is required.");
            }
        }

        if (scene.PrefabInstances is { } prefabInstances)
        {
            var instanceIds = new HashSet<Guid>();
            foreach (var prefab in prefabInstances)
            {
                if (prefab is null || prefab.SourceAsset.IsEmpty || string.IsNullOrWhiteSpace(prefab.SourceFingerprint) ||
                    prefab.InstanceId == Guid.Empty || prefab.Objects is null ||
                    !instanceIds.Add(prefab.InstanceId))
                    throw Error(path, "prefab provenance requires unique instance IDs, a source asset and an object map.");
                var sources = new HashSet<Guid>();
                var instances = new HashSet<Guid>();
                foreach (var identity in prefab.Objects)
                    if (identity is null || identity.Source == Guid.Empty || identity.Instance == Guid.Empty ||
                        !sources.Add(identity.Source) || !instances.Add(identity.Instance) || !objects.ContainsKey(identity.Instance))
                        throw Error(path, "prefab provenance contains an invalid or duplicate object identity mapping.");
            }
        }

        var finished = new HashSet<Guid>();
        var chain = new HashSet<Guid>();
        foreach (var obj in scene.Objects)
        {
            var current = obj;
            while (!finished.Contains(current.Id))
            {
                if (!chain.Add(current.Id))
                    throw Error(ObjectPath(scene, current), "parent hierarchy contains a cycle.");
                if (current.Parent is not { } parent)
                    break;
                if (!objects.TryGetValue(parent, out var next))
                    throw Error(ObjectPath(scene, current), $"parent '{parent}' does not exist.");
                current = next;
            }
            finished.UnionWith(chain);
            chain.Clear();

            if (registry is null)
                continue;
            foreach (var component in obj.Components)
                ValueCodec.RestoreMembers(null, component.Values, components[component.Id]!.Schema, registry,
                    ValidateReference, ComponentPath(scene, obj, component));
        }

        object? ValidateReference(Guid id, Type type)
        {
            if (type == typeof(GameObject))
            {
                if (!objects.ContainsKey(id))
                    throw new InvalidDataException($"Object reference '{id}' does not exist in this scene.");
            }
            else if (!components.TryGetValue(id, out var metadata) || metadata is null)
                throw new InvalidDataException($"Component reference '{id}' does not exist in this scene.");
            else if (!type.IsAssignableFrom(metadata.ClrType))
                throw new InvalidDataException($"Component '{id}' is '{metadata.Id}', which is incompatible with {type}.");
            return null;
        }
    }

    private static void ValidateTransform(TransformData transform, string path)
    {
        if (transform is null || !Finite(transform.Position, 3) ||
            !Finite(transform.Rotation, 4) || !Finite(transform.Scale, 3))
            throw Error(path, "transform requires finite position, rotation and scale arrays of lengths 3, 4 and 3.");
        if (!float.IsNormal(QuaternionFrom(transform.Rotation).LengthSquared()))
            throw Error(path, "rotation must be a nonzero quaternion with a finite, normal squared length.");
    }

    private static bool Finite(float[]? values, int count) =>
        values?.Length == count && Array.TrueForAll(values, float.IsFinite);

    internal static Vector3 VectorFrom(float[] values) => new(values[0], values[1], values[2]);
    internal static Quaternion QuaternionFrom(float[] values) => new(values[0], values[1], values[2], values[3]);

    internal static string ObjectPath(SceneData scene, ObjectData obj) =>
        $"Scene '{scene.Name}' ({scene.Id}), object '{obj.Name}' ({obj.Id})";

    internal static string ComponentPath(SceneData scene, ObjectData obj, ComponentData component) =>
        $"{ObjectPath(scene, obj)}, component '{component.Type}' ({component.Id})";

    private static InvalidDataException Error(string path, string message) => new($"{path}: {message}");
}
