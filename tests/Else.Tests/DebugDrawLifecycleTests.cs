using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class DebugDrawLifecycleTests
{
    [Fact]
    public void UpdatesAndRenderUseOneOverlayAndSkippedFramesDoNotRetainTransients()
    {
        var app = new Application();
        var game = new Game();
        var backend = new Backend();
        app.Run(new() { FixedDeltaTime = .05f }, game, new(backend, backend, backend), new Clock());

        Assert.Equal(new[] { "2: rectangle", "2: 2,3,3,4,5", "3: rectangle", "3: 2,5",
            "4: rectangle", "4: 5", "5: rectangle", "6: rectangle", "6: 5" }, backend.Events);
        Assert.Throws<ObjectDisposedException>(() => game.Commands.Enabled = true);
        Assert.Throws<InvalidOperationException>(() => DebugDraw.Current);
        var second = new Backend();
        app.Run(new() { FixedDeltaTime = .05f }, new Game(), new(second, second, second), new Clock());
        Assert.Equal(backend.Events, second.Events);
    }

    private sealed class Clock : TimeProvider
    {
        private long _tick;
        public override long TimestampFrequency => 8;
        public override long GetTimestamp() => _tick++;
    }

    private sealed class Game : IGame
    {
        public DebugDrawCommands Commands { get; private set; } = null!;
        private Camera2D _camera = null!;

        public void Initialize(World world, InputContext input)
        {
            Commands = world.Debug;
            Assert.Same(Commands, DebugDraw.Current);
            _camera = world.CreateGameObject("Camera").AddComponent<Camera2D>();
            world.CreateGameObject("Callbacks").AddComponent<Callbacks>();
        }

        public void Update(FrameTime time)
        {
            switch (time.FrameNumber)
            {
                case 1: Mark(1); Mark(2, .3f); break;
                case 2: Mark(4); Time.TimeScale = 0; break;
                case 5: _camera.Enabled = false; break;
                case 6: _camera.Enabled = true; break;
            }
        }

        public void Shutdown() { }
    }

    public sealed class Callbacks : Component
    {
        private void FixedUpdate() => Mark(3);

        private void Render()
        {
            Graphics2D.FillRectangle(Vector2.Zero, Vector2.One, new(255, 255, 255));
            Mark(5);
        }
    }

    private static void Mark(byte red, float duration = 0) => DebugDraw.Point(Vector2.Zero, new(red, 0, 0), duration);

    private sealed class Backend : IRuntimeHost, IRenderSurface, IGraphicsDevice, IDebugDrawDevice
    {
        private int _frame;
        public List<string> Events { get; } = [];
        public Vector2 LogicalSize => DrawingSize;
        public Vector2 DrawingSize => new(200, 100);
        public Vector2 DrawableSize => DrawingSize;
        public bool ShouldClose => _frame >= 7;
        public bool Focused => true;
        public void Open(ApplicationSettings settings) { }
        void IGraphicsDevice.Open() { }
        public void Close() { }
        public void Attach() { }
        public void Detach() { }
        public void PumpEvents() => _frame++;
        public bool TryBeginFrame() => _frame != 1;
        public void Present() { }
        public void Clear(Color32 color) { }
        public bool IsDown(Key key) => false;
        public bool IsDown(int pad, GamepadButton button) => false;
        public float ReadAxis(int pad, GamepadAxis axis) => 0;
        public GraphicsTextureHandle UploadTexture(int width, int height, ReadOnlySpan<byte> rgba, TextureSampling sampling) => default;
        public void ReleaseTexture(GraphicsTextureHandle resource) { }
        public void DrawSprite(GraphicsTextureHandle resource, in SpriteQuad quad, Color32 tint) { }
        public void FillRectangle(Vector2 position, Vector2 size, Color32 color) => Events.Add($"{_frame}: rectangle");
        public void DrawDebugTriangles(ReadOnlySpan<DebugDrawVertex> vertices)
        {
            var ids = new List<byte>();
            for (int i = 0; i < vertices.Length; i += 6)
                ids.Add(vertices[i].Color.R);
            Events.Add($"{_frame}: {string.Join(',', ids)}");
        }
    }
}
