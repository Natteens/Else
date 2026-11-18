using System.Numerics;

namespace Else;

public readonly record struct Color32(byte R, byte G, byte B, byte A = 255);

public static class Graphics2D
{
    [ThreadStatic] internal static IGraphicsDevice? Current;
    [ThreadStatic] internal static View2D? View;
    [ThreadStatic] internal static SpriteRenderQueue? Sprites;

    /// <summary>The current render callback's logical drawing size in pixels.</summary>
    public static Vector2 DrawingSize => Current is not null ? Viewport :
        throw new InvalidOperationException("Drawing size requires an active Render callback on this thread.");

    [ThreadStatic] internal static Vector2 Viewport;

    /// <summary>Draws a pixel-space rectangle during a component Render callback.</summary>
    /// <param name="position">Top-left corner in pixels, with positive Y pointing down.</param>
    /// <param name="size">Width and height in pixels.</param>
    /// <param name="color">RGBA byte color.</param>
    /// <exception cref="InvalidOperationException">There is no active render pass on the calling thread.</exception>
    public static void FillRectangle(Vector2 position, Vector2 size, Color32 color)
    {
        var renderer = Current ??
            throw new InvalidOperationException("Drawing requires an active Render callback on this thread.");
        Sprites?.Flush(renderer);
        renderer.FillRectangle(position, size, color);
    }
}
