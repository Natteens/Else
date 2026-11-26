using System.Security.Cryptography;
using System.Text.Json;

namespace Else;

/// <summary>A validated prefab hierarchy stored independently of scenes.</summary>
public sealed class PrefabAsset
{
    internal PrefabAsset(AssetId id, string fingerprint, SceneData data)
    { Id = id; Fingerprint = fingerprint; Data = data; }
    public AssetId Id { get; }
    public string Fingerprint { get; }
    internal SceneData Data { get; }

    /// <summary>Creates an independent instance in the world.</summary>
    public GameObject Instantiate(World world, ComponentRegistry registry, Transform? parent = null) =>
        PrefabRuntime.Instantiate(world, this, registry, parent);
}

/// <summary>Captures and loads prefab hierarchy snapshots.</summary>
public static class PrefabSerializer
{
    public const int CurrentVersion = 1;
    /// <summary>Captures the root and descendants into a prefab file.</summary>
    public static void Save(string path, AssetId id, GameObject root, ComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(registry);
        if (id.IsEmpty) throw new ArgumentException("A prefab requires a persistent asset ID.", nameof(id));
        var objects = new List<GameObject>();
        var pending = new Stack<GameObject>();
        pending.Push(root);
        while (pending.TryPop(out var obj))
        {
            objects.Add(obj);
            var children = obj.Transform.Children;
            for (var i = children.Count - 1; i >= 0; i--) pending.Push(children[i].Owner);
        }
        var data = SceneRuntime.Capture(root.World, registry, Guid.NewGuid(), root.Name, objects) with { PrefabInstances = null };
        SceneValidator.Validate(data, registry);
        var payload = new PrefabFile(CurrentVersion, id, data);
        AssetFiles.Write(path, payload);
    }

    /// <summary>Reads and validates a prefab file without creating gameplay objects.</summary>
    public static PrefabAsset Load(string path, ComponentRegistry registry)
    {
        var payload = AssetFiles.Read<PrefabFile>(path);
        if (payload.Version != CurrentVersion || payload.Id.IsEmpty || payload.Data is null)
            throw new InvalidDataException($"Prefab '{path}' has an invalid version, identity or snapshot.");
        SceneValidator.Validate(payload.Data, registry);
        var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload.Data, SceneSerializer.JsonOptions)));
        return new PrefabAsset(payload.Id, fingerprint, payload.Data);
    }

    private sealed record PrefabFile(int Version, AssetId Id, SceneData Data);
}
