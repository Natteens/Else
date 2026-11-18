using System.Diagnostics;
using System.Numerics;

namespace Else.Platformer;

internal static class MovementBenchmark
{
    public static void Run()
    {
        Measure(1);
        Measure(100);
    }

    private static void Measure(int count)
    {
        using var physics = new PhysicsWorld2D();
        var positions = new Vector2[count];
        for (int i = 0; i < count; i++)
        {
            float x = i * 7;
            physics.CreateBody(new() { Position = new(x, -.25f) }).AddShape(new BoxShape2D(5, .5f));
            physics.CreateBody(new() { Position = new(x + 2.45f, 1) }).AddShape(new BoxShape2D(.15f, 2));
            physics.CreateBody(new() { Position = new(x - 2.45f, 1) }).AddShape(new BoxShape2D(.15f, 2));
            physics.CreateBody(new() { Position = new(x - 1.6f, 1.5f) }).AddShape(new BoxShape2D(1.1f, .2f));
            positions[i] = new(x, .8f);
        }
        const int warm = 180, measured = 360;
        var standing = new CharacterMoveSettings2D();
        long casts = 0, queries = 0, planes = 0, solves = 0, capped = 0, fallback = 0, clearance = 0, blocked = 0;
        long moveTicks = 0, resizeTicks = 0, allocations = 0;
        for (int frame = 0; frame < warm + measured; frame++)
        {
            if (frame == warm) allocations = GC.GetAllocatedBytesForCurrentThread();
            float direction = (frame / 48 & 1) == 0 ? 1 : -1;
            for (int i = 0; i < count; i++)
            {
                if (frame % 90 == 0) positions[i].Y -= .06f;
                if (frame % 120 == 48) positions[i].Y += .15f;
                long start = Stopwatch.GetTimestamp();
                var result = physics.MoveCharacter(positions[i], new(.1f * direction, -.02f), standing);
                if (frame >= warm) moveTicks += Stopwatch.GetTimestamp() - start;
                positions[i] = result.Position;

                if (frame % 15 == 0)
                {
                    start = Stopwatch.GetTimestamp();
                    var anchor = (frame / 15 & 1) == 0 ? positions[i] : new Vector2(i * 7 - 1.6f, .8f);
                    physics.TryResizeCharacter(anchor, standing, 1.05f, out var crouched);
                    bool clear = physics.TryResizeCharacter(crouched, standing with { Height = 1.05f }, standing.Height, out _);
                    if (frame >= warm)
                    {
                        resizeTicks += Stopwatch.GetTimestamp() - start;
                        clearance++;
                        if (!clear) blocked++;
                    }
                }

                if (frame < warm) continue;
                casts += result.Casts;
                queries += result.PlaneQueries;
                planes += result.Planes;
                solves += result.SolverIterations;
                if (result.Limited) capped++;
                fallback += result.FilteredCasts;
            }
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocations;
        Console.WriteLine($"movers={count}; measured moves={count * measured}; movement CPU elapsed={moveTicks * 1000d / Stopwatch.Frequency / measured:F4} ms/pass; resize={resizeTicks * 1e9 / Stopwatch.Frequency / clearance:F0} ns/pair; casts={casts}; plane queries={queries}; planes={planes}; solve iterations={solves}; clearance={clearance}; blocked={blocked}; capped={capped}; filtered casts={fallback}; managed={bytes} B");
    }
}
