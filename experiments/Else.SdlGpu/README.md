# SDL_GPU graphics experiment

This .NET 10 executable has no Else runtime dependency. It opens an SDL window,
uploads an indexed quad and a two-by-two RGBA texture, renders with HLSL shaders
into an offscreen texture, then blits to the swapchain. The target follows drawable
pixel size. Closing the window drains GPU work and releases the native resources.

On Windows, run either backend from the repository root:

```sh
dotnet run --project experiments/Else.SdlGpu -c Release -- direct3d12 --verify
dotnet run --project experiments/Else.SdlGpu -c Release -- vulkan --verify
```

Omit `--verify` to leave the window open for manual resizing. Verification samples
the offscreen quad and clear color, resizes the window, checks both pixels again
and exits. Pixel readback is used only for these verification frames.

The project pins the [ppy SDL3-CS binding](https://www.nuget.org/packages/ppy.SDL3-CS/2026.1002.1)
with native SDL binaries, and the Windows [Microsoft DXC tool package](https://www.nuget.org/packages/Microsoft.Direct3D.DXC/1.8.2505.32).
On Linux, the Vulkan path requires a working Vulkan driver and an installed DXC on
PATH or passed with `-p:DxcExecutable=/path/to/dxc`. The build generates DXIL and
SPIR-V and copies both into publish output. DXC is a build dependency only.
The Metal path requires a separate shader build and native validation.

The packages identify the managed binding as MIT and SDL as zlib. Preserve their
license notices when distributing native builds. See the
[binding source](https://github.com/ppy/SDL3-CS),
[SDL license](https://github.com/libsdl-org/SDL/blob/main/LICENSE.txt) and
[DXC license information](https://github.com/microsoft/DirectXShaderCompiler/blob/main/LICENSE.TXT).
