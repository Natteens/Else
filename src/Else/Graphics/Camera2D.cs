using System.Numerics;

namespace Else;

public sealed class Camera2D : Component
{
    private float _size = 5;

    /// <summary>Half the world-space height of the view.</summary>
    [Serialize]
    public float OrthographicSize
    {
        get => _size;
        set
        {
            if (!float.IsFinite(value) || value <= 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            _size = value;
        }
    }

    public Vector2 WorldToScreen(Vector2 world, Vector2 viewport) => CreateView(viewport).Project(world);

    public Vector2 ScreenToWorld(Vector2 screen, Vector2 viewport)
    {
        var view = CreateView(viewport);
        var offset = (screen - viewport * .5f) / view.PixelsPerUnit;
        return view.Center + new Vector2(offset.X, -offset.Y);
    }

    internal View2D CreateView(Vector2 viewport)
    {
        var matrix = Transform.WorldMatrix;
        var position = matrix.Translation;
        matrix.Translation = Vector3.Zero;
        if (matrix != Matrix4x4.Identity)
            throw new InvalidOperationException("Camera2D supports translation only, including its parents.");
        float pixelsPerUnit = viewport.Y * .5f / OrthographicSize;
        if (!float.IsFinite(viewport.X) || viewport.X <= 0 || !float.IsFinite(pixelsPerUnit) || pixelsPerUnit <= 0)
            throw new ArgumentOutOfRangeException(nameof(viewport));
        return new(new Vector2(position.X, position.Y), viewport, pixelsPerUnit);
    }
}

internal readonly record struct View2D(Vector2 Center, Vector2 Viewport, float PixelsPerUnit)
{
    public Vector2 Project(Vector2 point)
    {
        var delta = (point - Center) * PixelsPerUnit;
        return Viewport * .5f + new Vector2(delta.X, -delta.Y);
    }
}
