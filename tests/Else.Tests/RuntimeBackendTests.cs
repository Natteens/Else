using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class RuntimeBackendTests
{
    [Fact]
    public void MissingSurfaceFramesKeepSimulationAndCloseInReverseOrder()
    {
        var backend = new Probe();
        new Application().Run(new(), backend, backend.Composition);
        Assert.Equal(3, backend.Updates);
        Assert.Equal(new[] { new Vector2(120, 60), new Vector2(240, 60) }, backend.ClearSizes);
        Assert.Equal(new[] { "host open", "device open", "surface attach", "game start", "game stop",
            "surface detach", "device close", "host close" }, backend.Events);
        Assert.True(backend.World!.Objects.Count == 0);
    }

    [Fact]
    public void FailureDuringAttachStillDetachesAndPreservesThePrimaryError()
    {
        var backend = new Probe { FailAttach = true };
        var error = Assert.Throws<AggregateException>(() => new Application().Run(new(), backend, backend.Composition));
        Assert.Equal(new[] { "attach failed", "detach failed" }, error.InnerExceptions.Select(cause => cause.Message));
        Assert.Equal(new[] { "host open", "device open", "surface attach",
            "surface detach", "device close", "host close" }, backend.Events);
    }

    [Fact]
    public void IdenticalNativeValuesRemainQualifiedByDevice()
    {
        var first = new Probe();
        var second = new Probe();
        var resource = first.UploadTexture(1, 1, [255, 255, 255, 255], TextureSampling.Nearest);
        Assert.True(resource.IsValid);
        Assert.Equal((nint)1, resource.GetValueFor(first));
        Assert.Throws<InvalidOperationException>(() => second.ReleaseTexture(resource));
        first.ReleaseTexture(resource);
    }

    [Fact]
    public void RejectsReuseOfAnActiveCompositionWithoutClosingItsNativeOwners()
    {
        var probe = new Probe();
        var composition = probe.Composition;
        probe.OnInitialize = () =>
        {
            var error = Assert.Throws<InvalidOperationException>(() => new Application().Run(new(), probe, composition));
            Assert.Contains("already in use", error.Message);
            Assert.DoesNotContain("host close", probe.Events);
        };
        new Application().Run(new(), probe, composition);
        Assert.Single(probe.Events, item => item == "host close");
    }

    private sealed class Probe : IRuntimeHost, IGraphicsDevice, IRenderSurface, IGame
    {
        public RuntimeBackend Composition => new(this, this, this);
        public List<string> Events { get; } = [];
        public List<Vector2> ClearSizes { get; } = [];
        public World? World { get; private set; }
        public bool FailAttach { get; init; }
        public Action? OnInitialize { get; set; }
        public int Updates { get; private set; }
        private int _frame;
        public bool ShouldClose => _frame >= 3;
        public bool Focused => true;
        public Vector2 LogicalSize => DrawingSize;
        public Vector2 DrawableSize => DrawingSize * 2;
        public Vector2 DrawingSize => _frame == 3 ? new(240, 60) : new(120, 60);
        public void Open(ApplicationSettings settings) => Events.Add("host open");
        void IGraphicsDevice.Open() => Events.Add("device open");
        public void Attach()
        {
            Events.Add("surface attach");
            if (FailAttach) throw new InvalidOperationException("attach failed");
        }
        public void Initialize(World world, InputContext input)
        {
            World = world;
            world.CreateGameObject("Simulated");
            Events.Add("game start");
            OnInitialize?.Invoke();
        }
        public void PumpEvents() { }
        public bool TryBeginFrame() => ++_frame != 1;
        public void Update(FrameTime time) => Updates++;
        public void Clear(Color32 color) => ClearSizes.Add(DrawingSize);
        public void Present() { }
        public void Shutdown() => Events.Add("game stop");
        public void Detach()
        {
            Events.Add("surface detach");
            if (FailAttach) throw new InvalidOperationException("detach failed");
        }
        void IGraphicsDevice.Close()
        {
            Assert.True(World is null || World.Objects.Count == 0);
            Events.Add("device close");
        }
        public void Close() => Events.Add("host close");
        public GraphicsTextureHandle UploadTexture(int width, int height, ReadOnlySpan<byte> rgba, TextureSampling sampling) => new(this, 1);
        public void ReleaseTexture(GraphicsTextureHandle texture) => texture.GetValueFor(this);
        public void DrawSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint) => texture.GetValueFor(this);
        public void FillRectangle(Vector2 position, Vector2 size, Color32 color) { }
        public bool IsDown(Key key) => false;
        public bool IsDown(int pad, GamepadButton button) => false;
        public float ReadAxis(int pad, GamepadAxis axis) => 0;
    }
}
