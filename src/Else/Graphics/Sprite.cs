using System.Numerics;

namespace Else;

public readonly record struct PixelRegion(
    [property: System.Text.Json.Serialization.JsonRequired] int X,
    [property: System.Text.Json.Serialization.JsonRequired] int Y,
    [property: System.Text.Json.Serialization.JsonRequired] int Width,
    [property: System.Text.Json.Serialization.JsonRequired] int Height);

public sealed class Sprite
{
    public Sprite(Texture2D texture, PixelRegion region, Vector2 pivot, float pixelsPerUnit)
    {
        ArgumentNullException.ThrowIfNull(texture);
        if (region.Width <= 0 || region.Height <= 0 || region.X < 0 || region.Y < 0 ||
            region.X > texture.Width - region.Width || region.Y > texture.Height - region.Height)
            throw new ArgumentOutOfRangeException(nameof(region));
        if (!float.IsFinite(pivot.X) || !float.IsFinite(pivot.Y) || pivot.X is < 0 or > 1 || pivot.Y is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(pivot));
        if (!float.IsFinite(pixelsPerUnit) || pixelsPerUnit <= 0 ||
            !float.IsFinite(Math.Max(region.Width, region.Height) / pixelsPerUnit))
            throw new ArgumentOutOfRangeException(nameof(pixelsPerUnit));

        Texture = texture;
        Region = region;
        Pivot = pivot;
        PixelsPerUnit = pixelsPerUnit;
    }

    public Texture2D Texture { get; }
    public PixelRegion Region { get; }
    public Vector2 Pivot { get; }
    public float PixelsPerUnit { get; }
    public Vector2 WorldSize => new(Region.Width / PixelsPerUnit, Region.Height / PixelsPerUnit);
    /// <summary>Persistent resource reference, when loaded from project content.</summary>
    public AssetReference? Reference { get; internal init; }
    public string? Name { get; internal init; }
}
