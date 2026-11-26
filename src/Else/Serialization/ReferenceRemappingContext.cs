namespace Else;

internal sealed class ReferenceRemappingContext
{
    private readonly Dictionary<Guid, Guid> _objects = [];
    private readonly Dictionary<Guid, Guid> _components = [];

    internal void Add(Guid source, Guid instance, Type type)
    {
        var map = type == typeof(GameObject) ? _objects : _components;
        map.Add(source, instance);
    }

    internal bool TryRemap(Guid id, Type type, out Guid mapped)
    {
        var map = type == typeof(GameObject) ? _objects : _components;
        return map.TryGetValue(id, out mapped);
    }

    internal Guid Remap(Guid id, Type type)
    {
        var map = type == typeof(GameObject) ? _objects : _components;
        return map.TryGetValue(id, out var mapped) ? mapped :
            throw new InvalidDataException($"Prefab reference '{id}' of type {type.Name} points outside the prefab hierarchy.");
    }
}
