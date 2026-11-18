# Graphics2D

## World-space sprites

Add an enabled `SpriteRenderer` and assign an imported [Sprite](textures-and-sprites.md). The project loader automatically registers `Else.SpriteRenderer` and `Else.Camera2D`. For a scene example, see the [Sandbox](../../samples/Else.Sandbox/Assets/Scenes/Main.scene).

The renderer applies the full world matrix to the four sprite corners. Parent transforms, rotation in the sprite plane, scale, negative scale and shear affect the resulting quad. The camera projects XY and ignores depth. Use world +X right and +Y up. `Tint` multiplies RGBA channels, while `FlipX` and `FlipY` reverse sampling along the corresponding image axis.

Set `SpriteRenderer.SortingOrder` to an integer to control draw order. Lower
values, including negative values, draw first. Ties use world insertion order
and component attachment order. The scene serializer stores the field. Older
scenes use zero, which preserves their original order. A gameplay change takes
effect the next time the renderer's callback queues that sprite.

## Camera2D

The first effectively active camera in world and component order supplies the view for the frame. Without an eligible camera, world sprites are skipped. Screen-space drawing remains available. `OrthographicSize` is half the visible world height. The camera's world position centers the view, and the viewport aspect determines its width. The camera accepts translation through its transform hierarchy. A world matrix with rotation or scale is rejected.

Use `WorldToScreen(point, viewport)` and `ScreenToWorld(point, viewport)` to convert between world XY and top-left screen coordinates for a specified viewport. The application uses the current window's logical dimensions. Resizing
updates the aspect ratio while preserving the visible world height. A future
pixel-perfect mode can render to a virtual-resolution surface and present it
with integer scaling and letterboxing. Sprite projection currently preserves
fractional positions and leaves gameplay transforms untouched.

## Screen-space rectangles

Call `Graphics2D.FillRectangle(position, size, color)` from a component's `Render` callback on the application thread. The application clears the framebuffer before rendering. Position is the rectangle's top-left corner in pixels, with +X right and +Y down. The rectangle is axis-aligned. `Color32` alpha defaults to 255. Screen-space drawing uses no world camera. Each rectangle separates the
sprite submissions on either side into distinct sorting ranges. Render
callbacks still run in their existing order.

`Graphics2D.DrawingSize` provides the logical viewport during a Render callback. For a world-space overlay after ordinary drawings, see [DebugDraw](debug-draw.md).

## Desktop backends

Raylib is the default. The standalone [SDL_GPU host](../../samples/Else.Sandbox.SdlGpu/README.md)
runs the same Sandbox gameplay assembly and assets with an explicit Direct3D 12
or Vulkan device. It uses the same logical screen coordinates and camera. Device
presentation applies the conversion to clip space. SDL_GPU batches consecutive
compatible quads in the resulting draw order, including tinted sprites. An
intervening incompatible quad splits the batch and preserves transparent
compositing. Raylib uses the same logical sorting and submits each quad through
its existing drawing path. See the
[ownership and cleanup contracts](../development/architecture.md#ownership-and-failure).

[Sprite shaders and materials](sprite-materials.md) describes the opt-in SDL_GPU material workflow.
