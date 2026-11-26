using System.Collections;
using System.Numerics;
using System.Text.Json;

namespace Else;

internal static class ValueCodec
{
    private static readonly HashSet<Type> Scalars =
    [
        typeof(bool), typeof(sbyte), typeof(byte), typeof(short), typeof(ushort), typeof(int), typeof(uint),
        typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(string)
    ];

    private static bool IsReference(Type type) => type == typeof(GameObject) || typeof(Component).IsAssignableFrom(type);
    private static bool IsCustom(Type type) => type.IsValueType && type.IsDefined(typeof(SerializableValueAttribute), false);

    private static Type? ElementType(Type type) => type.IsSZArray ? type.GetElementType() :
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) ? type.GetGenericArguments()[0] : null;

    private static int VectorSize(Type type) =>
        type == typeof(Vector2) ? 2 : type == typeof(Vector3) ? 3 :
        type == typeof(Vector4) || type == typeof(Quaternion) ? 4 : 0;

    public static void CheckType(Type type, ComponentRegistry registry, string path, HashSet<Type> stack)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (Scalars.Contains(type) || type.IsEnum || VectorSize(type) != 0 || type == typeof(Color32) || type == typeof(AssetReference) || type == typeof(InputAsset) || type == typeof(AnimationClip) || type == typeof(Texture2D) || type == typeof(Sprite) || IsReference(type))
            return;

        if (stack.Count >= 24 || !stack.Add(type))
            throw new InvalidOperationException($"{path}: recursive or excessively nested value type '{type}'.");
        if (ElementType(type) is { } element)
            CheckType(element, registry, path + "[]", stack);
        else if (IsCustom(type) && !type.IsByRefLike)
            foreach (var member in registry.ValueSchema(type).Members)
                CheckType(member.ValueType, registry, path + "." + member.Name, stack);
        else
            throw new InvalidOperationException($"{path}: unsupported serialized type '{type}'. Mark a runtime-only field [NonSerialized].");
        stack.Remove(type);
    }

    public static Dictionary<string, JsonElement> CaptureMembers(object owner, MemberSchema schema,
        ComponentRegistry registry, Func<object, Guid> reference, string path)
    {
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var member in schema.Members)
        {
            var memberPath = path + "." + member.Name;
            try
            {
                values.Add(member.Name, Encode(member.Read(owner), member.ValueType, registry, reference, memberPath));
            }
            catch (Exception error)
            {
                throw new InvalidDataException($"{memberPath} ({member.ValueType}): {error.GetBaseException().Message}", error);
            }
        }
        return values;
    }

    private static JsonElement Encode(object? value, Type type, ComponentRegistry registry, Func<object, Guid> reference, string path)
    {
        if (value is null)
            return JsonSerializer.SerializeToElement<object?>(null);
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (IsReference(type))
            return JsonSerializer.SerializeToElement(reference(value));
        if (value is AssetReference assetReference)
            return EncodeAsset(assetReference.Id, assetReference.SubAsset);
        if (value is Texture2D texture)
            return EncodeTexture(texture, TextureDescriptor.TextureKey, registry);
        if (value is Sprite sprite)
        {
            if (sprite.Reference is not { SubAsset: { } key })
                throw new InvalidDataException("Only imported sprites have persistent resource identities.");
            return EncodeTexture(sprite.Texture, key, registry);
        }
        if (value is InputAsset input)
        {
            if (input.Id.IsEmpty || registry.Assets is null || registry.Assets != input.Source)
                throw new InvalidDataException("Input resource belongs to a different project or has no asset identity.");
            return EncodeAsset(input.Id);
        }
        if (value is AnimationClip animation)
        {
            if (animation.Id.IsEmpty || registry.Assets is null || registry.Assets != animation.Source)
                throw new InvalidDataException("Animation clip belongs to a different project or has no asset identity.");
            return EncodeAsset(animation.Id);
        }
        if (type.IsEnum)
            return JsonSerializer.SerializeToElement(Enum.GetName(type, value) ??
                throw new InvalidDataException($"Value '{value}' has no declared name in {type}."));
        if (ElementType(type) is { } element)
        {
            var items = new List<JsonElement>();
            foreach (var item in (IEnumerable)value)
                items.Add(Encode(item, element, registry, reference, $"{path}[{items.Count}]"));
            return JsonSerializer.SerializeToElement(items);
        }
        if (IsCustom(type))
            return JsonSerializer.SerializeToElement(CaptureMembers(value, registry.ValueSchema(type), registry, reference, path));

        return value switch
        {
            Vector2 v => JsonSerializer.SerializeToElement(new[] { v.X, v.Y }),
            Vector3 v => JsonSerializer.SerializeToElement(new[] { v.X, v.Y, v.Z }),
            Vector4 v => JsonSerializer.SerializeToElement(new[] { v.X, v.Y, v.Z, v.W }),
            Quaternion q => JsonSerializer.SerializeToElement(new[] { q.X, q.Y, q.Z, q.W }),
            Color32 color => JsonSerializer.SerializeToElement(new[] { (int)color.R, color.G, color.B, color.A }),
            _ => JsonSerializer.SerializeToElement(value, type)
        };
    }

    private static JsonElement EncodeTexture(Texture2D texture, string subAsset, ComponentRegistry registry)
    {
        if (registry.Assets != texture.Source || !texture.IsValid)
            throw new InvalidDataException("Texture belongs to a different project or its graphics context is closed.");
        return EncodeAsset(texture.Id, subAsset);
    }

    private static JsonElement EncodeAsset(AssetId id, string? subAsset = null)
    {
        if (subAsset is not null && (id.IsEmpty || string.IsNullOrWhiteSpace(subAsset)))
            throw new InvalidDataException("A sub-asset requires a nonempty asset ID and resource key.");
        return id.IsEmpty ? JsonSerializer.SerializeToElement<object?>(null) :
            subAsset is null ? JsonSerializer.SerializeToElement(new { asset = id }) :
            JsonSerializer.SerializeToElement(new { asset = id, subAsset });
    }

    public static void RestoreMembers(object? owner, Dictionary<string, JsonElement> values, MemberSchema schema,
        ComponentRegistry registry, Func<Guid, Type, object?> reference, string path,
        ReferenceRemappingContext? remapping = null)
    {
        foreach (var key in values.Keys)
            if (!schema.Keys.ContainsKey(key))
                throw new InvalidDataException($"{path}.{key}: unknown serialized member.");

        foreach (var member in schema.Members)
        {
            var memberPath = path + "." + member.Name;
            if (!TrySelect(values, member, memberPath, out var value))
                continue;

            try
            {
                var decoded = Decode(value, member.ValueType, registry, ResolveReference, memberPath, owner is null);
                if (owner is not null)
                    member.Write(owner, decoded);
            }
            catch (Exception error)
            {
                throw new InvalidDataException($"{memberPath} ({member.ValueType}): {error.GetBaseException().Message}", error);
            }
        }

        object? ResolveReference(Guid id, Type type) => reference(remapping is null ? id : remapping.Remap(id, type), type);
    }

    private static bool TrySelect(Dictionary<string, JsonElement> values, SerializedMember member,
        string path, out JsonElement value)
    {
        if (values.TryGetValue(member.Name, out value))
            return true;
        foreach (var alias in member.Aliases)
        {
            if (!values.TryGetValue(alias, out var oldValue))
                continue;
            if (value.ValueKind != JsonValueKind.Undefined)
                throw new InvalidDataException($"{path}: multiple old keys are present.");
            value = oldValue;
        }
        return value.ValueKind != JsonValueKind.Undefined;
    }

    public static Dictionary<string, JsonElement> CanonicalMembers(Dictionary<string, JsonElement> values,
        MemberSchema schema, ComponentRegistry registry)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var member in schema.Members)
            if (TrySelect(values, member, member.Name, out var value))
                result.Add(member.Name, CanonicalValue(value, member.ValueType, registry));
        return result;
    }

    private static JsonElement CanonicalValue(JsonElement value, Type type, ComponentRegistry registry)
    {
        if (value.ValueKind == JsonValueKind.Null)
            return value;
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (IsCustom(type))
        {
            var entries = value.Deserialize<Dictionary<string, JsonElement>>(SceneSerializer.JsonOptions)!;
            return JsonSerializer.SerializeToElement(CanonicalMembers(entries, registry.ValueSchema(type), registry));
        }
        if (ElementType(type) is { } element)
        {
            var items = new JsonElement[value.GetArrayLength()];
            for (var i = 0; i < items.Length; i++)
                items[i] = CanonicalValue(value[i], element, registry);
            return JsonSerializer.SerializeToElement(items);
        }
        return value;
    }

    private static object? Decode(JsonElement value, Type type, ComponentRegistry registry,
        Func<Guid, Type, object?> reference, string path, bool validateOnly)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        if (value.ValueKind == JsonValueKind.Null)
        {
            if (type == typeof(AssetReference))
                return default(AssetReference);
            if (type.IsValueType && underlying is null)
                throw new InvalidDataException("Null requires a nullable or reference type.");
            return null;
        }
        type = underlying ?? type;
        if (IsReference(type))
            return reference(value.GetGuid(), type);
        if (type == typeof(AssetReference) || type == typeof(InputAsset) || type == typeof(AnimationClip) || type == typeof(Texture2D) || type == typeof(Sprite))
        {
            if (value.ValueKind != JsonValueKind.Object ||
                !value.TryGetProperty("asset", out var token) || token.ValueKind != JsonValueKind.String ||
                !AssetId.TryParse(token.GetString(), out var id) || id.IsEmpty)
                throw new InvalidDataException("Expected an asset reference with a nonempty GUID.");
            string? subAsset = null;
            foreach (var property in value.EnumerateObject())
            {
                if (property.NameEquals("asset"))
                    continue;
                if (!property.NameEquals("subAsset") || property.Value.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(subAsset = property.Value.GetString()))
                    throw new InvalidDataException($"Invalid asset reference member '{property.Name}'.");
            }
            if (type == typeof(AssetReference))
                return new AssetReference(id, subAsset);
            string? expected = type == typeof(Texture2D) ? TextureDescriptor.TextureKey :
                type == typeof(Sprite) ? TextureDescriptor.SpriteKey : null;
            if (type == typeof(Sprite) ? !SpriteRegion.IsSpriteKey(subAsset) : subAsset != expected)
                throw new InvalidDataException($"Expected resource key '{expected ?? "(none)"}' for {type.Name}.");
            if (validateOnly)
                return null;
            var assets = registry.Assets ?? throw new InvalidDataException("A project asset context is required.");
            if (type == typeof(Texture2D)) return assets.LoadTexture(id);
            if (type == typeof(Sprite)) return assets.LoadSprite(new AssetReference(id, subAsset));
            if (type == typeof(AnimationClip)) return assets.LoadAnimation(id);
            return assets.LoadInput(id);
        }
        if (type.IsEnum)
        {
            var name = value.GetString();
            if (name is null || !Enum.GetNames(type).Contains(name, StringComparer.Ordinal))
                throw new InvalidDataException($"'{name}' is not a declared name in {type}.");
            return Enum.Parse(type, name);
        }
        if (ElementType(type) is { } element)
        {
            var count = value.GetArrayLength();
            IList? result = validateOnly ? null :
                type.IsArray ? Array.CreateInstance(element, count) : (IList)Activator.CreateInstance(type, count)!;
            var index = 0;
            foreach (var item in value.EnumerateArray())
            {
                var itemPath = $"{path}[{index}]";
                try
                {
                    var decoded = Decode(item, element, registry, reference, itemPath, validateOnly);
                    if (result is not null)
                    {
                        if (type.IsArray)
                            result[index] = decoded;
                        else
                            result.Add(decoded);
                    }
                }
                catch (Exception error)
                {
                    throw new InvalidDataException($"{itemPath}: {error.Message}", error);
                }
                index++;
            }
            return result;
        }
        if (IsCustom(type))
        {
            var result = validateOnly ? null : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
            var values = value.Deserialize<Dictionary<string, JsonElement>>(SceneSerializer.JsonOptions)
                ?? throw new InvalidDataException("Expected a value object.");
            RestoreMembers(result, values, registry.ValueSchema(type), registry, reference, path);
            return result;
        }
        var dimension = VectorSize(type);
        if (dimension != 0)
        {
            var v = ReadFloats(value, dimension);
            if (type == typeof(Vector2)) return new Vector2(v[0], v[1]);
            if (type == typeof(Vector3)) return new Vector3(v[0], v[1], v[2]);
            if (type == typeof(Vector4)) return new Vector4(v[0], v[1], v[2], v[3]);
            return new Quaternion(v[0], v[1], v[2], v[3]);
        }
        if (type == typeof(Color32))
        {
            if (value.GetArrayLength() != 4)
                throw new InvalidDataException("A color requires four byte channels.");
            return new Color32(value[0].GetByte(), value[1].GetByte(), value[2].GetByte(), value[3].GetByte());
        }
        var scalar = value.Deserialize(type);
        if (scalar is float f && !float.IsFinite(f) || scalar is double d && !double.IsFinite(d))
            throw new InvalidDataException("Expected a finite number.");
        return scalar;
    }

    private static float[] ReadFloats(JsonElement value, int size)
    {
        if (value.GetArrayLength() != size)
            throw new InvalidDataException($"Expected {size} numeric coordinates.");
        var result = new float[size];
        for (var i = 0; i < size; i++)
        {
            result[i] = value[i].GetSingle();
            if (!float.IsFinite(result[i]))
                throw new InvalidDataException("Expected a finite coordinate.");
        }
        return result;
    }
}
