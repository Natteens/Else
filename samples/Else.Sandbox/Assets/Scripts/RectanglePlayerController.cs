using System.Numerics;

namespace Else.Sandbox;

[ComponentType("Sandbox.PlayerController")]
public sealed class RectanglePlayerController : Component
{
    [NonSerialized] public Vector2 Velocity;
    [Serialize] private Vector2 _size = new(32, 32);
    public float Speed = 100;
    public GameObject ResetPoint;

    private void Update()
    {
        if (Input.Player.Reset.WasPressed && ResetPoint is { } point)
            Transform.Position = point.Transform.WorldPosition;

        Velocity = Input.Player.Move * Speed;
        Transform.Position += new Vector3(Velocity, 0) * Time.DeltaTime;
    }

    private void Render()
    {
        var position = Transform.WorldPosition;
        Graphics2D.FillRectangle(new(position.X, position.Y), _size, new(78, 209, 171));
    }
}
