using System.Diagnostics;
using System.Numerics;

namespace Else.PhysicsSample;

internal static class PhysicsBenchmark
{
    public static void Run()
    {
        Console.WriteLine($"Box2D 3.1.0; {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}; {System.Runtime.InteropServices.RuntimeInformation.OSDescription}; {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        Measure(100, 1, allowSleep: false, diagnostics: false);
        Measure(1000, 2, allowSleep: false, diagnostics: false);
        Measure(1000, 2, allowSleep: false, diagnostics: true);
        Measure(2500, 2, allowSleep: true, diagnostics: false);
    }

    private static void Measure(int count, int shapesPerBody, bool allowSleep, bool diagnostics)
    {
        using var world = new PhysicsWorld2D(new() { EnableSleeping = allowSleep });
        using var sinkOwner = new World();
        world.DebugEnabled = diagnostics;
        var sink = sinkOwner.Debug;
        int width = (int)Math.Ceiling(Math.Sqrt(count));
        world.CreateBody(new() { Position = new(width * .5f, -.5f) }).AddShape(new BoxShape2D(width + 4, 1));
        var sensor = world.CreateBody(new() { Position = new(width * .5f, .5f) });
        sensor.AddShape(new BoxShape2D(width + 4, .35f), new ShapeSettings2D { IsSensor = true });
        var bodies = new List<PhysicsBody2D>(count);
        var box = new BoxShape2D(.45f, .4f);
        var circle = new CircleShape2D(.19f) { Offset = new(.07f, .19f) };
        for (int i = 0; i < count; i++)
        {
            var body = world.CreateBody(new()
            {
                Type = BodyType2D.Dynamic,
                Position = new(i % width + .5f, i / width * .58f + 1.2f),
                FixedRotation = true
            });
            body.AddShape(box);
            if (shapesPerBody > 1) body.AddShape(circle);
            bodies.Add(body);
        }

        var hits = new PhysicsHit2D[8];
        for (int i = 0; i < 360; i++)
        {
            world.Step(1f / 60);
            if (i >= 340) { Query(); Debug(); }
        }
        long contacts = 0, sensors = 0, stepTicks = 0, queryTicks = 0, debugTicks = 0;
        long omittedBefore = sink.DroppedCommands;
        long alloc = GC.GetAllocatedBytesForCurrentThread();
        const int iterations = 180;
        for (int i = 0; i < iterations; i++)
        {
            if (!allowSleep && i % 30 == 0) bodies[^1].ApplyImpulse(new(.05f, .6f));
            long start = Stopwatch.GetTimestamp();
            world.Step(1f / 60);
            stepTicks += Stopwatch.GetTimestamp() - start;
            foreach (var item in world.LastEvents)
                if (item.Kind is PhysicsEventKind2D.SensorBegin or PhysicsEventKind2D.SensorEnd) sensors++;
                else contacts++;
            start = Stopwatch.GetTimestamp();
            Query();
            queryTicks += Stopwatch.GetTimestamp() - start;
            start = Stopwatch.GetTimestamp();
            Debug();
            debugTicks += Stopwatch.GetTimestamp() - start;
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - alloc;
        using var process = Process.GetCurrentProcess();
        int awake = bodies.Count(b => b.IsAwake);
        double Milliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency / iterations;
        Console.WriteLine($"Bodies={world.BodyCount}; shapes={world.ShapeCount}; awake={awake}; substeps={world.Substeps}; steps={iterations}; contacts={contacts}; sensors={sensors}; debug={diagnostics}; step={Milliseconds(stepTicks):F3} ms; 32 rays={Milliseconds(queryTicks):F3} ms; debug collection={Milliseconds(debugTicks):F3} ms; omitted={sink.DroppedCommands - omittedBefore}; managed={bytes}; RSS={process.WorkingSet64}");

        void Query()
        {
            for (int i = 0; i < 32; i++)
            {
                float x = i % width + .5f;
                world.Raycast(new(x, count / width * .58f + 4), new(x, -1), hits);
            }
        }
        void Debug()
        {
            if (!diagnostics) return;
            sink.Enabled = false;
            sink.Enabled = true;
            world.DrawDebug(sink);
        }
    }
}
