using System.Numerics;
using Else;

namespace ElseGame;

/// <summary>Rotates its object around the Z axis and draws a circle at its world position.</summary>
public sealed class Spinner : Component
{
    /// <summary>Rotation speed in radians per second.</summary>
    public float Speed = 1;

    private void Update()
    {
        Transform.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitZ, Speed * Time.DeltaTime);
        var position = Transform.WorldPosition;
        DebugDraw.Circle(new Vector2(position.X, position.Y), 0.5f, new Color32(78, 209, 171), filled: true);
    }
}