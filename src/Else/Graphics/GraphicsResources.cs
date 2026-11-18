using System.Numerics;

namespace Else;

internal sealed class GraphicsResources(IGraphicsDevice device)
{
    [ThreadStatic] private static GraphicsResources? _current;
    private readonly Dictionary<(AssetDatabase, AssetId), Entry> _textures = [];
    private bool _closing;

    public static GraphicsResources Current => _current ??
        throw new InvalidOperationException("Loading a texture requires an active application graphics context on this thread.");

    public Scope Enter()
    {
        var scope = new Scope(_current);
        _current = this;
        return scope;
    }

    public Texture2D LoadTexture(AssetDatabase assets, AssetId id) => GetEntry(assets, id).Texture;

    public Sprite LoadSprite(AssetDatabase assets, AssetId id, string subAsset)
    {
        if (!_textures.ContainsKey((assets, id))) assets.ResolveSpriteKey(id, subAsset);
        return GetEntry(assets, id).LoadSprite(id, subAsset);
    }

    private Entry GetEntry(AssetDatabase assets, AssetId id)
    {
        if (_closing)
            throw new InvalidOperationException("The graphics resource context is closing.");
        var key = (assets, id);
        if (_textures.TryGetValue(key, out var cached))
            return cached;

        var (image, descriptor) = assets.ReadTexture(id);
        GraphicsTextureHandle handle = device.UploadTexture(image.Width, image.Height, image.Pixels, descriptor.Settings.Sampling);
        if (!handle.IsValid)
            throw new InvalidOperationException($"Could not upload texture '{id}'.");
        handle.GetValueFor(device);
        try
        {
            var texture = new Texture2D(this, assets, id, descriptor, handle);
            var entry = new Entry(texture, descriptor);
            _textures.Add(key, entry);
            return entry;
        }
        catch
        {
            device.ReleaseTexture(handle);
            throw;
        }
    }

    private sealed class Entry(Texture2D texture, TextureDescriptor descriptor)
    {
        public Texture2D Texture { get; } = texture;
        private Dictionary<string, SpriteRegion>? _regions;
        private Dictionary<string, Sprite>? _sprites;

        public Sprite LoadSprite(AssetId id, string subAsset)
        {
            if (_sprites?.TryGetValue(subAsset, out var cached) == true)
                return cached;
            var settings = descriptor.Settings;
            Sprite sprite;
            if (subAsset == TextureDescriptor.SpriteKey)
            {
                sprite = new Sprite(Texture, new(0, 0, descriptor.Width, descriptor.Height),
                    new Vector2(settings.PivotX, settings.PivotY), settings.PixelsPerUnit)
                    { Reference = new(id, subAsset) };
            }
            else
            {
                _regions ??= (descriptor.Sprites ?? []).ToDictionary(region => region.SubAsset, StringComparer.Ordinal);
                if (!_regions.TryGetValue(subAsset, out var region))
                    throw new InvalidDataException($"Sprite region '{subAsset}' is missing from texture '{id}'.");
                sprite = new Sprite(Texture, region.Rect, region.GetPivot(settings), region.GetPixelsPerUnit(settings))
                    { Reference = new(id, subAsset), Name = region.Name };
            }
            (_sprites ??= new(StringComparer.Ordinal)).Add(subAsset, sprite);
            return sprite;
        }
    }

    public void Release()
    {
        _closing = true;
        var errors = new CleanupErrors();
        foreach (var entry in _textures.Values)
        {
            var texture = entry.Texture;
            GraphicsTextureHandle handle = texture.Handle;
            texture.Handle = default;
            try { device.ReleaseTexture(handle); }
            catch (Exception error) { errors.Add(error); }
        }
        _textures.Clear();
        errors.Throw();
    }

    internal readonly struct Scope(GraphicsResources? previous) : IDisposable
    {
        public void Dispose() => _current = previous;
    }
}
