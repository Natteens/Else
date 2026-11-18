# Platforms

Windows, Linux and macOS are desktop targets. The table distinguishes native assets shipped in Raylib-cs 8.1.0 from verified builds and graphical operation.

| Target | Native asset | Build verified | Desktop verification |
| --- | --- | --- | --- |
| Windows x64 | `win-x64` | Debug and Release | GLFW and OpenGL 3.3 on AMD Radeon. Native framebuffer verified sprite orientation, transparency, movement and reset with simulated input. Physical gamepad pending. |
| Linux x64 | `linux-x64` | Pending | Pending |
| macOS ARM64 | `osx-arm64` | Pending | Pending |
| macOS x64 | `osx-x64` | Pending | Pending |

Use an OpenGL-capable driver and a graphical desktop. Linux needs the system libraries required by the native GLFW backend. An X11 build requires an X11 session or XWayland. On macOS, call `Application.Run` on the process's main thread.

The Windows x64 smoke test initialized OpenGL 3.3 and exited with code 0 after Alt+F4. Raylib logged native cleanup. Headless verification exercised movement and reset independently of the native window.

[Desktop smoke test](testing.md#desktop-smoke-test) · [Editor platform scope](editor.md#platform-scope)

## Experimental SDL_GPU

The SDL_GPU Sandbox host was run on Windows x64 with Direct3D 12 and Vulkan
on AMD Radeon graphics with stable SDL 3.4.20. Linux desktop, native Wayland, macOS and Metal remain
unverified. See the [SDL host setup](../../samples/Else.Sandbox.SdlGpu/README.md)
for driver and shader build requirements.
