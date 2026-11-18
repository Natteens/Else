using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace Else.Tests;

public sealed class SpriteResourceTests : IDisposable
{
    private static readonly AssetId PlayerId = AssetId.Parse("75600f6f-1901-462f-adf0-da5be5aaa27d");
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("else-sprites-");

    [Fact]
    public void TypedResourcesRoundTripBeforeAwakeAndShareExactlyOneUploadPerRun()
    {
        var assets = BuiltAssets();
        Assert.Throws<InvalidOperationException>(() => assets.LoadTexture(PlayerId));
        var backend = new GraphicsProbe();
        Texture2D? first = null;
        var app = new Application();
        app.Run(new(), new SceneGame(world =>
        {
            using var source = new World();
            var registry = new ComponentRegistry(assets);
            registry.Register<References>();
            var original = source.CreateGameObject("Original").AddComponent<References>();
            first = original.Texture = assets.LoadTexture(PlayerId);
            original.Sprite = assets.LoadSprite(PlayerId);
            Assert.Same(first, original.Sprite.Texture);
            var scenePath = Path.Combine(_temp.FullName, "Main.scene");
            var doc = SceneSerializer.Capture(source, registry, "Graphics");
            SceneSerializer.Save(scenePath, doc, registry);
            var json = JsonNode.Parse(File.ReadAllText(scenePath))!;
            var encoded = json["objects"]![0]!["components"]![0]!["values"]!;
            Assert.Equal("texture", encoded["Texture"]!["subAsset"]!.GetValue<string>());
            Assert.Equal("sprite", encoded["Sprite"]!["subAsset"]!.GetValue<string>());
            Assert.Null(encoded["Empty"]);

            SceneSerializer.InstantiateInto(world, SceneSerializer.Load(scenePath, registry), registry);
            var loaded = world.Objects[0].GetComponent<References>()!;
            Assert.True(loaded.SawResources);
            Assert.Same(original.Texture, loaded.Texture);
            Assert.Same(original.Sprite, loaded.Sprite);
            loaded.Events = backend.Events;

            var foreign = new ComponentRegistry(BuiltAssets());
            foreign.Register<References>();
            Assert.Contains("different project", Assert.Throws<InvalidDataException>(() =>
                SceneSerializer.Capture(source, foreign, "Foreign")).Message);
        }), backend.Composition, TimeProvider.System);
        Assert.False(first!.IsValid);
        Assert.Equal(new[] { "upload", "destroy", "release", "close" }, backend.Events);

        var second = new GraphicsProbe();
        app.Run(new(), new SceneGame(_ =>
        {
            var texture = assets.LoadTexture(PlayerId);
            Assert.NotSame(first, texture);
            Assert.True(texture.IsValid);
        }), second.Composition, TimeProvider.System);
        Assert.Equal(new[] { "upload", "release", "close" }, second.Events);
    }

    [Fact]
    public void MissingResourceSurvivesAuthoringSaveAndFailedStartupReleasesEarlierUploads()
    {
        var assets = BuiltAssets();
        var backend = new GraphicsProbe();
        var missing = new AssetId(Guid.NewGuid());
        string path = Path.Combine(_temp.FullName, "Broken.scene");
        var game = new SceneGame(world =>
        {
            using var source = new World();
            var registry = new ComponentRegistry(assets);
            registry.Register<References>();
            var values = source.CreateGameObject("Source").AddComponent<References>();
            values.Sprite = assets.LoadSprite(PlayerId);
            values.Texture = values.Sprite.Texture;
            SceneSerializer.Save(path, SceneSerializer.Capture(source, registry, "Broken"), registry);
            var json = JsonNode.Parse(File.ReadAllText(path))!;
            var fields = json["objects"]![0]!["components"]![0]!["values"]!;
            fields["Texture"]!["subAsset"] = "sprite";
            File.WriteAllText(path, json.ToJsonString());
            Assert.Contains("Expected resource key", Assert.Throws<InvalidDataException>(() => SceneSerializer.Load(path, registry)).Message);

            fields["Texture"]!["subAsset"] = "texture";
            fields["Texture"]!["asset"] = missing.ToString();
            File.WriteAllText(path, json.ToJsonString());
            var unresolved = SceneSerializer.Load(path, registry);
            SceneSerializer.Save(path, unresolved, registry);
            Assert.Contains(missing.ToString(), File.ReadAllText(path));
            SceneSerializer.InstantiateInto(world, unresolved, registry);
        });
        var error = Assert.Throws<InvalidDataException>(() =>
            new Application().Run(new(), game, backend.Composition, TimeProvider.System));
        Assert.Contains(missing.ToString(), error.ToString());
        Assert.Equal(new[] { "upload", "release", "close" }, backend.Events);
    }

    [Fact]
    public void ProjectionUsesViewportPivotRegionHierarchyAndFlips()
    {
        var assets = BuiltAssets();
        var backend = new GraphicsProbe();
        new Application().Run(new(), new SceneGame(world =>
        {
            var camera = world.CreateGameObject("Camera").AddComponent<Camera2D>();
            camera.OrthographicSize = 2;
            camera.Transform.Position = new(1, 1, 0);
            Assert.Equal(new Vector2(100, 50), camera.WorldToScreen(new(1, 1), backend.ViewportSize));
            Assert.Equal(new Vector2(2, 2), camera.ScreenToWorld(new(125, 25), backend.ViewportSize));

            var resizedViewport = new Vector2(960, 600);
            var worldPoint = new Vector2(3, 2);
            camera.OrthographicSize = 4;
            var resizedPoint = camera.WorldToScreen(worldPoint, resizedViewport);
            Near(new(630, 225), resizedPoint);
            Near(worldPoint, camera.ScreenToWorld(resizedPoint, resizedViewport));
            camera.OrthographicSize = 2;

            var loser = world.CreateGameObject("Second camera").AddComponent<Camera2D>();
            loser.Transform.Position = new(10, 10, 0);

            var parent = world.CreateGameObject("Parent");
            parent.Transform.Position = new(1, 1, 0);
            parent.Transform.Scale = new(2, 1, 1);
            parent.Transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
            var child = world.CreateGameObject("Sprite");
            child.Transform.Parent = parent.Transform;
            child.Transform.Scale = new(-1, 1, 1);
            var renderer = child.AddComponent<SpriteRenderer>();
            var texture = assets.LoadTexture(PlayerId);
            renderer.Sprite = new Sprite(texture, new(8, 4, 16, 8), new(0, 0), 16);
            renderer.FlipX = true;
            renderer.FlipY = true;
            renderer.Tint = new(10, 20, 30, 128);

            var hidden = world.CreateGameObject("Hidden");
            hidden.Active = false;
            var inactive = world.CreateGameObject("Inactive");
            inactive.Transform.Parent = hidden.Transform;
            inactive.AddComponent<SpriteRenderer>().Sprite = assets.LoadSprite(PlayerId);

            world.CreateGameObject("Later sprite").AddComponent<SpriteRenderer>().Sprite = assets.LoadSprite(PlayerId);
        }), backend.Composition, TimeProvider.System);
        Assert.Equal(2, backend.Draws.Count);
        var (quad, tint) = backend.Draws[0];
        Assert.Equal(new Color32(10, 20, 30, 128), tint);
        Near(new(100, 50), quad.A.Position);
        Near(new(100, 100), quad.B.Position);
        Near(new(112.5f, 100), quad.C.Position);
        Near(new(112.5f, 50), quad.D.Position);
        Assert.Equal(new Vector2(.75f, .375f), quad.A.UV);
        Assert.Equal(new Vector2(.25f, .375f), quad.B.UV);
        Assert.Equal(new Vector2(.25f, .125f), quad.C.UV);
        Assert.Equal(new Vector2(.75f, .125f), quad.D.UV);
    }

    [Fact]
    public void MissingCameraSkipsSpritesAndUnsupportedCameraTransformFailsClearly()
    {
        var assets = BuiltAssets();
        var backend = new GraphicsProbe();
        new Application().Run(new(), new SceneGame(world =>
        {
            var sprite = world.CreateGameObject("Sprite").AddComponent<SpriteRenderer>();
            sprite.Sprite = assets.LoadSprite(PlayerId);
            var camera = world.CreateGameObject("Camera").AddComponent<Camera2D>();
            camera.Transform.Scale = new(2, 1, 1);
            Assert.Throws<InvalidOperationException>(() => camera.WorldToScreen(Vector2.Zero, backend.ViewportSize));
            camera.Enabled = false;
        }), backend.Composition, TimeProvider.System);
        Assert.Empty(backend.Draws);
        Assert.Equal(new[] { "upload", "release", "close" }, backend.Events);
    }

    [Fact]
    public void SortingOrderRoundTripsAndOlderScenesDefaultToZero()
    {
        string path = Path.Combine(_temp.FullName, "Order.scene");
        var registry = new ComponentRegistry();
        registry.RegisterGraphics();
        using var source = new World();
        source.CreateGameObject("Sprite").AddComponent<SpriteRenderer>().SortingOrder = -17;
        SceneSerializer.Save(path, SceneSerializer.Capture(source, registry, "Order"), registry);

        using var roundTrip = new World();
        SceneSerializer.InstantiateInto(roundTrip, SceneSerializer.Load(path, registry), registry);
        Assert.Equal(-17, roundTrip.Objects[0].GetComponent<SpriteRenderer>()!.SortingOrder);

        var json = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.True(json["objects"]![0]!["components"]![0]!["values"]!.AsObject().Remove("SortingOrder"));
        File.WriteAllText(path, json.ToJsonString());
        using var legacy = new World();
        SceneSerializer.InstantiateInto(legacy, SceneSerializer.Load(path, registry), registry);
        Assert.Equal(0, legacy.Objects[0].GetComponent<SpriteRenderer>()!.SortingOrder);
    }

    [Fact]
    public void SpritesSortStablyAroundRectanglesWithoutReorderingCallbacksOrMaterialSnapshots()
    {
        var assets = BuiltAssets();
        var backend = new GraphicsProbe();
        var shader = new SpriteShader("Test", "VSMain", "PSMain",
            [new(ShaderBinaryFormat.Dxil, "DXBC"u8, "DXBC"u8)], SpriteShaderParameter.Float("Amount"));
        var material = new SpriteMaterialDefinition(shader).CreateInstance();
        new Application().Run(new(), new SceneGame(world =>
        {
            world.CreateGameObject("Camera").AddComponent<Camera2D>();
            var sprite = assets.LoadSprite(PlayerId);
            AddSprite("first", 1, 1, material);
            world.CreateGameObject("Change").AddComponent(new RenderAction(() =>
            {
                backend.Rendering.Add("change");
                material.SetFloat("Amount", 1f);
            }));
            AddSprite("second", 2, -1, material);
            AddSprite("third", 3, 1, null);
            world.CreateGameObject("Rectangle").AddComponent(new RenderAction(() =>
            {
                backend.Rendering.Add("callback rectangle");
                DebugDraw.Point(Vector2.Zero, new(6, 0, 0));
                Graphics2D.FillRectangle(Vector2.Zero, Vector2.One, new(4, 0, 0, 128));
            }));
            AddSprite("last", 5, int.MinValue, null);

            void AddSprite(string name, byte red, int order, SpriteMaterial? custom)
            {
                var obj = world.CreateGameObject(name);
                obj.AddComponent(new RenderAction(() => backend.Rendering.Add(name)));
                obj.AddComponent(new SpriteRenderer
                {
                    Sprite = sprite, SortingOrder = order, Tint = new(red, 0, 0, 128), Material = custom
                });
            }
        }), backend.Composition, TimeProvider.System);

        Assert.Equal(new[] { "first", "change", "second", "third", "callback rectangle",
            "sprite 2", "sprite 1", "sprite 3", "rectangle 4", "last", "sprite 5", "debug 6" }, backend.Rendering);
        Assert.Equal(new[] { 1f, 0f }, backend.MaterialValues);
    }

    [Fact]
    public void ImportedRegionsRoundTripInCollectionsShareOneUploadAndUseTheirOwnUvAndPivot()
    {
        var (author, id, first, second) = NewSheet();
        var assets = BuildSheet(author, id);
        File.Delete(author.GetPath(id, AssetKind.Texture) + ".meta");
        var device = new GraphicsProbe();
        Sprite? retained = null;
        var app = new Application();
        app.Run(new(), new SceneGame(world =>
        {
            using var source = new World();
            var registry = new ComponentRegistry(assets);
            registry.Register<SheetReferences>();
            var references = source.CreateGameObject("Saved references").AddComponent<SheetReferences>();
            retained = references.Single = assets.LoadSprite(new AssetReference(id, first.SubAsset));
            var other = assets.LoadSprite(new AssetReference(id, second.SubAsset));
            Assert.Equal(first.Name, retained.Name);
            Assert.Equal(new Vector2(1, .5f), retained.WorldSize);
            Assert.Same(retained.Texture, other.Texture);
            Assert.Same(retained.Texture, assets.LoadTexture(id));
            Assert.Same(retained.Texture, assets.LoadSprite(id).Texture);
            Assert.Equal(new PixelRegion(0, 0, 32, 32), assets.LoadSprite(id).Region);
            Assert.Equal(new AssetReference(id, second.SubAsset), assets.FindSpriteRegion(id, second.Name));
            references.Frames = [other, null, retained];
            references.Sequence = [retained, other, null];
            var path = Path.Combine(_temp.FullName, "Sheet.scene");
            SceneSerializer.Save(path, SceneSerializer.Capture(source, registry, "Sheet"), registry);

            SceneSerializer.InstantiateInto(world, SceneSerializer.Load(path, registry), registry);
            var loaded = world.Objects[0].GetComponent<SheetReferences>()!;
            Assert.True(loaded.ReadyAtAwake);
            Assert.Same(retained, loaded.Frames[2]);
            Assert.Same(other, loaded.Sequence[1]);
            Assert.Equal(second.SubAsset, loaded.Frames[0]!.Reference!.Value.SubAsset);
            var json = File.ReadAllText(path);
            Assert.Contains(first.SubAsset, json);
            Assert.Contains(second.SubAsset, json);

            world.CreateGameObject("Camera").AddComponent<Camera2D>().OrthographicSize = 2;
            var visual = world.CreateGameObject("Selected");
            var parent = world.CreateGameObject("Mirrored parent");
            parent.Transform.Scale = new(-1, 1, 1);
            visual.Transform.Parent = parent.Transform;
            visual.AddComponent(new SpriteRenderer { Sprite = retained, FlipX = true, FlipY = true, Tint = new(10, 20, 30, 128) });

            references.Single = new Sprite(retained.Texture, retained.Region, retained.Pivot, retained.PixelsPerUnit);
            Assert.Contains("persistent resource identities", Assert.Throws<InvalidDataException>(() =>
                SceneSerializer.Capture(source, registry, "Procedural")).Message);
        }), device.Composition, TimeProvider.System);

        Assert.Equal(new[] { "upload", "release", "close" }, device.Events);
        Assert.False(retained!.Texture.IsValid);
        var draw = Assert.Single(device.Draws);
        Assert.Equal(new Color32(10, 20, 30, 128), draw.Tint);
        Assert.Contains(new[] { draw.Quad.A, draw.Quad.B, draw.Quad.C, draw.Quad.D },
            vertex => vertex.Position == new Vector2(100, 50) && vertex.UV == new Vector2(.75f, .375f));
        var otherRun = new GraphicsProbe();
        app.Run(new(), new SceneGame(_ =>
        {
            var loaded = assets.LoadSprite(new AssetReference(id, first.SubAsset));
            Assert.NotSame(retained, loaded);
            Assert.NotSame(retained.Texture, loaded.Texture);
        }), otherRun.Composition, TimeProvider.System);
        Assert.Equal(new[] { "upload", "release", "close" }, otherRun.Events);
    }

    [Fact]
    public void RemovedRegionIsRetainedForRepairButFailsHydrationWithoutUploading()
    {
        var (author, id, first, _) = NewSheet();
        var assets = BuildSheet(author, id);
        var path = Path.Combine(_temp.FullName, "Reference.scene");
        var firstDevice = new GraphicsProbe();
        new Application().Run(new(), new SceneGame(_ =>
        {
            using var source = new World();
            var registry = new ComponentRegistry(assets);
            registry.Register<SheetReferences>();
            source.CreateGameObject("Saved").AddComponent<SheetReferences>().Single = assets.LoadSprite(new AssetReference(id, first.SubAsset));
            SceneSerializer.Save(path, SceneSerializer.Capture(source, registry, "Sheet"), registry);
        }), firstDevice.Composition, TimeProvider.System);
        author.RemoveSpriteRegion(id, first.Id);
        var rebuilt = BuildSheet(author, id);
        var registry = new ComponentRegistry(rebuilt);
        registry.Register<SheetReferences>();
        var unresolved = SceneSerializer.Load(path, registry);
        SceneSerializer.Save(path, unresolved, registry);
        Assert.Contains(first.SubAsset, File.ReadAllText(path));
        var secondDevice = new GraphicsProbe();
        var error = Assert.Throws<InvalidDataException>(() =>
            new Application().Run(new(), new SceneGame(world => SceneSerializer.InstantiateInto(world, unresolved, registry)),
                secondDevice.Composition, TimeProvider.System));
        Assert.Contains(first.SubAsset, error.ToString());
        Assert.Equal(new[] { "close" }, secondDevice.Events);
    }

    private (AssetDatabase Assets, AssetId Id, SpriteRegion First, SpriteRegion Second) NewSheet()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_temp.FullName, "SheetSource")).FullName;
        File.Copy(TextureImportTests.Sample, Path.Combine(directory, "Sheet.png"));
        var assets = new AssetDatabase(directory);
        assets.Refresh();
        var entry = Assert.Single(assets.Entries);
        var first = assets.CreateSpriteRegion(entry.Id, "Middle", new(8, 4, 16, 8), 0, 0, 16);
        var second = assets.CreateSpriteRegion(entry.Id, "Corner", new(0, 0, 8, 8));
        return (assets, entry.Id, first, second);
    }

    private AssetDatabase BuildSheet(AssetDatabase author, AssetId id)
    {
        var entry = author.Resolve(id, AssetKind.Texture);
        string source = author.GetPath(id, AssetKind.Texture);
        string cache = Path.Combine(_temp.FullName, "Cache");
        var imported = TextureImporter.Import(source, author.GetTextureSettings(id), cache, author.RegionList(id));
        return AssetDatabase.FromManifest(Path.GetDirectoryName(source)!, [entry], [new(id, imported.Descriptor)]);
    }

    public sealed class SheetReferences : Component
    {
        public Sprite? Single;
        public Sprite?[] Frames = [];
        public List<Sprite?> Sequence = [];
        [NonSerialized] public bool ReadyAtAwake;

        private void Awake() => ReadyAtAwake = Single is { Texture.IsValid: true } &&
            Frames.Length == 3 && Frames[1] is null && ReferenceEquals(Frames[2], Single) &&
            Sequence.Count == 3 && ReferenceEquals(Sequence[1], Frames[0]);
    }

    private sealed class RenderAction(Action action) : Component
    {
        private void Render() => action();
    }

    public void Dispose() => _temp.Delete(recursive: true);

    private static void Near(Vector2 expected, Vector2 actual) =>
        Assert.True(Vector2.Distance(expected, actual) < .001f, $"Expected {expected}, got {actual}");

    private static AssetDatabase BuiltAssets()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "ElseContent");
        var manifest = AssetFiles.Read<RuntimeProject>(Path.Combine(directory, "Project.runtime.json"));
        return AssetDatabase.FromManifest(Path.Combine(directory, "Assets"), manifest.Entries, manifest.Textures);
    }

    public sealed class References : Component
    {
        public Texture2D? Texture;
        public Sprite? Sprite;
        public Texture2D? Empty;
        [NonSerialized] public bool SawResources;
        [NonSerialized] public List<string>? Events;

        private void Awake() => SawResources = Sprite is not null && Texture is { IsValid: true } &&
            ReferenceEquals(Sprite.Texture, Texture) && Empty is null;

        private void OnDestroy()
        {
            if (Events is not null)
            {
                Assert.True(Texture!.IsValid);
                Events.Add("destroy");
            }
        }
    }

    private sealed class SceneGame(Action<World> start) : IGame
    {
        public void Initialize(World world, InputContext input) => start(world);
        public void Update(FrameTime time) { }
        public void Shutdown() { }
    }

    private sealed class GraphicsProbe : IRuntimeHost, IRenderSurface, IGraphicsDevice, ISpriteMaterialDevice, IDebugDrawDevice
    {
        public RuntimeBackend Composition => new(this, this, this);
        public Vector2 LogicalSize => ViewportSize;
        public Vector2 DrawableSize => ViewportSize;
        public Vector2 DrawingSize => ViewportSize;
        public void Attach() { }
        public void Detach() { }
        void IGraphicsDevice.Open() { }
        void IGraphicsDevice.Close() { }
        public Vector2 ViewportSize => new(200, 100);
        public bool ShouldClose { get; private set; }
        public bool Focused => true;
        public List<string> Events { get; } = [];
        public List<string> Rendering { get; } = [];
        public List<float> MaterialValues { get; } = [];
        public List<(SpriteQuad Quad, Color32 Tint)> Draws { get; } = [];
        public void Open(ApplicationSettings settings) { }
        public void Close() => Events.Add("close");
        public bool IsDown(Key key) => false;
        public bool IsDown(int pad, GamepadButton button) => false;
        public float ReadAxis(int pad, GamepadAxis axis) => 0;
        public bool TryBeginFrame() => true;
        public void Clear(Color32 color) { }
        public void Present() => ShouldClose = true;
        public void FillRectangle(Vector2 position, Vector2 size, Color32 color) => Rendering.Add($"rectangle {color.R}");

        public GraphicsTextureHandle UploadTexture(int width, int height, ReadOnlySpan<byte> rgba, TextureSampling sampling)
        {
            Assert.Equal((32, 32), (width, height));
            Events.Add("upload");
            return new(this, 1);
        }

        public void ReleaseTexture(GraphicsTextureHandle handle) => Events.Add("release");

        public void DrawSprite(GraphicsTextureHandle handle, in SpriteQuad quad, Color32 tint)
        {
            Assert.Equal((nint)1, handle.GetValueFor(this));
            Draws.Add((quad, tint));
            Rendering.Add($"sprite {tint.R}");
        }
        public void DrawDebugTriangles(ReadOnlySpan<DebugDrawVertex> vertices) =>
            Rendering.Add($"debug {vertices[0].Color.R}");

        public void DrawSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint, SpriteMaterial material) =>
            DrawSprite(texture, quad, tint, material.Definition, material.ParameterValues);

        public void DrawSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint,
            SpriteMaterialDefinition definition, ReadOnlySpan<Vector4> values)
        {
            MaterialValues.Add(values[0].X);
            DrawSprite(texture, quad, tint);
        }
    }
}
