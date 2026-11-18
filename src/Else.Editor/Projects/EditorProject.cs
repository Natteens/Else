using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

namespace Else.Editor;

internal sealed class EditorProject : IDisposable
{
    private readonly GameplayMetadataContext? _loadContext;
    private readonly ComponentRegistry _registry;
    private readonly AssetDatabase _database;
    private readonly Dictionary<AssetId, PreviewImage> _images = [];

    private EditorProject(GameProject settings, AssetDatabase assets, SceneDocument document,
        ComponentRegistry registry, GameplayMetadataContext? loadContext, CancellationToken cancellationToken)
    {
        Settings = settings;
        Document = document;
        _registry = registry;
        _loadContext = loadContext;
        _database = assets;
        Refresh(cancellationToken);
    }

    public void Refresh(CancellationToken cancellationToken = default)
    {
        Sprites.Clear();
        Diagnostics.Clear();
        var used = new HashSet<(PreviewImage, Color32)>();
        var document = Document;
        var assets = _database;
        RefreshHierarchy(cancellationToken);
        var poses = BuildPoses(document.Data.Objects, cancellationToken);
        long rasterBytes = 0;
        var images = _images;
        foreach (var obj in document.Data.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!poses[obj.Id].Active)
                continue;
            foreach (var component in obj.Components)
            {
                if (!component.Enabled || component.Type != "Else.SpriteRenderer" ||
                    !component.Values.TryGetValue("Sprite", out var reference) || reference.ValueKind == JsonValueKind.Null)
                    continue;
                try
                {
                    if (!AssetId.TryParse(reference.GetProperty("asset").GetString(), out var id) ||
                        reference.GetProperty("subAsset").GetString() != TextureDescriptor.SpriteKey)
                        throw new InvalidDataException("Expected an imported sprite reference.");
                    if (!images.TryGetValue(id, out var texture))
                    {
                        var (image, descriptor) = assets.ReadTexture(id);
                        texture = new PreviewImage(image, descriptor.Settings);
                    }
                    var tint = new Color32(255, 255, 255);
                    if (component.Values.TryGetValue("Tint", out var color))
                    {
                        if (color.GetArrayLength() != 4)
                            throw new InvalidDataException("Tint requires four byte channels.");
                        tint = new(color[0].GetByte(), color[1].GetByte(), color[2].GetByte(), color[3].GetByte());
                    }
                    var rasterKey = (texture, tint);
                    if (!used.Contains(rasterKey))
                    {
                        long bytes = texture.Image.Pixels.LongLength;
                        if (rasterBytes + bytes > 64L * 1024 * 1024)
                            throw new InvalidDataException("Scene preview exceeds its 64 MiB raster budget.");
                        if (!Rasters.ContainsKey(rasterKey))
                            Rasters.Add(rasterKey, PrepareRaster(texture.Image, tint, cancellationToken));
                        rasterBytes += bytes;
                    }
                    used.Add(rasterKey);
                    images.TryAdd(id, texture);
                    Sprites.Add(new(obj.Id, poses[obj.Id].World, texture, tint,
                        Flag(component, "FlipX"), Flag(component, "FlipY")));
                }
                catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
                                           or InvalidOperationException or KeyNotFoundException or FormatException)
                {
                    Diagnostics.Add($"{obj.Name}: {ex.Message}");
                }
            }
        }
        foreach (var key in Rasters.Keys.Where(key => !used.Contains(key)).ToArray()) Rasters.Remove(key);
        foreach (var id in images.Keys.Where(id => !used.Any(key => ReferenceEquals(key.Item1, images[id]))).ToArray())
            images.Remove(id);
    }

    public void RefreshHierarchy(CancellationToken cancellationToken = default)
    {
        Children = Document.Data.Objects.ToLookup(obj => obj.Parent);
        var rows = new List<HierarchyRow>(Document.Data.Objects.Length);
        var pending = new Stack<HierarchyRow>();
        foreach (var root in Children[null].Reverse()) pending.Push(Row(root, 0, true));
        while (pending.TryPop(out var row))
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add(row);
            foreach (var child in Children[row.Object.Id].Reverse())
                pending.Push(Row(child, row.Depth + 1, row.EffectiveActive));
        }
        Hierarchy = rows.ToArray();

        HierarchyRow Row(ObjectData obj, int depth, bool parentActive) =>
            new(obj, depth, obj.Active && parentActive, Children[obj.Id].Any());
    }

    public GameProject Settings { get; }
    public AssetEntry[] Assets => _database.Entries.ToArray();
    public SceneDocument Document { get; }
    public IEnumerable<ComponentMetadata> ComponentTypes => _registry.Types;
    public AssetDatabase Database => _database;
    public ILookup<Guid?, ObjectData> Children { get; private set; } = Array.Empty<ObjectData>().ToLookup(obj => obj.Parent);
    public HierarchyRow[] Hierarchy { get; private set; } = [];
    public Dictionary<(PreviewImage, Color32), byte[]> Rasters { get; } = [];
    public List<PreviewSprite> Sprites { get; } = [];
    public List<string> Diagnostics { get; } = [];

    public static EditorProject Open(string path, string? assemblyPath = null, CancellationToken cancellationToken = default, AssetId? scene = null)
    {
        var settings = GameProject.Load(path);
        var assets = settings.OpenAssets(path);
        assets.ReadSource(cancellationToken);
        settings.ValidateAssets(assets);
        var registry = new ComponentRegistry(assets);
        var id = scene ?? settings.StartupScene;
        var document = new SceneDocument(assets.GetPath(id, AssetKind.Scene), id, registry);
        registry.RegisterGraphics();
        registry.RegisterAnimation();
        GameplayMetadataContext? context = null;
        string? warning = null;
        if (assemblyPath is not null)
        {
            try
            {
                context = new GameplayMetadataContext(Path.GetFullPath(assemblyPath));
                registry.Discover(context.LoadMetadata(Path.GetFullPath(assemblyPath)));
            }
            catch (Exception error) when (error is IOException or BadImageFormatException or InvalidOperationException or ArgumentException)
            {
                context?.Unload();
                context = null;
                warning = $"Gameplay metadata unavailable: {error.Message}";
            }
        }

        EditorProject result;
        try { result = new EditorProject(settings, assets, document, registry, context, cancellationToken); }
        catch { context?.Unload(); throw; }
        if (warning is not null)
            result.Diagnostics.Add(warning);
        return result;
    }

    public ComponentMetadata? Metadata(ComponentData component) =>
        _registry.TryResolve(component.Type, out var metadata) ? metadata : null;

    public IEnumerable<KeyValuePair<string, JsonElement>> InspectorValues(ComponentData component)
    {
        var metadata = Metadata(component);
        foreach (var pair in component.Values.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            if (metadata is null || !metadata.Schema.Keys.TryGetValue(pair.Key, out var member) || member.VisibleInInspector)
                yield return pair;
    }

    public void Dispose() => _loadContext?.Unload();

    private static bool Flag(ComponentData component, string name) =>
        component.Values.TryGetValue(name, out var value) && value.GetBoolean();

    private static byte[] PrepareRaster(DecodedImage image, Color32 tint, CancellationToken cancellationToken)
    {
        var result = new byte[image.Pixels.Length];
        int stride = image.Width * 4;
        for (var y = 0; y < image.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var x = y * stride; x < (y + 1) * stride; x += 4)
            {
                int alpha = Multiply(image.Pixels[x + 3], tint.A);
                result[x] = (byte)Multiply(Multiply(image.Pixels[x], tint.R), alpha);
                result[x + 1] = (byte)Multiply(Multiply(image.Pixels[x + 1], tint.G), alpha);
                result[x + 2] = (byte)Multiply(Multiply(image.Pixels[x + 2], tint.B), alpha);
                result[x + 3] = (byte)alpha;
            }
        }
        return result;

        static int Multiply(int a, int b) => (a * b + 127) / 255;
    }

    private static Dictionary<Guid, (Matrix4x4 World, bool Active)> BuildPoses(ObjectData[] objects, CancellationToken cancellationToken)
    {
        var poses = new Dictionary<Guid, (Matrix4x4, bool)>();
        var lookup = objects.ToDictionary(obj => obj.Id);
        var pending = new Stack<ObjectData>();
        foreach (var obj in objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = obj;
            while (!poses.ContainsKey(node.Id))
            {
                pending.Push(node);
                if (node.Parent is not { } parent) break;
                node = lookup[parent];
            }
            while (pending.TryPop(out node!))
            {
                var transform = node.Transform;
                var local = Transform.ComposeLocal(SceneValidator.VectorFrom(transform.Position),
                    Transform.NormalizeRestoredRotation(SceneValidator.QuaternionFrom(transform.Rotation)),
                    SceneValidator.VectorFrom(transform.Scale));
                var (parentWorld, parentActive) = node.Parent is { } parent ? poses[parent] : (Matrix4x4.Identity, true);
                poses.Add(node.Id, (local * parentWorld, node.Active && parentActive));
            }
        }
        return poses;
    }

    private sealed class GameplayMetadataContext(string path) : AssemblyLoadContext(isCollectible: true)
    {
        private readonly AssemblyDependencyResolver _resolver = new(path);

        public Assembly LoadMetadata(string assemblyPath)
        {
            using var file = File.OpenRead(assemblyPath);
            return LoadFromStream(file);
        }

        protected override Assembly? Load(AssemblyName name)
        {
            var engine = typeof(Component).Assembly;
            if (AssemblyName.ReferenceMatchesDefinition(engine.GetName(), name))
                return engine;
            string? dependency = _resolver.ResolveAssemblyToPath(name);
            return dependency is null ? null : LoadMetadata(dependency);
        }
    }
}

internal sealed record HierarchyRow(ObjectData Object, int Depth, bool EffectiveActive, bool HasChildren);

internal sealed record PreviewImage(DecodedImage Image, TextureImportSettings Settings);

internal sealed record PreviewSprite(Guid ObjectId, Matrix4x4 Matrix, PreviewImage Image, Color32 Tint, bool FlipX, bool FlipY)
{
    public SpriteQuad Project(View2D view)
    {
        var image = Image.Image;
        var settings = Image.Settings;
        return SpriteQuad.Project(new(0, 0, image.Width, image.Height), image.Width, image.Height,
            new(settings.PivotX, settings.PivotY), settings.PixelsPerUnit, Matrix, view, FlipX, FlipY);
    }
}

internal sealed class EditorCamera
{
    public Vector2 Center { get; private set; }
    public float Zoom { get; private set; } = 1;
    public View2D View(Vector2 viewport) => new(Center, viewport, Math.Max(.01f, viewport.Y * .1f * Zoom));

    public void Reset() { Center = Vector2.Zero; Zoom = 1; }
    public void Frame(Vector2 center) => Center = center;

    public void Pan(Vector2 screenDelta, Vector2 viewport) =>
        Center -= new Vector2(screenDelta.X, -screenDelta.Y) / View(viewport).PixelsPerUnit;

    public void ZoomAt(float steps, Vector2 cursor, Vector2 viewport)
    {
        float before = View(viewport).PixelsPerUnit;
        Zoom = Math.Clamp(Zoom * MathF.Pow(1.15f, steps), .15f, 16);
        var offset = cursor - viewport * .5f;
        Center += new Vector2(offset.X, -offset.Y) * (1 / before - 1 / View(viewport).PixelsPerUnit);
    }
}
