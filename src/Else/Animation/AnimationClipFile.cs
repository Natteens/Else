using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Else;

/// <summary>Reads and writes the versioned JSON form of an <see cref="AnimationClip"/>.</summary>
/// <remarks>
/// Format version 1: <c>{ version, name, duration, tracks: [{ target, component, member, kind, keys: [{ time, value }] }], events: [{ time, name }] }</c>.
/// Kinds are <c>float</c>, <c>vector2</c>, <c>vector3</c>, <c>quaternion</c>, <c>color</c> (<c>[r, g, b, a]</c>), <c>bool</c>
/// and <c>sprite</c> (<c>{ asset, subAsset }</c> with a sprite region key). Unknown properties are rejected.
/// </remarks>
internal static class AnimationClipFile
{
    internal const int CurrentVersion = 1;

    internal static AnimationClip Read(string path)
    {
        try
        {
            return Parse(AssetFiles.Read<JsonElement>(path));
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"Animation '{path}' is not valid JSON: {error.Message}", error);
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException($"Animation '{path}': {error.Message}", error);
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException($"Animation '{path}': {error.Message}", error);
        }
    }

    internal static void Write(string path, AnimationClip clip)
    {
        var root = new JsonObject
        {
            ["version"] = CurrentVersion,
            ["name"] = clip.Name,
            ["duration"] = JsonValue.Create(clip.Duration),
        };
        var tracks = new JsonArray();
        foreach (var track in clip.Tracks)
            tracks.Add(WriteTrack(track));
        root["tracks"] = tracks;
        if (clip.Events.Count > 0)
        {
            var events = new JsonArray();
            foreach (var item in clip.Events)
                events.Add(new JsonObject { ["time"] = JsonValue.Create(item.Time), ["name"] = item.Name });
            root["events"] = events;
        }
        AssetFiles.Write(path, root);
    }

    private static AnimationClip Parse(JsonElement root)
    {
        RejectUnknown(root, "version", "name", "duration", "tracks", "events");
        if (!root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number ||
            !version.TryGetInt32(out var number) || number != CurrentVersion)
            throw Invalid($"expected version {CurrentVersion}");

        string name = RequireString(root, "name");
        float duration = RequireNumber(root, "duration");
        var tracks = new List<AnimationTrack>();
        foreach (var node in RequireArray(root, "tracks").EnumerateArray())
            tracks.Add(ParseTrack(node));

        var events = new List<AnimationEvent>();
        if (root.TryGetProperty("events", out var eventNodes))
        {
            if (eventNodes.ValueKind != JsonValueKind.Array)
                throw Invalid("events must be an array");
            foreach (var node in eventNodes.EnumerateArray())
            {
                RejectUnknown(node, "time", "name");
                events.Add(new AnimationEvent(RequireNumber(node, "time"), RequireString(node, "name")));
            }
        }
        return new AnimationClip(name, duration, tracks, events);
    }

    private static AnimationTrack ParseTrack(JsonElement node)
    {
        RejectUnknown(node, "target", "component", "member", "kind", "keys");
        string target = RequireStringAllowEmpty(node, "target");
        string component = RequireString(node, "component");
        string member = RequireString(node, "member");
        string kind = RequireString(node, "kind");
        var keys = RequireArray(node, "keys");
        return kind switch
        {
            "float" => new AnimationTrack<float>(target, component, member, ParseKeys(keys, ReadNumber)),
            "vector2" => new AnimationTrack<Vector2>(target, component, member, ParseKeys(keys, ReadVector2)),
            "vector3" => new AnimationTrack<Vector3>(target, component, member, ParseKeys(keys, ReadVector3)),
            "quaternion" => new AnimationTrack<Quaternion>(target, component, member, ParseKeys(keys, ReadQuaternion)),
            "color" => new AnimationTrack<Color32>(target, component, member, ParseKeys(keys, ReadColor)),
            "bool" => new AnimationTrack<bool>(target, component, member, ParseKeys(keys, ReadBool)),
            "sprite" => new AnimationTrack<AssetReference>(target, component, member, ParseKeys(keys, ReadSprite)),
            _ => throw Invalid($"unknown track kind '{kind}'")
        };
    }

    private static List<AnimationKey<T>> ParseKeys<T>(JsonElement keys, Func<JsonElement, T> read)
    {
        var result = new List<AnimationKey<T>>();
        foreach (var key in keys.EnumerateArray())
        {
            RejectUnknown(key, "time", "value");
            result.Add(new AnimationKey<T>(RequireNumber(key, "time"), read(RequireProperty(key, "value"))));
        }
        return result;
    }

    private static JsonObject WriteTrack(AnimationTrack track)
    {
        var node = new JsonObject
        {
            ["target"] = track.Target,
            ["component"] = track.ComponentType,
            ["member"] = track.Member,
            ["kind"] = KindOf(track),
        };
        var keys = new JsonArray();
        switch (track)
        {
            case AnimationTrack<float> typed: WriteKeys(keys, typed, value => JsonValue.Create(value)); break;
            case AnimationTrack<Vector2> typed: WriteKeys(keys, typed, value => Numbers(value.X, value.Y)); break;
            case AnimationTrack<Vector3> typed: WriteKeys(keys, typed, value => Numbers(value.X, value.Y, value.Z)); break;
            case AnimationTrack<Quaternion> typed: WriteKeys(keys, typed, value => Numbers(value.X, value.Y, value.Z, value.W)); break;
            case AnimationTrack<Color32> typed: WriteKeys(keys, typed, value => Numbers(value.R, value.G, value.B, value.A)); break;
            case AnimationTrack<bool> typed: WriteKeys(keys, typed, value => JsonValue.Create(value)); break;
            case AnimationTrack<AssetReference> typed:
                WriteKeys(keys, typed, value => new JsonObject { ["asset"] = value.Id.ToString(), ["subAsset"] = value.SubAsset });
                break;
            case AnimationTrack<Sprite>:
                throw new InvalidOperationException("Runtime sprite tracks have no persistent identity and cannot be saved. Use a sprite reference from a project asset.");
            default: throw new InvalidOperationException($"Unsupported track type {track.GetType()}.");
        }
        node["keys"] = keys;
        return node;
    }

    private static void WriteKeys<T>(JsonArray target, AnimationTrack<T> track, Func<T, JsonNode> encode)
    {
        foreach (var key in track.Keys)
            target.Add(new JsonObject { ["time"] = JsonValue.Create(key.Time), ["value"] = encode(key.Value) });
    }

    private static JsonArray Numbers(params float[] values)
    {
        var result = new JsonArray();
        foreach (float value in values)
            result.Add(JsonValue.Create(value));
        return result;
    }

    private static JsonArray Numbers(params byte[] values)
    {
        var result = new JsonArray();
        foreach (byte value in values)
            result.Add(JsonValue.Create((int)value));
        return result;
    }

    private static string KindOf(AnimationTrack track) =>
        track.ValueType == typeof(float) ? "float" :
        track.ValueType == typeof(Vector2) ? "vector2" :
        track.ValueType == typeof(Vector3) ? "vector3" :
        track.ValueType == typeof(Quaternion) ? "quaternion" :
        track.ValueType == typeof(Color32) ? "color" :
        track.ValueType == typeof(bool) ? "bool" :
        track.ValueType == typeof(AssetReference) ? "sprite" :
        throw new InvalidOperationException($"Unsupported track type {track.ValueType}.");

    private static float ReadNumber(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetSingle(out float number))
            throw Invalid("expected a number");
        return number;
    }

    private static Vector2 ReadVector2(JsonElement value)
    {
        var v = ReadNumbers(value, 2);
        return new Vector2(v[0], v[1]);
    }

    private static Vector3 ReadVector3(JsonElement value)
    {
        var v = ReadNumbers(value, 3);
        return new Vector3(v[0], v[1], v[2]);
    }

    private static Quaternion ReadQuaternion(JsonElement value)
    {
        var v = ReadNumbers(value, 4);
        return new Quaternion(v[0], v[1], v[2], v[3]);
    }

    private static Color32 ReadColor(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 4)
            throw Invalid("a color is [r, g, b, a]");
        var channels = new byte[4];
        int index = 0;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out int channel) || channel is < 0 or > 255)
                throw Invalid("color channels must be integers from 0 to 255");
            channels[index++] = (byte)channel;
        }
        return new Color32(channels[0], channels[1], channels[2], channels[3]);
    }

    private static bool ReadBool(JsonElement value) =>
        value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : throw Invalid("expected true or false");

    private static AssetReference ReadSprite(JsonElement value)
    {
        RejectUnknown(value, "asset", "subAsset");
        if (!AssetId.TryParse(RequireString(value, "asset"), out var id) || id.IsEmpty)
            throw Invalid("sprite asset must be a nonempty GUID");
        string subAsset = RequireString(value, "subAsset");
        if (!SpriteRegion.IsSpriteKey(subAsset))
            throw Invalid($"sprite key '{subAsset}' must name a sprite region");
        return new AssetReference(id, subAsset);
    }

    private static float[] ReadNumbers(JsonElement value, int count)
    {
        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != count)
            throw Invalid($"expected an array of {count} numbers");
        var result = new float[count];
        int index = 0;
        foreach (var item in value.EnumerateArray())
            result[index++] = ReadNumber(item);
        return result;
    }

    private static void RejectUnknown(JsonElement node, params string[] allowed)
    {
        if (node.ValueKind != JsonValueKind.Object)
            throw Invalid("expected a JSON object");
        foreach (var property in node.EnumerateObject())
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
                throw Invalid($"unknown property '{property.Name}'");
    }

    private static JsonElement RequireProperty(JsonElement node, string name) =>
        node.TryGetProperty(name, out var value) ? value : throw Invalid($"missing property '{name}'");

    private static string RequireString(JsonElement node, string name)
    {
        string value = RequireStringAllowEmpty(node, name);
        return value.Length > 0 ? value : throw Invalid($"property '{name}' must not be empty");
    }

    private static string RequireStringAllowEmpty(JsonElement node, string name)
    {
        var value = RequireProperty(node, name);
        return value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Invalid($"property '{name}' must be a string");
    }

    private static float RequireNumber(JsonElement node, string name) => ReadNumber(RequireProperty(node, name));

    private static JsonElement RequireArray(JsonElement node, string name)
    {
        var value = RequireProperty(node, name);
        return value.ValueKind == JsonValueKind.Array ? value : throw Invalid($"property '{name}' must be an array");
    }

    private static InvalidDataException Invalid(string message) => new(message);
}
