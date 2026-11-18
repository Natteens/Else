using System.Numerics;

namespace Else;

public sealed class InputBinding
{
    private readonly Func<InputSnapshot, Vector2> _read;

    private InputBinding(bool vector, Func<InputSnapshot, Vector2> read)
    {
        IsVector = vector;
        _read = read;
    }

    internal bool IsVector { get; }
    internal Vector2 Read(InputSnapshot input) => _read(input);

    public static InputBinding Key(Key key)
    {
        ValidateEnum(key);
        return new(false, input => new(input.IsDown(key) ? 1 : 0, 0));
    }

    public static InputBinding Button(int pad, GamepadButton button)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pad);
        ValidateEnum(button);
        return new(false, input => new(input.IsDown(pad, button) ? 1 : 0, 0));
    }

    public static InputBinding Digital2D(Key left, Key right, Key up, Key down, bool normalize = true)
    {
        ValidateEnum(left);
        ValidateEnum(right);
        ValidateEnum(up);
        ValidateEnum(down);
        return new(true, input =>
        {
            var value = new Vector2(
                Convert.ToInt32(input.IsDown(right)) - Convert.ToInt32(input.IsDown(left)),
                Convert.ToInt32(input.IsDown(down)) - Convert.ToInt32(input.IsDown(up)));
            return normalize && value.LengthSquared() > 1 ? Vector2.Normalize(value) : value;
        });
    }

    public static InputBinding Axis(int pad, GamepadAxis axis, float deadZone = .2f)
    {
        ValidateAxis(pad, axis, deadZone);
        return new(false, input =>
        {
            float value = input.ReadAxis(pad, axis);
            return new(MathF.Abs(value) <= deadZone ? 0 : value, 0);
        });
    }

    public static InputBinding Stick(int pad, GamepadAxis x, GamepadAxis y, float deadZone = .2f)
    {
        ValidateAxis(pad, x, deadZone);
        ValidateEnum(y);
        return new(true, input =>
        {
            var value = new Vector2(input.ReadAxis(pad, x), input.ReadAxis(pad, y));
            float lengthSquared = value.LengthSquared();
            if (lengthSquared <= deadZone * deadZone)
                return Vector2.Zero;
            return lengthSquared > 1 ? Vector2.Normalize(value) : value;
        });
    }

    private static void ValidateAxis(int pad, GamepadAxis axis, float deadZone)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pad);
        ValidateEnum(axis);
        if (!float.IsFinite(deadZone) || deadZone < 0 || deadZone >= 1)
            throw new ArgumentOutOfRangeException(nameof(deadZone));
    }

    private static void ValidateEnum<T>(T value) where T : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new ArgumentOutOfRangeException(nameof(value));
    }
}
