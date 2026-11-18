# SDL_GPU Sandbox

This opt-in host runs the existing Else Sandbox gameplay assembly and published
project content. From the repository root on Windows:

```sh
dotnet run --project samples/Else.Sandbox.SdlGpu -c Release -- direct3d12
dotnet run --project samples/Else.Sandbox.SdlGpu -c Release -- vulkan
```

An omitted driver selects Direct3D 12 on Windows and Vulkan on Linux. The host
reports the initialized driver and fails if it cannot satisfy an explicit
request. Linux desktop execution remains unverified. macOS requires a Metal
shader and surface implementation.

In a custom host, create the backend with `SdlGpuBackend.Create("vulkan")` and
pass it as the second argument to `Application.RunProject`. Keep the manifest
and gameplay assembly from the ordinary project. The host samples SDL
scancodes and standard SDL gamepad buttons and axes, and the runtime suppresses
input while unfocused. The current Else input API exposes keyboard and gamepad
bindings. Physical gamepad behavior still needs validation.

Publish the SDL host and Raylib game from separate projects and directories:

```sh
dotnet publish samples/Else.Sandbox.SdlGpu -c Release -r win-x64 --no-self-contained
dotnet publish samples/Else.Sandbox -c Release -r win-x64 --no-self-contained
```

The SDL host includes the SDL library, the shader-bearing backend assembly and
its notices. The Raylib game has no SDL dependency. The SDL host still carries
the existing Else runtime's Raylib package transitively. Complete isolation
would move the default Raylib implementation to a separate backend package
and leave its composition in the Raylib game host.

Windows builds restore the pinned Microsoft DXC package. On Linux, provide
`dxc` on PATH or set `-p:DxcExecutable=/path/to/dxc`. HLSL compiles to embedded
DXIL and SPIR-V. Games require the native SDL library and a compatible graphics
driver. They do not need DXC at startup.

The [SDL3-CS binding](https://www.nuget.org/packages/SDL3-CS/3.4.20) and the
Windows and Linux native packages are pinned together at 3.4.20. The backend
checks the native version at startup. The Windows validation loaded
SDL 3.4.20-release-3.4.20. The isolated graphics experiment uses its original
development binding.
[Stable SDL release](https://github.com/libsdl-org/SDL/releases/tag/release-3.4.20) ·
[GPU driver requirements](https://wiki.libsdl.org/SDL3/CategoryGPU#system-requirements) ·
[Notices](../../src/Else.SdlGpu/THIRD-PARTY-NOTICES.md)

The device queues sprites and rectangles in callback order, uploads vertices
through cycling GPU buffers and submits once per normal frame. Only an explicit
`SdlGpuCapture.Request` uses offscreen rendering and synchronous readback.
Resize follows the actual acquired surface, and minimizing can pause frame
submission while the simulation and event pump continue.
