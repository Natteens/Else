using System.Reflection;
using Else.Platform;

namespace Else;

public sealed class Application
{
    private RunState? _run;

    /// <summary>Runs a desktop game synchronously on the calling thread.</summary>
    /// <remarks>On macOS, call this method on the process main thread.</remarks>
    public void Run(ApplicationSettings settings, IGame game)
    {
        var raylib = new RaylibPlatform();
        Run(settings, game, new(raylib, raylib, raylib));
    }

    public void Run(ApplicationSettings settings, IGame game, RuntimeBackend backend) =>
        Run(settings, game, backend, TimeProvider.System);

    public void RunProject(string path, Assembly gameplayAssembly, params Assembly[] extensions)
    {
        var project = PrepareProject(path, gameplayAssembly, extensions);
        Run(project.Settings, project.Game);
    }

    public void RunProject(string path, RuntimeBackend backend, Assembly gameplayAssembly, params Assembly[] extensions)
    {
        var project = PrepareProject(path, gameplayAssembly, extensions);
        Run(project.Settings, project.Game, backend);
    }

    internal static (ApplicationSettings Settings, IGame Game) PrepareProject(string path, Assembly gameplayAssembly, params Assembly[] extensions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(gameplayAssembly);
        ArgumentNullException.ThrowIfNull(extensions);
        return RuntimeProject.Prepare(Path.GetFullPath(path, AppContext.BaseDirectory), [gameplayAssembly, .. extensions]);
    }

    /// <summary>Requests exit at the next phase boundary. May be called from another thread.</summary>
    public void RequestExit()
    {
        if (Volatile.Read(ref _run) is { } run)
            run.ExitRequested = true;
    }

    internal void Run(ApplicationSettings settings, IGame game, RuntimeBackend backend, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(backend);
        settings.Validate();

        using var backendLease = backend.Enter();
        var run = new RunState(settings, clock);
        if (Interlocked.CompareExchange(ref _run, run, null) is not null)
            throw new InvalidOperationException("This application is already running.");

        var errors = new CleanupErrors();
        var graphics = new GraphicsResources(backend.Device);
        GraphicsResources.Scope graphicsScope = default;
        bool openingDevice = false;
        bool attachingSurface = false;
        bool graphicsActive = false;
        bool initializingGame = false;
        using var scope = run.Clock.Enter();
        using var inputScope = ProjectInputContext.Enter(run.Input);
        var previousDebug = DebugDraw.Active;
        DebugDraw.Active = run.World.Debug;
        try
        {
            backend.Host.Open(settings);
            openingDevice = true;
            backend.Device.Open();
            attachingSurface = true;
            backend.Surface.Attach();
            graphicsScope = graphics.Enter();
            graphicsActive = true;
            initializingGame = true;
            game.Initialize(run.World, run.Input);
            RunFrames(game, backend, run);
        }
        catch (Exception error)
        {
            errors.Add(error);
        }
        finally
        {
            if (initializingGame)
                errors.Run(game.Shutdown);
            errors.Run(run.World.Dispose);
            DebugDraw.Active = previousDebug;
            errors.Run(run.Input.Close);
            if (graphicsActive)
            {
                errors.Run(graphics.Release);
                graphicsScope.Dispose();
            }
            if (attachingSurface) errors.Run(backend.Surface.Detach);
            if (openingDevice) errors.Run(backend.Device.Close);
            errors.Run(backend.Host.Close);
            Volatile.Write(ref _run, null);
        }
        errors.Throw();
    }

    private static void RunFrames(IGame game, RuntimeBackend backend, RunState run)
    {
        while (!run.ExitRequested && !backend.Host.ShouldClose)
        {
            backend.Host.PumpEvents();
            if (backend.Host.ShouldClose) break;
            run.Clock.NextFrame();
            run.World.Debug.BeginFrame(run.Clock.RealElapsed);
            run.Input.Sample(backend.Host);

            while (!run.ExitRequested && run.Clock.TakeStep())
            {
                run.Clock.InFixedStep = true;
                try
                {
                    run.Input.BeginFixed();
                    run.World.FixedUpdate(run.Clock.FixedDelta);
                }
                finally
                {
                    run.Input.EndFixed();
                    run.Clock.InFixedStep = false;
                }
            }

            if (run.ExitRequested)
                break;
            game.Update(run.Clock.Frame);
            if (run.ExitRequested)
                break;
            run.World.Update();
            if (!run.ExitRequested)
                run.Renderer.Draw(run.World, backend.Device, backend.Surface);
            run.World.Debug.EndFrame();
        }
    }

    private sealed class RunState(ApplicationSettings settings, TimeProvider clock)
    {
        public readonly RuntimeTime Clock = new(settings, clock);
        public readonly World World = new();
        public readonly SceneRenderer Renderer = new();
        public readonly InputContext Input = new();
        public volatile bool ExitRequested;
    }
}
