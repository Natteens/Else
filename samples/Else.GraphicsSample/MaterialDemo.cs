using System.Diagnostics;
using System.Numerics;
using Else.SdlGpu;

namespace Else.GraphicsSample;

public sealed class MaterialDemo : Component
{
    internal static int SpriteCount { get; set; }
    internal static DemoMeasurement? Measure { get; set; }
    internal static string Scenario { get; set; } = "materials";
    public Sprite? Alternate;
    public Sprite[] SheetFrames = [];
    public Sprite Source = null!;
    private SpriteMaterial? _flash;
    private SpriteParameterId _amount;

    private void Awake()
    {
        SpriteMaterial? steady = null;
        if (Scenario == "sheet" &&
            (SheetFrames.Length == 0 || SheetFrames.Any(frame => frame.Reference is null || frame.Texture != Source.Texture)))
            throw new InvalidOperationException("Sheet frames must be imported regions of the sample texture.");

        if (Scenario is "materials" or "grouped" or "sheet")
        {
            var shader = SpriteShader.FromEmbeddedResources(typeof(MaterialDemo).Assembly, "Flash",
                SpriteShaderParameter.Float("Amount"), SpriteShaderParameter.Color("Color", new(255, 255, 255)));
            var definition = new SpriteMaterialDefinition(shader);
            _flash = definition.CreateInstance();
            _amount = shader.GetParameter("Amount");
            if (Scenario != "sheet")
            {
                steady = definition.CreateInstance();
                steady.SetFloat(_amount, 0.9f);
                steady.SetColor("Color", new(255, 96, 48));
            }
        }

        int columns = (int)MathF.Ceiling(MathF.Sqrt(SpriteCount * 1.8f));
        int rows = (SpriteCount + columns - 1) / columns;
        for (int i = 0; i < SpriteCount; i++)
        {
            var obj = GameObject.World.CreateGameObject($"Sprite {i + 1}");
            if (SpriteCount == 3)
                obj.Transform.Position = new((i - 1) * 2.5f, 0, 0);
            else
            {
                obj.Transform.Position = new((i % columns + .5f) * 13 / columns - 6.5f,
                    3.6f - (i / columns + .5f) * 7.2f / rows, 0);
                float scale = Math.Min(12f / columns, 6.8f / rows);
                obj.Transform.Scale = new(scale, scale, 1);
            }
            var renderer = obj.AddComponent(new SpriteRenderer { Sprite = Source });
            switch (Scenario)
            {
                case "materials":
                    renderer.Material = i == 0 ? null : i % 2 == 1 ? _flash : steady;
                    break;
                case "grouped":
                    renderer.Material = i < SpriteCount / 2 ? _flash : steady;
                    break;
                case "sheet":
                    renderer.Sprite = SheetFrames[i % SheetFrames.Length];
                    renderer.Material = _flash;
                    renderer.FlipX = i % 2 == 1;
                    renderer.FlipY = i % 4 >= 2;
                    break;
                case "shared":
                    if (i % 2 == 1) renderer.Tint = new(90, 170, 255);
                    break;
                case "mixed-texture":
                    if (i % 2 == 1) renderer.Sprite = Alternate;
                    break;
                case "overlap":
                    obj.Transform.Position = Vector3.Zero;
                    renderer.SortingOrder = i == 2 ? -1 : 1;
                    renderer.Tint = i switch
                    {
                        0 => new(0, 0, 255, 128),
                        1 => new(0, 255, 0, 128),
                        _ => new(255, 0, 0, 128)
                    };
                    break;
            }
        }
    }

    private void Update()
    {
        float amount = (MathF.Sin((float)Time.Elapsed * 2) + 1f) * .5f;
        if (Measure is { } test)
            test.Update(_flash, _amount);
        else
            _flash?.SetFloat(_amount, amount);
    }
}

internal sealed class DemoMeasurement(Application app, RuntimeBackend backend, SdlGpuCapture capture, string directory)
{
    private int _frame;
    private long _elapsed, _allocated, _parameterTicks;
    private TimeSpan _cpu;
    private SdlGpuStatistics _initial;
    private readonly Process _process = Process.GetCurrentProcess();

    public void Update(SpriteMaterial? animated, SpriteParameterId amount)
    {
        _frame++;
        if (_frame == 40)
        {
            _process.Refresh();
            _cpu = _process.TotalProcessorTime;
            _initial = SdlGpuBackend.GetStatistics(backend);
            _elapsed = Stopwatch.GetTimestamp();
            _allocated = GC.GetAllocatedBytesForCurrentThread();
        }
        var start = Stopwatch.GetTimestamp();
        animated?.SetFloat(amount, _frame < 12 ? 0f : _frame < 40 ? 1f : (_frame & 1) == 0 ? 0.25f : 0.75f);
        if (_frame is >= 40 and < 140) _parameterTicks += Stopwatch.GetTimestamp() - start;
        if (_frame is 3 or 15)
        {
            var name = _frame == 3 ? "before" : "after";
            capture.Request(frame =>
            {
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, $"{name}-{frame.Width}x{frame.Height}.rgba"), frame.Rgba);
            });
        }
        if (_frame == 140)
        {
            var alloc = GC.GetAllocatedBytesForCurrentThread() - _allocated;
            var elapsed = Stopwatch.GetElapsedTime(_elapsed);
            _process.Refresh();
            var end = SdlGpuBackend.GetStatistics(backend);
            Console.WriteLine($"Sprites={MaterialDemo.SpriteCount}; scenario={MaterialDemo.Scenario}; instances={(animated is null ? 0 : MaterialDemo.Scenario == "sheet" ? 1 : 2)}; programs={end.ShaderPrograms}; pipelines={end.Pipelines}; uploads={end.TextureUploads}");
            Console.WriteLine($"100 frames: presents={end.Presents - _initial.Presents}; draws={end.Draws - _initial.Draws}; logical={end.LogicalDraws - _initial.LogicalDraws}; buffer uploads={end.BufferUploads - _initial.BufferUploads}; upload bytes={end.BufferUploadBytes - _initial.BufferUploadBytes}; vertex capacity={end.VertexCapacityBytes}; new pipelines={end.Pipelines - _initial.Pipelines}; new uploads={end.TextureUploads - _initial.TextureUploads}");
            Console.WriteLine($"Wall={elapsed.TotalMilliseconds / 100:F3} ms/frame; process CPU={(_process.TotalProcessorTime - _cpu).TotalMilliseconds / 100:F3} ms/frame; update={_parameterTicks * 1e9 / Stopwatch.Frequency / 100:F0} ns/call; managed={alloc} bytes; RSS={_process.WorkingSet64} bytes.");
            app.RequestExit();
        }
    }
}
