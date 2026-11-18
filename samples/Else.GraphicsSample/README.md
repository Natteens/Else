# Graphics sample

This SDL_GPU sample loads a versioned scene, imported sprite assets and an authored
camera through Else. The sprite on the left uses the built-in shader. The two
other sprites share one material definition. The middle sprite animates a white
flash, while the right sprite keeps a steady orange parameter value.

```sh
dotnet run --project samples/Else.GraphicsSample -c Release -- direct3d12
dotnet run --project samples/Else.GraphicsSample -c Release -- vulkan
```

For a timed run, pass a count from 3 through 10,000 and an output directory. A fourth argument selects the workload.

```sh
dotnet run --project samples/Else.GraphicsSample -c Release -- vulkan 1000 obj/shared-captures shared
dotnet run --project samples/Else.GraphicsSample -c Release -- direct3d12 3 obj/overlap-captures overlap
```

- `materials` (default) alternates incompatible captured material values after the built-in sprite.
- `sheet` cycles through four persistent regions of one texture and uses a shared animated material.
- `shared` uses the built-in pipeline and one texture with alternating vertex tints.
- `grouped` draws two consecutive groups with identical values within each material.
- `mixed-texture` alternates two texture handles loaded from identically drawn PNG assets.
- `overlap` uses three translucent sprites with positive and negative sorting orders.

The timed mode saves two top-down, tightly packed RGBA captures with dimensions
in their filenames, reports counters for 100 warmed-up frames, then exits.
Captures are outside the measured interval. The report includes native indexed
draws, logical quads, buffer uploads and bytes, capacity, pipelines and texture
uploads, process CPU time, working set and managed bytes allocated on the
application thread. To compare with one call per quad, build a control with
`SpriteBatching.RunEnd` capped at one sprite and restore the source afterward.
Use the same output resolution, scene, backend and frame-rate setting in both
builds. Resize the normal sample window
to observe the same camera projection and effect at different drawable sizes.

See the [material API](../../docs/manual/sprite-materials.md) and
[SDL_GPU setup and packaging](../Else.Sandbox.SdlGpu/README.md).


## Debug drawing

The same [DebugDraw](../../docs/manual/debug-draw.md) demo runs on all three
desktop backends. Space toggles the overlay. A marker and arrow use authored
hit data, and the purple outlined box expires after a short interval.

```sh
dotnet run --project samples/Else.GraphicsSample -c Release -- debug raylib demo
dotnet run --project samples/Else.GraphicsSample -c Release -- debug direct3d12 demo obj/debug-captures
dotnet run --project samples/Else.GraphicsSample -c Release -- debug vulkan 4000
```

For measurements, replace `demo` with `disabled`, `empty`, `100`, `1000`,
or `4000`. Numeric modes draw that many rectangle outlines per frame.
The 4,000-command case starts with 100 commands to exercise buffer growth.
Each measured run covers 100 frames after warm-up at the default 1280×720
and 60 FPS. Optional SDL_GPU captures occur before measurement. A timed SDL
demo capture records the scene before and after command expiration and after
the overlay is disabled.
