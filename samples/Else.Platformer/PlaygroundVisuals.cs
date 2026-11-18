using System.Numerics;

namespace Else.Platformer;

public sealed class TerrainVisual : Component
{
    public Sprite Pixel = null!;
    public Vector2 Size = Vector2.One;
    public Color32 Color = new(65, 102, 135);
    public Color32 EdgeColor = new(128, 177, 191);
    public float EdgeHeight = .06f;

    private void Awake()
    {
        AddQuad("Terrain fill", Size, 0, Color);
        if (EdgeHeight > 0) AddQuad("Terrain edge", new(Size.X, EdgeHeight), (Size.Y - EdgeHeight) * .5f, EdgeColor);
    }

    private void AddQuad(string name, Vector2 size, float y, Color32 tint)
    {
        var visual = GameObject.World.CreateGameObject(name);
        visual.Transform.Parent = Transform;
        visual.Transform.Position = new(0, y, 0);
        var sprite = new Sprite(Pixel.Texture, Pixel.Region, new(.5f), 1);
        visual.Transform.Scale = new(size, 1);
        visual.AddComponent(new SpriteRenderer { Sprite = sprite, Tint = tint, SortingOrder = -10 });
    }
}

public sealed class PlatformMotion : Component
{
    public Rigidbody2D Rigidbody = null!;
    public float Distance = 2;
    public float Frequency = 1;
    private float _center, _time;

    private void Awake() => _center = Transform.Position.X;

    private void FixedUpdate()
    {
        if (Rigidbody.Body is not { } body) return;
        _time += Time.DeltaTime;
        float target = _center + MathF.Sin(_time * Frequency) * Distance;
        body.LinearVelocity = new((target - body.Position.X) / Time.DeltaTime, 0);
    }
}

public sealed class PlaygroundCamera : Component
{
    public CharacterMotor2D Target = null!;
    public float FollowRate = 6;

    private void Update()
    {
        var desired = new Vector3(Target.Position.X + 1.25f, MathF.Max(1.25f, Target.Position.Y + .75f), Transform.Position.Z);
        Transform.Position = Vector3.Lerp(Transform.Position, desired, 1 - MathF.Exp(-FollowRate * Time.DeltaTime));
    }
}
