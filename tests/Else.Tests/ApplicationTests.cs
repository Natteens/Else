using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class ApplicationTests
{
    [Fact]
    public void PartialInitializationShutsDownAndPreservesPrimaryFailure()
    {
        var backend = new Backend { FailClose = true };
        var game = new FailingGame();
        var error = Assert.Throws<AggregateException>(() => new Application().Run(new(), game, backend.Composition, TimeProvider.System));
        Assert.Same(game.Failure, error.InnerExceptions[0]);
        Assert.True(game.ShutdownCalled);
        Assert.True(backend.Closed);
        Assert.Throws<InvalidOperationException>(() => Time.FrameCount);
    }

    [Fact]
    public void ChecksSettingsBeforeOpeningPlatform()
    {
        var backend = new Backend();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Application().Run(new() { Width = 0 }, new FailingGame(), backend.Composition, TimeProvider.System));
        Assert.False(backend.Opened);
    }

    [Fact]
    public void OnlyRenderCanDrawAndControlledExitClosesTheWindow()
    {
        var app = new Application();
        var backend = new Backend();
        var game = new RenderGame(app);
        app.Run(new(), game, backend.Composition, TimeProvider.System);
        Assert.Equal(1, backend.Rectangles);
        Assert.True(backend.Closed);
        Assert.True(game.Object!.IsDestroyed);
    }

    [Fact]
    public void SandboxMovesAndResetsThroughItsPublicActions()
    {
        var backend = new Backend { FrameLimit = 4 };
        var basePath = Path.Combine(AppContext.BaseDirectory, "ElseContent");
        var manifest = AssetFiles.Read<RuntimeProject>(Path.Combine(basePath, "Project.runtime.json"));
        var assets = AssetDatabase.FromManifest(Path.Combine(basePath, "Assets"), manifest.Entries, manifest.Textures);
        var registry = new ComponentRegistry(assets);
        registry.Discover(typeof(Sandbox.RectanglePlayerController).Assembly);
        var legacy = AssetId.Parse("3358bc4d-cd1e-4f54-9c02-0bead802e655");
        var controls = assets.LoadInput(manifest.Project.Input!.Value);
        var document = SceneSerializer.Load(assets.GetPath(legacy, AssetKind.Scene), registry);
        new Application().Run(manifest.Project.Settings, new FixtureGame((world, input) =>
        {
            input.Load(controls, controls.Id);
            SceneSerializer.InstantiateInto(world, document, registry);
        }), backend.Composition, new FrameClock());
        Assert.Equal(new Vector2(160, 120), backend.Positions[0]);
        Assert.Equal(new Vector2(191.25f, 120), backend.Positions[1]);
        Assert.Equal(new Vector2(160, 120), backend.Positions[2]);
        Assert.Equal(new Vector2(160, 120), backend.Positions[3]);
        Assert.All(backend.Sizes, size => Assert.Equal(new Vector2(48, 48), size));
        Assert.True(backend.Closed);
    }

    [Fact]
    public void SandboxLoadsImportedSpriteAndMovesInWorldSpace()
    {
        var backend = new Backend { FrameLimit = 4, GraphicsProject = true };
        var project = Application.PrepareProject("ElseContent/Project.runtime.json", typeof(Sandbox.RectanglePlayerController).Assembly);
        new Application().Run(project.Settings, project.Game, backend.Composition, new FrameClock());
        Assert.Equal(new Vector2(442, 234), backend.Sprites[0].A.Position);
        Assert.Equal(new Vector2(473.5f, 234), backend.Sprites[1].A.Position);
        Assert.Equal(new Vector2(442, 234), backend.Sprites[2].A.Position);
        Assert.Equal(new Vector2(442, 202.5f), backend.Sprites[3].A.Position);
        Assert.Equal(new Vector2(550, 342), backend.Sprites[0].C.Position);
        Assert.Equal(Vector2.Zero, backend.Sprites[0].A.UV);
        Assert.Equal(Vector2.One, backend.Sprites[0].C.UV);
        Assert.Equal(new[] { "create", "release", "close" }, backend.GraphicsEvents);
        Assert.Empty(backend.Positions);
        Assert.True(backend.Closed);
    }

    private sealed class FixtureGame(Action<World, InputContext> initialize) : IGame
    {
        public void Initialize(World world, InputContext input) => initialize(world, input);
        public void Update(FrameTime time) { }
        public void Shutdown() { }
    }

    [Fact]
    public void SequentialRunsHaveDistinctRuntimeIds()
    {
        var app = new Application();
        var first = new RenderGame(app);
        var second = new RenderGame(app);
        app.Run(new(), first, new Backend().Composition, new FrameClock());
        app.Run(new(), second, new Backend().Composition, new FrameClock());
        Assert.True(first.Object!.IsDestroyed);
        Assert.True(second.Object!.IsDestroyed);
        Assert.NotEqual(first.Object.Id, second.Object.Id);
    }

    [Fact]
    public void MissingProjectManifestFailsBeforeOpeningThePlatform()
    {
        var backend = new Backend();
        Assert.Throws<FileNotFoundException>(() => PrepareAndRun());
        Assert.False(backend.Opened);
        Assert.Throws<InvalidOperationException>(() => Sandbox.Input.Player.Move);

        void PrepareAndRun()
        {
            var project = Application.PrepareProject("Missing.runtime.json", typeof(Sandbox.RectanglePlayerController).Assembly);
            new Application().Run(project.Settings, project.Game, backend.Composition, new FrameClock());
        }
    }

    private sealed class FrameClock : TimeProvider
    {
        private long _tick;
        public override long TimestampFrequency => 8;
        public override long GetTimestamp() => _tick++;
    }

    private sealed class FailingGame : IGame
    {
        public Exception Failure { get; } = new InvalidOperationException("Initialization failed.");
        public bool ShutdownCalled { get; private set; }
        public void Initialize() => throw Failure;
        public void Update(FrameTime time) { }
        public void Shutdown() => ShutdownCalled = true;
    }

    private sealed class RenderGame(Application app) : IGame
    {
        public GameObject? Object { get; private set; }
        public void Initialize() => throw new InvalidOperationException();
        public void Initialize(World world, InputContext input)
        {
            Object = world.CreateGameObject("probe");
            Object.AddComponent<DrawProbe>();
        }
        public void Update(FrameTime time)
        {
            if (time.FrameNumber > 1)
                app.RequestExit();
        }
        public void Shutdown() { }
    }

    public sealed class DrawProbe : Component
    {
        private void Update() => Assert.Throws<InvalidOperationException>(() =>
            Graphics2D.FillRectangle(Vector2.Zero, Vector2.One, new(255, 255, 255)));
        private void Render() => Graphics2D.FillRectangle(Vector2.Zero, Vector2.One, new(255, 255, 255));
    }

    private sealed class Backend : IRuntimeHost, IRenderSurface, IGraphicsDevice
    {
        public bool FailClose { get; init; }
        public bool GraphicsProject { get; init; }
        public List<SpriteQuad> Sprites { get; } = [];
        public List<string> GraphicsEvents { get; } = [];
        public RuntimeBackend Composition => new(this, this, this);
        public Vector2 LogicalSize => ViewportSize;
        public Vector2 DrawableSize => ViewportSize;
        public Vector2 DrawingSize => ViewportSize;
        public void Attach() { }
        public void Detach() { }
        void IGraphicsDevice.Open() { }
        void IGraphicsDevice.Close() { }
        public Vector2 ViewportSize => new(1280, 720);
        public GraphicsTextureHandle UploadTexture(int width, int height, ReadOnlySpan<byte> rgba, TextureSampling sampling)
        {
            Assert.Equal(32, width);
            Assert.Equal(32, height);
            GraphicsEvents.Add("create");
            return new(this, 1);
        }
        public void ReleaseTexture(GraphicsTextureHandle handle)
        {
            Assert.False(Closed);
            GraphicsEvents.Add("release");
        }
        public void DrawSprite(GraphicsTextureHandle handle, in SpriteQuad quad, Color32 tint)
        {
            Assert.True(_drawing);
            Sprites.Add(quad);
        }
        public int FrameLimit { get; init; } = int.MaxValue;
        public List<Vector2> Positions { get; } = [];
        public List<Vector2> Sizes { get; } = [];
        private int _frames;
        public bool Closed { get; private set; }
        public bool Opened { get; private set; }
        public int Rectangles { get; private set; }
        private bool _drawing;

        public bool Focused => true;
        public bool ShouldClose => _frames >= FrameLimit;
        public void Open(ApplicationSettings settings) => Opened = true;
        public void Close()
        {
            Closed = true;
            GraphicsEvents.Add("close");
            if (FailClose)
                throw new InvalidOperationException("Close failed.");
        }

        public bool IsDown(Key key) => (_frames, key) is (1, Key.D) or (2, Key.R) || GraphicsProject && (_frames, key) is (3, Key.W);
        public bool IsDown(int pad, GamepadButton button) => false;
        public float ReadAxis(int pad, GamepadAxis axis) => 0;
        public bool TryBeginFrame() => _drawing = true;
        public void Clear(Color32 color) => Assert.True(_drawing);
        public void Present()
        {
            _drawing = false;
            _frames++;
        }
        public void FillRectangle(Vector2 position, Vector2 size, Color32 color)
        {
            Assert.True(_drawing);
            Rectangles++;
            Positions.Add(position);
            Sizes.Add(size);
        }
    }
}
