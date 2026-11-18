using System.Security.Cryptography;
using System.Text.Json;

namespace Else;

public enum TextureSampling { Nearest, Linear }

public sealed record TextureImportSettings
{
    public TextureSampling Sampling { get; init; }
    public float PixelsPerUnit { get; init; } = 32;
    public float PivotX { get; init; } = .5f;
    public float PivotY { get; init; } = .5f;

    internal void Validate()
    {
        if (!Enum.IsDefined(Sampling) || !float.IsFinite(PixelsPerUnit) || PixelsPerUnit <= 0 ||
            !float.IsFinite(PngDecoder.MaxDimension / PixelsPerUnit) ||
            !float.IsFinite(PivotX) || PivotX is < 0 or > 1 ||
            !float.IsFinite(PivotY) || PivotY is < 0 or > 1)
            throw new InvalidDataException("Invalid texture sampling, pixels per unit or normalized pivot.");
    }
}

internal sealed record TextureDescriptor(int Width, int Height, TextureImportSettings Settings)
{
    public const string TextureKey = "texture";
    public const string SpriteKey = "sprite";

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SpriteRegion[]? Sprites { get; init; }

    public void Validate()
    {
        if (Width is < 1 or > PngDecoder.MaxDimension || Height is < 1 or > PngDecoder.MaxDimension || Settings is null)
            throw new InvalidDataException("Invalid texture descriptor.");
        Settings.Validate();
        SpriteRegion.Validate(Sprites, Width, Height);
    }
}

internal interface ITextureImporter
{
    string Extension { get; }
    string Identity { get; }
    int Version { get; }
    DecodedImage Decode(byte[] source);
}

// The only current importer consumes its source bytes and sidecar settings; it has no external dependencies.
internal sealed class PngImporter : ITextureImporter
{
    public string Extension => ".png";
    public string Identity => "else.png";
    public int Version => 1;
    public DecodedImage Decode(byte[] source) => PngDecoder.Decode(source);
}

internal static class TextureImporter
{
    private static readonly ITextureImporter Png = new PngImporter();

    public static bool Supports(string path) => Path.GetExtension(path).Equals(Png.Extension, StringComparison.OrdinalIgnoreCase);

    public static (string Artifact, TextureDescriptor Descriptor) Import(string path, TextureImportSettings settings, string cache, SpriteRegion[]? sprites = null)
    {
        try
        {
            settings.Validate();
            var source = PngDecoder.ReadFile(path);
            if (!Supports(path))
                throw new InvalidDataException("Unsupported texture source extension.");
            var fingerprint = Convert.ToHexString(SHA256.HashData(source));
            string key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { Png.Identity, Png.Version, Fingerprint = fingerprint, Settings = settings })));
            string png = Path.Combine(cache, key + ".png");
            string descriptorPath = Path.Combine(cache, key + ".json");
            TextureDescriptor? cached = null;
            if (File.Exists(png) && File.Exists(descriptorPath))
            {
                try
                {
                    var descriptor = AssetFiles.Read<TextureDescriptor>(descriptorPath);
                    descriptor.Validate();
                    var artifact = PngDecoder.ReadFile(png);
                    if (descriptor.Sprites is null && descriptor.Settings == settings && artifact.AsSpan().SequenceEqual(source) &&
                        artifact.Length >= 24 &&
                        System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(artifact.AsSpan(16)) == descriptor.Width &&
                        System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(artifact.AsSpan(20)) == descriptor.Height)
                        cached = descriptor;
                }
                catch (InvalidDataException) { /* Disposable cache entry will be rebuilt. */ }
            }

            if (cached is not null) return (png, WithSprites(cached));

            var image = Png.Decode(source);
            var imported = new TextureDescriptor(image.Width, image.Height, settings);
            var published = WithSprites(imported);
            Directory.CreateDirectory(cache);
            AssetFiles.WriteBytes(png, source);
            AssetFiles.Write(descriptorPath, imported);
            return (png, published);

            TextureDescriptor WithSprites(TextureDescriptor descriptor)
            {
                if (sprites is not { Length: > 0 }) return descriptor;
                SpriteRegion.Validate(sprites, descriptor.Width, descriptor.Height);
                return descriptor with { Sprites = sprites };
            }
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException($"PNG import '{path}': {error.Message}", error);
        }
    }
}
