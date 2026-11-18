using System.Text.Json;
using System.Text.Json.Serialization;

namespace Else;

public static class SceneSerializer
{
    public const int CurrentVersion = 1;

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false
    };

    /// <summary>Reads and validates scene data without constructing any gameplay instances.</summary>
    public static SceneAsset Load(string path, ComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return ReadDocument(path, registry);
    }

    internal static SceneAsset ReadAuthored(string path) => ReadDocument(path, null);

    private static SceneAsset ReadDocument(string path, ComponentRegistry? registry)
    {
        using var file = File.OpenRead(path);
        try
        {
            using var document = JsonDocument.Parse(file, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var versionToken) ||
                versionToken.ValueKind != JsonValueKind.Number || !versionToken.TryGetInt32(out var version))
                throw new InvalidDataException("An integer scene version is required.");
            if (version != CurrentVersion)
                throw new InvalidDataException($"Unsupported scene version {version}.");
            var data = root.Deserialize<SceneData>(JsonOptions) ?? throw new InvalidDataException("Expected a scene object.");
            SceneValidator.Validate(data, registry);
            return new SceneAsset(data);
        }
        catch (Exception error) when (error is JsonException or InvalidDataException)
        {
            throw new InvalidDataException($"Scene file '{path}': {error.Message}", error);
        }
    }

    /// <summary>Validates and saves a scene through a temporary file in the destination directory.</summary>
    public static void Save(string path, SceneAsset scene, ComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(registry);
        SceneValidator.Validate(scene.Data, registry);
        var data = scene.Data with
        {
            Objects = scene.Data.Objects.Select(obj => obj with
            {
                Components = obj.Components.Select(component =>
                {
                    registry.TryResolve(component.Type, out var metadata);
                    return component with
                    {
                        Type = metadata.Id,
                        Values = ValueCodec.CanonicalMembers(component.Values, metadata.Schema, registry)
                    };
                }).ToArray()
            }).ToArray()
        };
        WriteAuthored(path, data);
    }

    internal static void WriteAuthored(string path, SceneData data, Action<string>? beforeReplace = null, bool overwrite = true)
    {
        SceneValidator.Validate(data, null);
        var destination = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, $".{Guid.NewGuid():N}.scene.tmp");
        var errors = new CleanupErrors();
        bool created = false;
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                JsonSerializer.Serialize(file, data, JsonOptions);
                file.WriteByte(10);
                file.Flush(flushToDisk: true);
            }
            beforeReplace?.Invoke(temporary);
            File.Move(temporary, destination, overwrite);
            created = false;
        }
        catch (Exception error) { errors.Add(error); }
        if (created)
            errors.Run(() => File.Delete(temporary));
        errors.Throw();
    }

    /// <summary>Captures persistent state from an idle world on its owning thread.</summary>
    public static SceneAsset Capture(World world, ComponentRegistry registry, string name)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return world.CaptureScene(id =>
        {
            var data = SceneRuntime.Capture(world, registry, id, name);
            SceneValidator.Validate(data, registry);
            return new SceneAsset(data);
        });
    }

    /// <summary>Creates an independent runtime world and activates its scene components.</summary>
    public static World Instantiate(SceneAsset scene, ComponentRegistry registry)
    {
        var world = new World();
        InstantiateInto(world, scene, registry);
        return world;
    }

    /// <summary>Populates an idle, empty world. Validation runs before construction or gameplay callbacks.</summary>
    public static void InstantiateInto(World world, SceneAsset scene, ComponentRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(registry);
        SceneValidator.Validate(scene.Data, registry);
        world.HydrateScene(scene.Id, () => SceneRuntime.Hydrate(world, scene.Data, registry));
    }
}
