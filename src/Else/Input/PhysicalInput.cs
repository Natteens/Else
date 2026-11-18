namespace Else;

public enum Key
{
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    Space, Left, Right, Up, Down, Enter, Escape
}

public enum GamepadButton { South, East, West, North, LeftBumper, RightBumper, Start, Select }
public enum GamepadAxis { LeftX, LeftY, RightX, RightY, LeftTrigger, RightTrigger }

public interface IPhysicalInput
{
    bool Focused { get; }
    bool IsDown(Key key);
    bool IsDown(int pad, GamepadButton button);
    float ReadAxis(int pad, GamepadAxis axis);
}

internal sealed class InputSnapshot
{
    private IPhysicalInput? _device;
    private readonly Dictionary<Key, bool> _keys = [];
    private readonly Dictionary<(int, GamepadButton), bool> _buttons = [];
    private readonly Dictionary<(int, GamepadAxis), float> _axes = [];

    public void Begin(IPhysicalInput device)
    {
        _device = device.Focused ? device : null;
        _keys.Clear();
        _buttons.Clear();
        _axes.Clear();
    }

    public void End() => _device = null;

    public bool IsDown(Key key)
    {
        if (_device is null)
            return false;
        if (!_keys.TryGetValue(key, out var down))
            _keys.Add(key, down = _device.IsDown(key));
        return down;
    }

    public bool IsDown(int pad, GamepadButton button)
    {
        if (_device is null)
            return false;
        if (!_buttons.TryGetValue((pad, button), out var down))
            _buttons.Add((pad, button), down = _device.IsDown(pad, button));
        return down;
    }

    public float ReadAxis(int pad, GamepadAxis axis)
    {
        if (_device is null)
            return 0;
        if (!_axes.TryGetValue((pad, axis), out var value))
            _axes.Add((pad, axis), value = _device.ReadAxis(pad, axis));
        return float.IsFinite(value) ? Math.Clamp(value, -1, 1) : 0;
    }
}
