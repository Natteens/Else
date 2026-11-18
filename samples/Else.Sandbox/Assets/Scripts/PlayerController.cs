using System.Numerics;

namespace Else.Sandbox;

[ComponentType("Else.Sandbox.SpritePlayerController")]
public sealed class PlayerController : Component
{
    public float Speed = 3.5f;
    public GameObject ResetPoint;

    private void Update()
    {
        if (Input.Player.Reset.WasPressed && ResetPoint is { } point)
            Transform.Position = point.Transform.WorldPosition;

        var move = Input.Player.Move;
        Transform.Position += new Vector3(move.X, -move.Y, 0) * Speed * Time.DeltaTime;
    }
}
