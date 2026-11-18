# Physics sample

The authored scene loads dynamic boxes, circles, a capsule, a compound body,
a static floor and ramp, a kinematic platform and a sensor. Gameplay creates
two procedural circles in the same simulation. One falls through the sensor;
the other ignores the moving platform by category while still colliding
with the ground. The orange ray and blue swept circle display actual query
hits and normals. Move the capsule with WASD and toggle physics diagnostics
with Space.

```sh
dotnet run --project samples/Else.PhysicsSample -c Release
dotnet run --project samples/Else.PhysicsSample -c Release -- direct3d12 obj/physics-d3d12
dotnet run --project samples/Else.PhysicsSample -c Release -- vulkan obj/physics-vulkan
```

SDL_GPU accepts a capture directory and exits after recording two RGBA
frames with dimensions in the filenames. Without a capture directory the
sample is interactive. See [Physics Core 2D](../../docs/manual/physics-2d.md).

For headless timings, pass `benchmark`. It creates independent simulations,
warms up for 360 fixed steps and measures 180 steps with four solver substeps.
Each iteration runs 32 raycasts outside the step timer. The debug timing
covers command collection into the existing sink without projection or
presentation. Output also reports event totals, awake body count, managed
allocations on the calling thread and process working set.
