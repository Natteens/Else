using System.Numerics;

namespace Else.Platformer;

/// <summary>Shows authored poses side by side above the passage.</summary>
public sealed class SpriteGallery : Component
{
    public Sprite[] Frames = [];

    private void Awake()
    {
        for (int i = 0; i < Frames.Length; i++)
        {
            var frame = GameObject.World.CreateGameObject(Frames[i].Name ?? "Sprite region");
            frame.Transform.Parent = Transform;
            frame.Transform.Position = new((i - (Frames.Length - 1) * .5f) * .86f, 0, 0);
            frame.Transform.Scale = new Vector3(.62f, .62f, 1);
            frame.AddComponent(new SpriteRenderer { Sprite = Frames[i], Tint = new(220, 230, 255), SortingOrder = 2 });
        }
    }
}
