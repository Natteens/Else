# Time

Read `Time` during an application run on its calling thread. Access outside that scope throws. Deltas and elapsed values are in seconds. Initialization starts with zero elapsed time and frame count zero. The first frame has zero delta and count one.

- `DeltaTime` is scaled frame time during variable phases and equals `FixedDeltaTime` during a fixed pass.
- `UnscaledDeltaTime` is the real frame delta, including during fixed passes.
- `Elapsed` is accumulated scaled frame time. `UnscaledElapsed` is accumulated real time. Both use double precision.
- `FrameCount` counts frame samples. Fixed passes share the current frame count.

Set `Time.TimeScale` to a finite nonnegative number. It applies at the next frame sample. Zero pauses fixed updates and yields zero variable delta while input, variable updates and rendering continue.

When a frame exceeds the fixed-step budget, the scheduler keeps fractional time and discards whole steps above `MaxFixedSteps`. `Elapsed` still includes that discarded duration. For the order of fixed and variable phases, see [Architecture](../development/architecture.md).
