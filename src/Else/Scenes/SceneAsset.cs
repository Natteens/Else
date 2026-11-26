using System.Text.Json;

namespace Else;

/// <summary>A validated versioned scene description, separate from runtime state.</summary>
public sealed class SceneAsset
{
    internal SceneAsset(SceneData data) => Data = data;

    internal SceneData Data { get; }
    public Guid Id => Data.Id;
    public string Name => Data.Name;
    public int Version => Data.Version;
}

internal sealed record SceneData
{
    public required int Version { get; init; }
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required ObjectData[] Objects { get; init; }
    public PrefabInstanceData[]? PrefabInstances { get; init; }
}

internal sealed record PrefabInstanceData
{
    public required AssetId SourceAsset { get; init; }
    public required string SourceFingerprint { get; init; }
    public required Guid InstanceId { get; init; }
    public required PrefabObjectIdentity[] Objects { get; init; }
}

internal sealed record PrefabOrigin(AssetId SourceAsset, string SourceFingerprint, Guid InstanceId, Guid SourceObjectId);

internal sealed record PrefabObjectIdentity
{
    public required Guid Source { get; init; }
    public required Guid Instance { get; init; }
}

internal sealed record ObjectData
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required bool Active { get; init; }
    public required Guid? Parent { get; init; }
    public required TransformData Transform { get; init; }
    public required ComponentData[] Components { get; init; }
}

internal sealed class TransformData
{
    public required float[] Position { get; init; }
    public required float[] Rotation { get; init; }
    public required float[] Scale { get; init; }
}

internal sealed record ComponentData
{
    public required Guid Id { get; init; }
    public required string Type { get; init; }
    public required bool Enabled { get; init; }
    public required Dictionary<string, JsonElement> Values { get; init; }
}
