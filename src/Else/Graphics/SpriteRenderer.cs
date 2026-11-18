using System.Numerics;

namespace Else;

public sealed class SpriteRenderer : Component
{
    public Sprite? Sprite;
    public Color32 Tint = new(255, 255, 255);
    public bool FlipX;
    public bool FlipY;
    /// <summary>Lower values render first within the current sprite sorting range.</summary>
    public int SortingOrder;
    [NonSerialized] public SpriteMaterial? Material;

    private void Render()
    {
        if (Sprite is not { } sprite || Graphics2D.View is not { } view)
            return;
        if (!sprite.Texture.IsValid || sprite.Texture.Owner != GraphicsResources.Current)
            throw new InvalidOperationException("The sprite does not belong to the current live graphics context.");

        var material = Material;
        if (material is not null && Graphics2D.Current is not ISpriteMaterialDevice)
            throw new NotSupportedException("The active graphics device does not support custom sprite materials.");

        var (a, b, c, d) = SpriteQuad.Project(sprite.Region, sprite.Texture.Width, sprite.Texture.Height,
            sprite.Pivot, sprite.PixelsPerUnit, Transform.WorldMatrix, view, FlipX, FlipY);
        var ab = b.Position - a.Position;
        var ad = d.Position - a.Position;
        if (ab.X * ad.Y - ab.Y * ad.X > 0)
            (b, d) = (d, b);
        var quad = new SpriteQuad(a, b, c, d);
        Graphics2D.Sprites!.Add(sprite.Texture.Handle, quad, Tint, SortingOrder, material);
    }
}

public readonly record struct SpriteVertex(Vector2 Position, Vector2 UV);
public readonly record struct SpriteQuad(SpriteVertex A, SpriteVertex B, SpriteVertex C, SpriteVertex D)
{
    internal static SpriteQuad Project(PixelRegion region, int width, int height, Vector2 pivot, float pixelsPerUnit,
        Matrix4x4 matrix, View2D view, bool flipX, bool flipY)
    {
        var size = new Vector2(region.Width / pixelsPerUnit, region.Height / pixelsPerUnit);
        float left = -pivot.X * size.X;
        float top = pivot.Y * size.Y;
        float right = left + size.X, bottom = top - size.Y;
        float u0 = (float)region.X / width, v0 = (float)region.Y / height;
        float u1 = (float)(region.X + region.Width) / width;
        float v1 = (float)(region.Y + region.Height) / height;
        if (flipX) (u0, u1) = (u1, u0);
        if (flipY) (v0, v1) = (v1, v0);

        var a = new SpriteVertex(Project(left, top), new(u0, v0));
        var b = new SpriteVertex(Project(left, bottom), new(u0, v1));
        var c = new SpriteVertex(Project(right, bottom), new(u1, v1));
        var d = new SpriteVertex(Project(right, top), new(u1, v0));
        return new(a, b, c, d);

        Vector2 Project(float x, float y)
        {
            var world = Vector3.Transform(new Vector3(x, y, 0), matrix);
            return view.Project(new(world.X, world.Y));
        }
    }
}
