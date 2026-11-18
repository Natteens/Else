using System.Security.Cryptography;
using System.Text.Json;

namespace Else.Editor;

internal sealed class SceneDocument
{
    private readonly ComponentRegistry _registry;
    private readonly Stack<SceneData> _undo = new();
    private readonly Stack<SceneData> _redo = new();
    private SceneData _saved;
    private byte[] _diskHash;

    public SceneDocument(string path, AssetId asset, ComponentRegistry registry)
    {
        Path = path;
        Asset = asset;
        _registry = registry;
        _diskHash = Fingerprint(path);
        Data = SceneSerializer.ReadAuthored(path).Data;
        if (!Fingerprint(path).AsSpan().SequenceEqual(_diskHash))
            throw new IOException("The scene changed while it was being opened.");
        if (Data.Id != asset.Value)
            throw new InvalidDataException("Scene and sidecar identities disagree.");
        _saved = Data;
    }

    public string Path { get; private set; }
    public AssetId Asset { get; private set; }
    public Guid Id => Data.Id;
    public string Name => Data.Name;
    public SceneData Data { get; private set; }
    public long Revision { get; private set; }
    public bool Dirty => !ReferenceEquals(Data, _saved);
    public bool CanUndo => _undo.Count != 0;
    public bool CanRedo => _redo.Count != 0;
    public event Action? Changed;

    public Guid Create(Guid? parent = null)
    {
        var obj = new ObjectData
        {
            Id = Guid.NewGuid(), Name = "GameObject", Active = true, Parent = parent, Components = [],
            Transform = new() { Position = [0, 0, 0], Rotation = [0, 0, 0, 1], Scale = [1, 1, 1] }
        };
        Apply(Data with { Objects = [.. Data.Objects, obj] });
        return obj.Id;
    }

    public void Rename(Guid id, string name) => Edit(id, obj => obj.Name == name ? obj : obj with { Name = name });
    public void Activate(Guid id, bool active) => Edit(id, obj => obj.Active == active ? obj : obj with { Active = active });
    public void Transform(Guid id, TransformData transform) => Edit(id, obj =>
        obj.Transform.Position.AsSpan().SequenceEqual(transform.Position) &&
        obj.Transform.Rotation.AsSpan().SequenceEqual(transform.Rotation) &&
        obj.Transform.Scale.AsSpan().SequenceEqual(transform.Scale)
            ? obj : obj with { Transform = transform });
    public void Reparent(Guid id, Guid? parent) => Edit(id, obj => obj.Parent == parent ? obj : obj with { Parent = parent });

    public void Delete(Guid id)
    {
        Find(id);
        var children = Data.Objects.ToLookup(obj => obj.Parent);
        var removed = new HashSet<Guid>();
        var stack = new Stack<Guid>();
        stack.Push(id);
        while (stack.TryPop(out var current))
        {
            removed.Add(current);
            foreach (var child in children[current]) stack.Push(child.Id);
        }
        var targets = Data.Objects.Where(obj => removed.Contains(obj.Id)).SelectMany(obj => obj.Components)
            .Select(component => component.Id).Concat(removed).ToHashSet();
        var remaining = Data.Objects.Where(obj => !removed.Contains(obj.Id)).ToArray();
        RejectReferences(remaining.SelectMany(obj => obj.Components), targets);
        Apply(Data with { Objects = remaining });
    }

    public void AddComponent(Guid id, string type)
    {
        if (!_registry.TryResolve(type, out var metadata))
            throw new InvalidDataException($"Component metadata for '{type}' is unavailable.");
        Edit(id, obj => obj with
        {
            Components = [.. obj.Components, new ComponentData
                { Id = Guid.NewGuid(), Type = metadata.Id, Enabled = true, Values = [] }]
        });
    }

    public void RemoveComponent(Guid id, Guid component)
    {
        FindComponent(Find(id), component);
        RejectReferences(Data.Objects.SelectMany(obj => obj.Components).Where(item => item.Id != component), [component]);
        Edit(id, obj => obj with { Components = obj.Components.Where(item => item.Id != component).ToArray() });
    }

    public void EnableComponent(Guid id, Guid component, bool enabled) =>
        EditComponent(id, component, item => item.Enabled == enabled ? item : item with { Enabled = enabled });

    public void SetValue(Guid id, Guid component, SerializedMember member, JsonElement value)
    {
        EditComponent(id, component, item =>
        {
            if (!_registry.TryResolve(item.Type, out var metadata) || !metadata.Schema.Members.Contains(member))
                throw new InvalidDataException("This member does not belong to the component.");
            ValueCodec.RestoreMembers(null, new() { [member.Name] = value }, metadata.Schema, _registry,
                ResolveReference, member.Name);
            CheckAsset(member.ValueType, value);
            if (item.Values.TryGetValue(member.Name, out var previous) && JsonElement.DeepEquals(previous, value)
                && !member.Aliases.Any(item.Values.ContainsKey))
                return item;
            var values = new Dictionary<string, JsonElement>(item.Values, StringComparer.Ordinal);
            foreach (var alias in member.Aliases) values.Remove(alias);
            values[member.Name] = value.Clone();
            return item with { Values = values };
        });
    }

    private void CheckAsset(Type type, JsonElement value)
    {
        var kind = type == typeof(Sprite) || type == typeof(Texture2D) ? AssetKind.Texture :
            type == typeof(InputAsset) ? AssetKind.Input : (AssetKind?)null;
        if (kind is not null && value.ValueKind != JsonValueKind.Null &&
            (!AssetId.TryParse(value.GetProperty("asset").GetString(), out var asset) ||
             _registry.Assets?.TryGet(asset, out var entry) != true || entry?.Kind != kind))
            throw new InvalidDataException($"Choose an existing {kind} asset.");
    }

    private object? ResolveReference(Guid id, Type type)
    {
        if (type == typeof(GameObject) && Data.Objects.Any(obj => obj.Id == id))
            return null;
        if (type != typeof(GameObject) && Data.Objects.SelectMany(obj => obj.Components).Any(component =>
            component.Id == id && _registry.TryResolve(component.Type, out var metadata) &&
            type.IsAssignableFrom(metadata.ClrType)))
            return null;
        throw new InvalidDataException($"Reference does not resolve to a {type.Name} in this scene.");
    }

    public bool Undo() => Move(_undo, _redo);
    public bool Redo() => Move(_redo, _undo);

    public void Save(bool overwrite = false)
    {
        ValidateKnown();
        byte[]? writtenHash = null;
        SceneSerializer.WriteAuthored(Path, Data, temporary =>
        {
            writtenHash = Fingerprint(temporary);
            _registry.Assets?.CheckSceneSidecar(Asset);
            if (!overwrite && (!File.Exists(Path) || !_diskHash.AsSpan().SequenceEqual(Fingerprint(Path))))
                throw new SceneConflictException();
        });
        _diskHash = writtenHash!;
        _saved = Data;
        Changed?.Invoke();
    }

    public void SaveAs(string destination)
    {
        ValidateKnown();
        var assets = _registry.Assets ?? throw new InvalidOperationException("Save As requires project assets.");
        var (id, path) = assets.CreateSceneCopy(destination, Data);
        Path = path;
        Asset = id;
        Data = Data with { Id = id.Value };
        UpdateIdentity(_undo);
        UpdateIdentity(_redo);
        Revision++;
        _diskHash = Fingerprint(Path);
        _saved = Data;
        Changed?.Invoke();

        void UpdateIdentity(Stack<SceneData> history)
        {
            var entries = history.ToArray();
            history.Clear();
            foreach (var snapshot in entries.Reverse())
                history.Push(snapshot with { Id = id.Value });
        }
    }

    private void ValidateKnown()
    {
        foreach (var obj in Data.Objects)
            foreach (var component in obj.Components)
                if (_registry.TryResolve(component.Type, out var metadata))
                {
                    var known = component.Values.Where(pair => metadata.Schema.Keys.ContainsKey(pair.Key))
                        .ToDictionary();
                    ValueCodec.RestoreMembers(null, known, metadata.Schema, _registry, ResolveReference,
                        SceneValidator.ComponentPath(Data, obj, component));
                }
    }

    private static byte[] Fingerprint(string path)
    {
        using var stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }

    private void Edit(Guid id, Func<ObjectData, ObjectData> edit)
    {
        var before = Find(id);
        var after = edit(before);
        if (!ReferenceEquals(before, after))
            Apply(Data with { Objects = Data.Objects.Select(obj => obj.Id == id ? after : obj).ToArray() });
    }

    private void EditComponent(Guid id, Guid component, Func<ComponentData, ComponentData> edit) => Edit(id, obj =>
    {
        var before = FindComponent(obj, component);
        var after = edit(before);
        return ReferenceEquals(before, after) ? obj : obj with
        {
            Components = obj.Components.Select(item => item.Id == component ? after : item).ToArray()
        };
    });

    private ObjectData Find(Guid id) => Data.Objects.FirstOrDefault(obj => obj.Id == id)
        ?? throw new InvalidDataException("This scene object no longer exists.");

    private static ComponentData FindComponent(ObjectData obj, Guid id) =>
        obj.Components.FirstOrDefault(component => component.Id == id)
        ?? throw new InvalidDataException("This component no longer exists.");

    private static void RejectReferences(IEnumerable<ComponentData> components, HashSet<Guid> targets)
    {
        // Unknown serialized values may still contain references. Preserve them by refusing ambiguous deletion.
        if (components.Any(component => component.Values.Values.Any(ContainsTarget)))
            throw new InvalidDataException("Clear references to the selection before deleting it.");

        bool ContainsTarget(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.TryGetGuid(out var id) && targets.Contains(id),
            JsonValueKind.Array => value.EnumerateArray().Any(ContainsTarget),
            JsonValueKind.Object => value.EnumerateObject().Any(property => ContainsTarget(property.Value)),
            _ => false
        };
    }

    private void Apply(SceneData next)
    {
        SceneValidator.Validate(next, null);
        _undo.Push(Data);
        _redo.Clear();
        Set(next);
    }

    private bool Move(Stack<SceneData> from, Stack<SceneData> to)
    {
        if (!from.TryPop(out var next)) return false;
        to.Push(Data);
        Set(next);
        return true;
    }

    private void Set(SceneData next)
    {
        Data = next;
        Revision++;
        Changed?.Invoke();
    }
}

internal sealed class SceneConflictException() : IOException("The scene changed on disk. Reload it or explicitly overwrite it.");
