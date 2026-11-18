# Third-party notices

Else's own source code, documentation and project files are licensed under the MIT License in [LICENSE](LICENSE). This file lists the other components the repository uses and where their licenses are kept. Each entry keeps the license of its upstream project. The MIT License does not apply to them.

## Runtime dependencies

| Component | Used by | License | Notice |
| --- | --- | --- | --- |
| Raylib 6.0 native library | `Else` default backend (`RaylibPlatform`) | zlib | Below. |
| Raylib-cs 8.1.0 | `Else` default backend | zlib | Below. |
| SDL3 3.4.20 native library and SDL3-CS 3.4.20 | `Else.SdlGpu` backend | zlib | [src/Else.SdlGpu/THIRD-PARTY-NOTICES.md](src/Else.SdlGpu/THIRD-PARTY-NOTICES.md) |
| Box2D 3.1.0, Box2D.NET bindings and native package | `Else` physics | MIT | [src/Else/PHYSICS-NOTICES.md](src/Else/PHYSICS-NOTICES.md) |

### Raylib 6.0 and Raylib-cs 8.1.0

Raylib-cs 8.1.0 is a managed binding declared with the zlib license in its NuGet package. Raylib 6.0 is the native library it loads. Both are distributed under the zlib license. The upstream license texts are at [Raylib-cs](https://github.com/raylib-cs/raylib-cs/blob/d7b4d3c18f95f1eff9d19a91b1f428ef7d917780/LICENSE) and [Raylib](https://github.com/raysan5/raylib/blob/6.0/LICENSE).

```text
Copyright (c) 2013-2026 Ramon Santamaria (@raysan5)

This software is provided "as-is", without any express or implied warranty. In no event
will the authors be held liable for any damages arising from the use of this software.

Permission is granted to anyone to use this software for any purpose, including commercial
applications, and to alter it and redistribute it freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not claim that you
  wrote the original software. If you use this software in a product, an acknowledgment
  in the product documentation would be appreciated but is not required.

  2. Altered source versions must be plainly marked as such, and must not be misrepresented
  as being the original software.

  3. This notice may not be removed or altered from any source distribution.
```

A game that ships the Raylib backend must include this notice with its binaries.

## Editor dependencies

The experimental editor depends on Avalonia, Dock and their supporting packages. Their notices and the native-component notices are in [src/Else.Editor/THIRD-PARTY-NOTICES.md](src/Else.Editor/THIRD-PARTY-NOTICES.md). Its publish output copies the native ANGLE, SkiaSharp and HarfBuzzSharp notices.

## Build-time tools

Shader bytecode is compiled at build time with the Microsoft DirectX Shader Compiler (`Microsoft.Direct3D.Dxc`). The compiler itself is not distributed with Else. Its compiled output is embedded in `Else.SdlGpu`.

## Sample assets

| Asset | Source | License |
| --- | --- | --- |
| Platformer character sheets (`samples/Else.Platformer/Assets/Character/`) | 2D Pixel-Art Character Template by GiMiCkO | CC0 1.0 Universal. See [its notice](samples/Else.Platformer/Assets/Character/NOTICE.md). |
| `samples/Else.Sandbox/Assets/Art/Player.png` | Not recorded in the repository | Not stated |
| `samples/Else.GraphicsSample/Assets/Art/Player.png` and `PlayerAlt.png` | Not recorded in the repository | Not stated |
| `samples/Else.Platformer/Assets/Art/White.png` | Not recorded in the repository | Not stated |

The four art files without a recorded source are not covered by the MIT License, and they are not known to be CC0. Their origin must be documented or they must be replaced before the samples are distributed.
