using System.Diagnostics;
using System.Numerics;
using Else.SdlGpu;

namespace Else.GraphicsSample;

internal sealed class DebugDemo(Application app, string mode, SdlGpuCapture? capture = null,
    string? directory = null, RuntimeBackend? backend = null) : IGame
{
    internal static ApplicationSettings Settings => new() { Title = "Else DebugDraw" };
    private static readonly Color32 Cyan = new(80, 220, 240);
    private static readonly Color32 Green = new(126, 239, 142);
    private static readonly Color32 Orange = new(255, 165, 91);
    private static readonly Color32 Violet = new(175, 147, 255);

    private readonly Process _process = Process.GetCurrentProcess();
    private readonly int _count = int.TryParse(mode, out int count) ? count : 0;
    private DebugDrawCommands _draw = null!;
    private InputAction<bool> _toggle = null!;
    private Mover? _mover;
    private long _start, _allocated;
    private TimeSpan _cpu;
    private SdlGpuStatistics _initial;

    internal static void Run(string[] args)
    {
        if (args.Length > 3) throw new ArgumentException("Use debug [raylib|direct3d12|vulkan] [demo|disabled|empty|100|1000|4000] [capture-directory].");
        string driver = args.FirstOrDefault() ?? "raylib";
        string mode = args.ElementAtOrDefault(1) ?? "demo";
        string? directory = args.ElementAtOrDefault(2);
        if (mode is not ("demo" or "disabled" or "empty" or "100" or "1000" or "4000"))
            throw new ArgumentException($"Unknown debug scenario: {mode}.");
        var app = new Application();
        if (driver == "raylib")
        {
            if (directory is not null) throw new ArgumentException("The sample's capture switch requires Direct3D 12 or Vulkan.");
            app.Run(Settings, new DebugDemo(app, mode));
        }
        else
        {
            var capture = directory is null ? null : new SdlGpuCapture();
            var backend = SdlGpuBackend.Create(driver, capture);
            app.Run(Settings, new DebugDemo(app, mode, capture, directory, backend), backend);
        }
    }

    public void Initialize(World world, InputContext input)
    {
        _draw = world.Debug;
        _draw.Enabled = mode != "disabled";
        var camera = world.CreateGameObject("Camera").AddComponent<Camera2D>();
        camera.OrthographicSize = 4;
        if (mode != "demo") return;
        _mover = world.CreateGameObject("Moving target").AddComponent(new Mover(camera));
        _toggle = input.CreateMap("Debug").AddButton("Toggle", InputBinding.Key(Key.Space));
        DebugDraw.Box(new(-4, 2.45f), new(2.1f, .7f), .12f, Violet, duration: .85f, thickness: 3);
    }

    public void Update(FrameTime time)
    {
        var frame = time.FrameNumber;
        if (_mover is { } mover)
        {
            mover.Transform.Position = new(-4 + .75f * MathF.Sin((float)frame / 26f), 0, 0);
            if (_toggle.WasPressed) _draw.Enabled = !_draw.Enabled;
            if (capture is not null && frame == 105) _draw.Enabled = false;
            DrawDemo(mover.Transform.Position);
            if (capture is not null && frame is 20 or 80 or 110)
                Capture(frame);
            if (capture is not null && frame == 115) app.RequestExit();
            return;
        }

        if (frame == 40)
        {
            _process.Refresh();
            _cpu = _process.TotalProcessorTime;
            _initial = Statistics;
            _start = Stopwatch.GetTimestamp();
            _allocated = GC.GetAllocatedBytesForCurrentThread();
        }
        if (frame == 140)
        {
            Report();
            app.RequestExit();
            return;
        }
        int count = _count == 4000 && frame < 12 ? 100 : _count;
        for (int i = 0; i < count; i++)
        {
            var center = new Vector2(-6.7f + i % 80 * .17f, 3.3f - i / 80 * .135f);
            _draw.Rectangle(center, new(.11f, .085f), Cyan);
        }
        if (capture is not null && frame == 30) Capture(frame);
    }

    public void Shutdown() => _process.Dispose();

    private static void DrawDemo(Vector3 moving)
    {
        var center = new Vector2(moving.X, moving.Y);
        DebugDraw.Circle(center, 1.43f, new(58, 170, 190, 56), filled: true);
        DebugDraw.Circle(center, 1.43f, Cyan);
        DebugDraw.Rectangle(center, new(1.12f, .87f), Cyan, thickness: 3);
        DebugDraw.Capsule(new(-.8f, -.75f), new(-.8f, .75f), .42f, new(100, 210, 110, 65), filled: true);
        DebugDraw.Capsule(new(-.8f, -.75f), new(-.8f, .75f), .42f, Green, thickness: 3);

        Vector2 hit = new(4.3f, .4f);
        DebugDraw.Box(new(4.8f, .4f), new(.9f, 2.3f), -.14f, Violet, filled: true);
        DebugDraw.Arrow(new(1, -1), hit, Orange, thickness: 3);
        DebugDraw.Arrow(hit, hit + new Vector2(-.8f, .85f), Green, thickness: 3);
        DebugDraw.Point(hit, new(255, 241, 207), size: 9);
        DebugDraw.Polyline([new(1, -2.3f), new(2.4f, -1.95f), new(3.8f, -2.3f), new(5.2f, -1.95f)], Violet);
        DebugDraw.Polygon([new(-1.45f, -2.5f), new(-.8f, -2.15f), new(-.15f, -2.5f)], Green, thickness: 3);
    }

    private void Capture(long frame) => capture!.Request(image =>
    {
        Directory.CreateDirectory(directory!);
        File.WriteAllBytes(Path.Combine(directory!, $"{frame}-{image.Width}x{image.Height}.rgba"), image.Rgba);
    });

    private SdlGpuStatistics Statistics => backend is null ? default : SdlGpuBackend.GetStatistics(backend);

    private void Report()
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread() - _allocated;
        double elapsed = Stopwatch.GetElapsedTime(_start).TotalMilliseconds;
        _process.Refresh();
        var end = Statistics;
        Console.WriteLine($"{mode}: commands/frame={_count}; 100 frames; wall={elapsed / 100:F3} ms/frame; process CPU={(_process.TotalProcessorTime - _cpu).TotalMilliseconds / 100:F3} ms/frame; managed={allocated} bytes; RSS={_process.WorkingSet64}; dropped={_draw.DroppedCommands}");
        if (backend is not null)
        {
            Console.WriteLine($"presents={end.Presents - _initial.Presents}; debug draws={end.DebugDraws - _initial.DebugDraws}; vertices={end.DebugVertices - _initial.DebugVertices}; indices=0; buffer uploads={end.BufferUploads - _initial.BufferUploads}; upload bytes={end.BufferUploadBytes - _initial.BufferUploadBytes}; vertex capacity={end.VertexCapacityBytes}; programs={end.ShaderPrograms}; pipelines={end.Pipelines}; textures={end.TextureUploads}; new pipelines={end.Pipelines - _initial.Pipelines}; new textures={end.TextureUploads - _initial.TextureUploads}");
        }
    }

    private sealed class Mover(Camera2D camera) : Component
    {
        private void Render()
        {
            var viewport = Graphics2D.DrawingSize;
            var position = camera.WorldToScreen(new(Transform.Position.X, Transform.Position.Y), viewport);
            var size = new Vector2(74, 52) * (viewport.Y / 720);
            Graphics2D.FillRectangle(position - size * .5f, size, new(45, 86, 112));
        }
    }
}
