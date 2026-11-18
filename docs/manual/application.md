# Application

Call `Application.Run(ApplicationSettings, IGame)` on the thread that owns the window. On macOS, use the process's main thread. `Run` blocks until exit, and only one Else window can run at a time. `RequestExit()` can be called from another thread and takes effect at a phase boundary.

Implement `IGame.Initialize(World, InputContext)` to configure the world and actions owned by the run. The default overload calls parameterless `Initialize()` for games that implement that method. Implement `Update(FrameTime)` for application-wide frame work and `Shutdown()` for game-owned cleanup. Shutdown runs if game initialization was attempted, even if initialization threw. The application then tears down the world, input context and window.

| Setting | Default | Contract |
| --- | --- | --- |
| `Title` | `Else` | Required title containing a non-whitespace character |
| `Width`, `Height` | 1280 × 720 | Positive pixel dimensions |
| `TargetFPS` | 60 | Nonnegative cap. Zero leaves the rate uncapped by Else. |
| `FixedDeltaTime` | About 1/60 second | Finite positive fixed-step duration |
| `MaxFixedSteps` | 8 | Positive limit on fixed passes per frame |

See [First game](../getting-started/first-game.md) for a complete example, [Time](time.md) for clock behavior and [Architecture](../development/architecture.md) for phase and cleanup order.
