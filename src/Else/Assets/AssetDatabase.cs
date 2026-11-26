using System.Text.Json;
using System.Text.Json.Nodes;

namespace Else;

public enum AssetKind { Directory, Scene, Input, Source, Texture, Animation, Prefab }
public sealed record AssetEntry(AssetId Id, string Path, AssetKind Kind);

/// <summary>A project-scoped derived index. Authoring operations require a writable source index.</summary>
public sealed partial class AssetDatabase
{
    private readonly string _root;
    private readonly bool _authoring;
    private Dictionary<string, AssetEntry> _paths = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<AssetId, AssetEntry> _ids = [];
    private readonly Dictionary<AssetId, InputAsset> _inputs = [];
    private readonly Dictionary<AssetId, AnimationClip> _animations = [];
    private Dictionary<AssetId, TextureImportSettings> _textureSettings = [];
    private Dictionary<AssetId, TextureDescriptor> _descriptors = [];

    public Texture2D LoadTexture(AssetId id) => GraphicsResources.Current.LoadTexture(this, id);
    public Sprite LoadSprite(AssetId id) => LoadSprite(new AssetReference(id, TextureDescriptor.SpriteKey));

    public Sprite LoadSprite(AssetReference reference) =>
        GraphicsResources.Current.LoadSprite(this, reference.Id, reference.SubAsset ?? TextureDescriptor.SpriteKey);

    public TextureImportSettings GetTextureSettings(AssetId id)
    {
        Resolve(id, AssetKind.Texture);
        return _authoring ? _textureSettings[id] : _descriptors[id].Settings;
    }

    public void SetTextureSettings(AssetId id, TextureImportSettings settings)
    {
        RequireAuthoring();
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        var entry = Resolve(id, AssetKind.Texture);
        string path = AssetFiles.FromRoot(_root, entry.Path);
        EnsureIndexedSidecar(entry, path);
        var document = AssetFiles.Read<JsonObject>(path + ".meta");
        var previous = document.Deserialize<Metadata>(SceneSerializer.JsonOptions)!.Texture ?? new TextureImportSettings();
        if (previous != settings)
        {
            document["texture"] = JsonSerializer.SerializeToNode(settings, SceneSerializer.JsonOptions);
            AssetFiles.Write(path + ".meta", document);
        }
        _textureSettings[id] = settings;
    }

    internal (DecodedImage Image, TextureDescriptor Descriptor) ReadTexture(AssetId id)
    {
        string path = GetPath(id, AssetKind.Texture);
        try
        {
            var image = PngDecoder.Decode(PngDecoder.ReadFile(path));
            var descriptor = _authoring
                ? new TextureDescriptor(image.Width, image.Height, GetTextureSettings(id)) { Sprites = _spriteRegions.GetValueOrDefault(id) }
                : _descriptors[id];
            if (image.Width != descriptor.Width || image.Height != descriptor.Height)
                throw new InvalidDataException("PNG dimensions disagree with its manifest descriptor.");
            if (_authoring) descriptor.Validate();
            return (image, descriptor);
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException($"Texture '{id}' at '{path}': {error.Message}", error);
        }
    }

    public AssetDatabase(string assetRoot) : this(assetRoot, true) { }
    private AssetDatabase(string assetRoot, bool authoring)
    {
        _root = Path.GetFullPath(assetRoot);
        _authoring = authoring;
    }

    public IEnumerable<AssetEntry> Entries => _paths.Values.OrderBy(item => item.Path, StringComparer.Ordinal);

    public bool TryGet(string path, out AssetEntry? entry) => _paths.TryGetValue(AssetFiles.Normalize(path), out entry);
    public bool TryGet(AssetId id, out AssetEntry? entry) => _ids.TryGetValue(id, out entry);

    public AssetEntry Resolve(AssetId id, AssetKind kind)
    {
        if (!_ids.TryGetValue(id, out var entry))
            throw new InvalidDataException($"Asset '{id}' is missing from '{_root}'.");
        if (entry.Kind != kind)
            throw new InvalidDataException($"Asset '{id}' at '{entry.Path}' is {entry.Kind}; expected {kind}.");
        return entry;
    }

    public string GetPath(AssetId id, AssetKind kind) => AssetFiles.FromRoot(_root, Resolve(id, kind).Path);

    public InputAsset LoadInput(AssetId id)
    {
        if (!_inputs.TryGetValue(id, out var asset))
        {
            asset = InputAsset.Load(GetPath(id, AssetKind.Input));
            asset.Source = this;
            asset.Id = id;
            _inputs.Add(id, asset);
        }
        return asset;
    }

    /// <summary>Loads an animation clip asset. Clips are cached per database and validated against the sprite index.</summary>
    /// <exception cref="InvalidDataException">The asset is missing, malformed, or references an unknown sprite.</exception>
    public AnimationClip LoadAnimation(AssetId id)
    {
        if (!_animations.TryGetValue(id, out var clip))
        {
            string path = GetPath(id, AssetKind.Animation);
            clip = AnimationClipFile.Read(path);
            foreach (var track in clip.Tracks)
            {
                if (track is not AnimationTrack<AssetReference> sprites)
                    continue;
                foreach (var key in sprites.Keys)
                {
                    if (!_ids.TryGetValue(key.Value.Id, out var texture) || texture.Kind != AssetKind.Texture)
                        throw new InvalidDataException($"Animation '{path}' references sprite asset '{key.Value.Id}', which is not an imported texture.");
                    if (!RegionList(key.Value.Id).Any(region => region.SubAsset == key.Value.SubAsset))
                        throw new InvalidDataException($"Animation '{path}' references sprite '{key.Value.SubAsset}', which is missing from texture '{key.Value.Id}'.");
                }
            }
            clip.Id = id;
            clip.Source = this;
            _animations.Add(id, clip);
        }
        return clip;
    }

    public PrefabAsset LoadPrefab(AssetId id, ComponentRegistry registry) =>
        PrefabSerializer.Load(GetPath(id, AssetKind.Prefab), registry);

    public AssetId CreatePrefab(string destination, GameObject root, ComponentRegistry registry)
    {
        RequireAuthoring();
        var relative = AssetFiles.Normalize(destination);
        if (Kind(relative) != AssetKind.Prefab || _paths.ContainsKey(relative))
            throw new InvalidDataException("Choose a new .prefab path inside the project asset folder.");
        var path = CheckDestination(relative, null);
        var id = new AssetId(Guid.NewGuid());
        PrefabSerializer.Save(path, id, root, registry);
        try { AssetFiles.Write(path + ".meta", new Metadata(1, id), overwrite: false); }
        catch (Exception error)
        {
            var errors = new CleanupErrors(); errors.Add(error); errors.Run(() => File.Delete(path)); errors.Throw();
        }
        Add(new AssetEntry(id, relative, AssetKind.Prefab), _paths, _ids);
        return id;
    }

    public void Refresh() => Scan(createMissing: true);

    public void ReadSource() => ReadSource(CancellationToken.None);

    internal void ReadSource(CancellationToken cancellationToken) => Scan(createMissing: false, cancellationToken);

    private void Scan(bool createMissing, CancellationToken cancellationToken = default)
    {
        RequireAuthoring();
        AssetFiles.RejectLink(_root);
        var nextPaths = new Dictionary<string, AssetEntry>(StringComparer.OrdinalIgnoreCase);
        var nextIds = new Dictionary<AssetId, AssetEntry>();
        var nextSettings = new Dictionary<AssetId, TextureImportSettings>();
        var nextRegions = new Dictionary<AssetId, SpriteRegion[]>();
        var missing = new List<AssetEntry>();
        var pending = new Stack<string>();
        pending.Push(_root);
        while (pending.TryPop(out var folder))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entries = Directory.GetFileSystemEntries(folder);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in entries.Order(StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileName(path);
                if (!AssetFiles.IsContent(name) && !name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    continue;
                AssetFiles.RejectLink(path);
                if (!names.Add(name))
                    throw new InvalidDataException($"Case-colliding entries in '{folder}': '{name}'.");
            }
            var sources = entries.Select(Path.GetFileName).Where(name => AssetFiles.IsContent(name!))
                .ToHashSet(StringComparer.Ordinal);
            foreach (var path in entries.Order(StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileName(path);
                if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                {
                    if (!name.EndsWith(".meta", StringComparison.Ordinal) || Directory.Exists(path) || !sources.Contains(name[..^5]))
                        throw new InvalidDataException($"Orphaned or incorrectly named metadata '{path}'.");
                    continue;
                }
                if (!AssetFiles.IsContent(name))
                    continue;
                string relative = AssetFiles.Normalize(Path.GetRelativePath(_root, path));
                if (!string.Equals(Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar)), path, StringComparison.Ordinal))
                    throw new InvalidDataException($"Non-portable filename '{path}'.");
                var kind = Directory.Exists(path) ? AssetKind.Directory : Kind(path);
                if (kind == AssetKind.Directory)
                    pending.Push(path);
                var embedded = kind switch
                {
                    AssetKind.Scene => ReadSceneId(path),
                    AssetKind.Prefab => ReadPrefabId(path),
                    _ => AssetId.Empty
                };
                string sidecar = path + ".meta";
                AssetId id;
                TextureImportSettings? settings = null;
                SpriteRegion[]? regions = null;
                if (File.Exists(sidecar))
                {
                    var meta = AssetFiles.Read<Metadata>(sidecar);
                    if (meta.Version != 1 || meta.Id.IsEmpty)
                        throw new InvalidDataException($"Invalid metadata version or identity in '{sidecar}'.");
                    id = meta.Id;
                    settings = meta.Texture;
                    regions = meta.Sprites;
                }
                else
                {
                    if (_paths.ContainsKey(relative))
                        throw new InvalidDataException($"Known asset '{relative}' lost its metadata. Restore the original sidecar.");
                    if (!createMissing)
                        throw new InvalidDataException($"Missing metadata '{sidecar}'. Run an authoring refresh.");
                    id = embedded.IsEmpty ? new AssetId(Guid.NewGuid()) : embedded;
                    missing.Add(new(id, relative, kind));
                }
                if (!embedded.IsEmpty && embedded != id)
                    throw new InvalidDataException($"Embedded identity at '{relative}' does not match its sidecar.");
                if (_paths.TryGetValue(relative, out var known) && known.Id != id)
                    throw new InvalidDataException($"Asset identity changed at '{relative}'. Restore the original sidecar or reopen the project after an intentional replacement.");
                Add(new AssetEntry(id, relative, kind), nextPaths, nextIds);
                if (kind == AssetKind.Texture)
                {
                    settings ??= new TextureImportSettings();
                    try
                    {
                        settings.Validate();
                        SpriteRegion.Validate(regions, PngDecoder.MaxDimension, PngDecoder.MaxDimension);
                    }
                    catch (InvalidDataException error) { throw new InvalidDataException($"'{sidecar}': {error.Message}", error); }
                    nextSettings.Add(id, settings);
                    if (regions is { Length: > 0 }) nextRegions.Add(id, regions);
                }
                else if (settings is not null || regions is not null)
                    throw new InvalidDataException($"'{sidecar}': texture settings and sprite regions require a PNG source.");
            }
        }

        foreach (var entry in missing)
            AssetFiles.Write(AssetFiles.FromRoot(_root, entry.Path) + ".meta", new Metadata(1, entry.Id), overwrite: false);
        cancellationToken.ThrowIfCancellationRequested();
        _paths = nextPaths;
        _ids = nextIds;
        _textureSettings = nextSettings;
        _spriteRegions = nextRegions;
        _inputs.Clear();
        _animations.Clear();
    }

    /// <summary>Restores a missing sidecar from this index's last successfully read identity.</summary>
    public void RestoreMissingMetadata(string source)
    {
        RequireAuthoring();
        var entry = Find(source);
        var path = AssetFiles.FromRoot(_root, entry.Path);
        AssetFiles.RejectLink(path + ".meta");
        bool directory = entry.Kind == AssetKind.Directory;
        if (directory ? !Directory.Exists(path) : !File.Exists(path))
            throw new InvalidDataException($"Source '{entry.Path}' no longer exists.");
        if (entry.Kind == AssetKind.Scene && ReadSceneId(path) != entry.Id)
            throw new InvalidDataException($"Scene identity changed at '{entry.Path}'.");
        if (entry.Kind == AssetKind.Prefab && ReadPrefabId(path) != entry.Id)
            throw new InvalidDataException($"Prefab identity changed at '{entry.Path}'.");
        AssetFiles.Write(path + ".meta", new Metadata(1, entry.Id)
        {
            Texture = _textureSettings.GetValueOrDefault(entry.Id), Sprites = _spriteRegions.GetValueOrDefault(entry.Id)
        }, overwrite: false);
        ReadSource();
    }

    public void Move(string source, string destination)
    {
        RequireAuthoring();
        source = AssetFiles.Normalize(source);
        destination = AssetFiles.Normalize(destination);
        var entry = Find(source);
        if (entry.Path == destination)
            return;
        var from = AssetFiles.FromRoot(_root, entry.Path);
        var to = CheckDestination(destination, entry);
        if (entry.Kind == AssetKind.Directory && destination.StartsWith(entry.Path + "/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Cannot move a directory into itself.");
        EnsureIndexedSidecar(entry, from);
        bool directory = entry.Kind == AssetKind.Directory;
        if (!directory && Kind(to) != entry.Kind)
            throw new InvalidDataException("The move must retain its source kind.");
        MoveEntry(from, to, directory);
        try { MoveEntry(from + ".meta", to + ".meta", false); }
        catch (Exception error)
        {
            var errors = new CleanupErrors();
            errors.Add(error);
            errors.Run(() => MoveEntry(to, from, directory));
            errors.Throw();
        }
        ReadSource();
    }

    public AssetId Duplicate(string source, string destination)
    {
        RequireAuthoring();
        var entry = Find(source);
        if (entry.Kind == AssetKind.Directory)
            throw new InvalidOperationException("Duplicate files individually.");
        var to = CheckDestination(AssetFiles.Normalize(destination), null);
        if (Kind(to) != entry.Kind)
            throw new InvalidDataException("The duplicate must retain its source kind.");
        var from = AssetFiles.FromRoot(_root, entry.Path);
        EnsureIndexedSidecar(entry, from);
        var id = new AssetId(Guid.NewGuid());
        bool created = false;
        try
        {
            if (entry.Kind is AssetKind.Scene or AssetKind.Prefab)
            {
                var scene = AssetFiles.Read<JsonObject>(from);
                scene["id"] = id.ToString();
                AssetFiles.Write(to, scene, overwrite: false);
            }
            else
                File.Copy(from, to, overwrite: false);
            created = true;
            var metadata = AssetFiles.Read<JsonObject>(from + ".meta");
            metadata["id"] = id.ToString();
            AssetFiles.Write(to + ".meta", metadata, overwrite: false);
        }
        catch (Exception error)
        {
            var errors = new CleanupErrors();
            errors.Add(error);
            if (created)
                errors.Run(() => File.Delete(to));
            errors.Throw();
        }
        ReadSource();
        return id;
    }

    internal (AssetId Id, string Path) CreateSceneCopy(string destination, SceneData data)
    {
        RequireAuthoring();
        var relative = AssetFiles.Normalize(Path.GetRelativePath(_root, destination));
        if (_paths.ContainsKey(relative))
            throw new IOException($"Asset destination '{relative}' is already indexed.");
        var to = CheckDestination(relative, null);
        if (Kind(to) != AssetKind.Scene)
            throw new InvalidDataException("Choose a .scene path inside the project asset folder.");
        var id = new AssetId(Guid.NewGuid());
        SceneSerializer.WriteAuthored(to, data with { Id = id.Value }, overwrite: false);
        try
        {
            AssetFiles.Write(to + ".meta", new Metadata(1, id), overwrite: false);
        }
        catch (Exception error)
        {
            var errors = new CleanupErrors();
            errors.Add(error);
            errors.Run(() => File.Delete(to));
            errors.Throw();
        }
        Add(new AssetEntry(id, relative, AssetKind.Scene), _paths, _ids);
        return (id, to);
    }

    internal void CheckSceneSidecar(AssetId id)
    {
        var entry = Resolve(id, AssetKind.Scene);
        var path = AssetFiles.FromRoot(_root, entry.Path);
        EnsureIndexedSidecar(entry, path);
    }

    internal AssetEntry[] RuntimeEntries() => Entries.Where(x => x.Kind is AssetKind.Scene or AssetKind.Input or AssetKind.Texture or AssetKind.Animation).ToArray();

    internal static AssetDatabase FromManifest(string root, AssetEntry[] entries, ImportedTexture[]? textures = null)
    {
        var result = new AssetDatabase(root, false);
        foreach (var texture in textures ?? [])
        {
            if (texture is null || texture.Descriptor is null || texture.Id.IsEmpty ||
                texture.Texture != TextureDescriptor.TextureKey || texture.Sprite != TextureDescriptor.SpriteKey ||
                !result._descriptors.TryAdd(texture.Id, texture.Descriptor))
                throw new InvalidDataException("Invalid or duplicate imported texture descriptor.");
            texture.Descriptor.Validate();
        }
        foreach (var entry in entries)
        {
            if (entry is null || entry.Kind is not (AssetKind.Scene or AssetKind.Input or AssetKind.Texture or AssetKind.Animation) || entry.Id.IsEmpty ||
                AssetFiles.Normalize(entry.Path) != entry.Path || Kind(entry.Path) != entry.Kind)
                throw new InvalidDataException($"Invalid runtime manifest entry '{entry}'.");
            var path = AssetFiles.FromRoot(root, entry.Path);
            if (!File.Exists(path))
                throw new InvalidDataException($"Manifest asset '{entry.Path}' is missing.");
            if (entry.Kind == AssetKind.Scene && ReadSceneId(path) != entry.Id)
                throw new InvalidDataException($"Scene '{entry.Path}' does not match its manifest identity.");
            if (entry.Kind == AssetKind.Texture && !result._descriptors.ContainsKey(entry.Id))
                throw new InvalidDataException($"Texture '{entry.Path}' has no imported descriptor.");
            Add(entry, result._paths, result._ids);
        }
        if (result._descriptors.Count != result._ids.Values.Count(entry => entry.Kind == AssetKind.Texture))
            throw new InvalidDataException("Manifest contains an orphaned texture descriptor.");
        return result;
    }

    private static void Add(AssetEntry entry, Dictionary<string, AssetEntry> paths, Dictionary<AssetId, AssetEntry> ids)
    {
        if (!paths.TryAdd(entry.Path, entry))
            throw new InvalidDataException($"Case-colliding asset path '{entry.Path}'.");
        if (!ids.TryAdd(entry.Id, entry))
            throw new InvalidDataException($"Duplicate asset '{entry.Id}' at '{ids[entry.Id].Path}' and '{entry.Path}'.");
    }

    private AssetEntry Find(string path) => TryGet(path, out var entry) ? entry! :
        throw new InvalidDataException($"Unknown source path '{path}'.");

    private static void EnsureIndexedSidecar(AssetEntry entry, string path)
    {
        var meta = AssetFiles.Read<Metadata>(path + ".meta");
        if (meta.Version != 1 || meta.Id != entry.Id)
            throw new InvalidDataException($"Sidecar for '{entry.Path}' changed. Refresh the asset index.");
    }

    private string CheckDestination(string relative, AssetEntry? source)
    {
        if (relative.Split('/').Any(part => !AssetFiles.IsContent(part)))
            throw new InvalidDataException($"Excluded asset destination '{relative}'.");
        var to = AssetFiles.FromRoot(_root, relative);
        if (!Directory.Exists(Path.GetDirectoryName(to)))
            throw new DirectoryNotFoundException(Path.GetDirectoryName(to));
        var existing = Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(to)!)
            .Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (source is null || !relative.Equals(source.Path, StringComparison.OrdinalIgnoreCase))
            if (existing.Contains(Path.GetFileName(to)) || existing.Contains(Path.GetFileName(to) + ".meta"))
                throw new IOException($"Asset destination '{relative}' already exists.");
        return to;
    }

    private static void MoveEntry(string source, string destination, bool directory)
    {
        void MovePath(string from, string to)
        {
            if (directory) Directory.Move(from, to);
            else File.Move(from, to);
        }

        if (!source.Equals(destination, StringComparison.OrdinalIgnoreCase))
        {
            MovePath(source, destination);
            return;
        }
        string temporary = Path.Combine(Path.GetDirectoryName(source)!, $".{Guid.NewGuid():N}.tmp");
        MovePath(source, temporary);
        try { MovePath(temporary, destination); }
        catch (Exception error)
        {
            var errors = new CleanupErrors();
            errors.Add(error);
            errors.Run(() => MovePath(temporary, source));
            errors.Throw();
        }
    }

    private void RequireAuthoring()
    {
        if (!_authoring)
            throw new InvalidOperationException("Runtime asset manifests are read-only.");
    }

    private static AssetKind Kind(string path) => TextureImporter.Supports(path) ? AssetKind.Texture : Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".scene" => AssetKind.Scene, ".input" => AssetKind.Input, ".anim" => AssetKind.Animation,
        ".prefab" => AssetKind.Prefab, _ => AssetKind.Source
    };

    private static AssetId ReadSceneId(string path)
    {
        var scene = AssetFiles.Read<JsonElement>(path);
        if (scene.ValueKind != JsonValueKind.Object || !scene.TryGetProperty("version", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) ||
            number != SceneSerializer.CurrentVersion || !scene.TryGetProperty("id", out var identity) ||
            identity.ValueKind != JsonValueKind.String || !AssetId.TryParse(identity.GetString(), out var id) || id.IsEmpty)
            throw new InvalidDataException($"Scene '{path}' has an invalid version or identity.");
        return id;
    }

    private static AssetId ReadPrefabId(string path)
    {
        var prefab = AssetFiles.Read<JsonElement>(path);
        if (prefab.ValueKind != JsonValueKind.Object || !prefab.TryGetProperty("version", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) ||
            number != PrefabSerializer.CurrentVersion || !prefab.TryGetProperty("id", out var identity) ||
            identity.ValueKind != JsonValueKind.String || !AssetId.TryParse(identity.GetString(), out var id) || id.IsEmpty)
            throw new InvalidDataException($"Prefab '{path}' has an invalid version or identity.");
        return id;
    }

    private sealed record Metadata(int Version, AssetId Id)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public TextureImportSettings? Texture { get; init; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public SpriteRegion[]? Sprites { get; init; }
    }
}
