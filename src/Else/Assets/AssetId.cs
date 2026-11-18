using System.Text.Json;
using System.Text.Json.Serialization;

namespace Else;

[JsonConverter(typeof(AssetIdConverter))]
public readonly record struct AssetId(Guid Value)
{
    public static AssetId Empty => default;
    public bool IsEmpty => Value == Guid.Empty;
    public static AssetId Parse(string text) => new(Guid.ParseExact(text, "D"));
    public static bool TryParse(string? text, out AssetId id)
    {
        bool valid = Guid.TryParseExact(text, "D", out var value);
        id = new(value);
        return valid;
    }
    public override string ToString() => Value.ToString("D");
}

internal sealed class AssetIdConverter : JsonConverter<AssetId>
{
    public override AssetId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.String && AssetId.TryParse(reader.GetString(), out var id)
            ? id : throw new JsonException("Expected an asset GUID.");

    public override void Write(Utf8JsonWriter writer, AssetId value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Value);
}

public readonly record struct AssetReference(AssetId Id, string? SubAsset = null)
{
    public bool IsEmpty => Id.IsEmpty;
    public AssetEntry Resolve(AssetDatabase assets, AssetKind kind)
    {
        if (SubAsset is null || kind == AssetKind.Texture && SubAsset == TextureDescriptor.TextureKey)
            return assets.Resolve(Id, kind);
        if (kind != AssetKind.Texture || !SpriteRegion.IsSpriteKey(SubAsset))
            throw new InvalidDataException($"Unknown resource '{SubAsset}' for asset '{Id}' of kind {kind}.");
        assets.ResolveSpriteKey(Id, SubAsset);
        return assets.Resolve(Id, kind);
    }
}
