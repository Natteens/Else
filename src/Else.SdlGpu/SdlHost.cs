using System.Diagnostics;
using System.Numerics;

using static SDL3.SDL;

namespace Else.SdlGpu;

internal sealed unsafe class SdlHost : IRuntimeHost
{
    private static int _claimed;
    private bool _ownsSdl;
    private bool _close;
    private uint _windowId;
    private readonly bool[] _pressed = new bool[(int)Scancode.Count];
    private readonly List<(uint Id, nint Pointer)> _pads = [];
    internal nint Window { get; private set; }
    internal int TargetFps { get; private set; }
    internal long FrameStarted { get; private set; }
    public bool ShouldClose => _close;
    public bool Focused => Window != 0 && GetWindowFlags(Window).HasFlag(WindowFlags.InputFocus);
    public Vector2 LogicalSize => Size(false);
    internal Vector2 DrawableSize => Size(true);

    public void Open(ApplicationSettings settings)
    {
        if (Interlocked.CompareExchange(ref _claimed, 1, 0) != 0)
            throw new InvalidOperationException("An Else SDL host is already running.");
        _ownsSdl = true;
        SdlCall.Check(Init(InitFlags.Video | InitFlags.Gamepad), "initialize video and gamepads");
        if (GetVersion() != 3_004_020)
            throw new InvalidOperationException($"Expected native SDL 3.4.20, loaded '{GetRevision()}'. Restore the pinned SDL native package.");
        _close = false;
        TargetFps = settings.TargetFPS;
        Window = SdlCall.Check(CreateWindow(settings.Title, settings.Width, settings.Height,
            WindowFlags.Resizable | WindowFlags.HighPixelDensity), "create the window");
        _windowId = GetWindowID(Window);
        var gamepads = GetGamepads(out _) ?? throw SdlCall.Error("enumerate gamepads");
        foreach (uint pad in gamepads) AddPad(pad);
    }

    public void PumpEvents()
    {
        FrameStarted = Stopwatch.GetTimestamp();
        Array.Clear(_pressed);
        Event input;
        while (PollEvent(out input))
        {
            switch ((EventType)input.Type)
            {
                case EventType.Quit:
                    _close = true;
                    break;
                case EventType.WindowCloseRequested:
                    if (input.Window.WindowID.Equals(_windowId)) _close = true;
                    break;
                case EventType.WindowFocusLost:
                    if (input.Window.WindowID.Equals(_windowId)) Array.Clear(_pressed);
                    break;
                case EventType.KeyDown:
                    var scan = (int)input.Key.Scancode;
                    if (input.Key.WindowID.Equals(_windowId) && (uint)scan < (uint)_pressed.Length)
                        _pressed[scan] = true;
                    break;
                case EventType.GamepadAdded:
                    AddPad(input.GDevice.Which);
                    break;
                case EventType.GamepadRemoved:
                    var removed = input.GDevice.Which;
                    var index = _pads.FindIndex(pad => pad.Pointer != 0 && pad.Id.Equals(removed));
                    if (index >= 0)
                    {
                        CloseGamepad(_pads[index].Pointer);
                        _pads[index] = default;
                    }
                    break;
            }
        }
        if (IsDown(Key.Escape)) _close = true;
    }

    public bool IsDown(Key key)
    {
        int scan = (int)(key switch
        {
            >= Key.A and <= Key.Z => Scancode.A + (int)key,
            Key.Space => Scancode.Space,
            Key.Left => Scancode.Left,
            Key.Right => Scancode.Right,
            Key.Up => Scancode.Up,
            Key.Down => Scancode.Down,
            Key.Enter => Scancode.Return,
            Key.Escape => Scancode.Escape,
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        });
        // A down/up pair can arrive in one pump. Preserve the press for one sample.
        var keys = GetKeyboardState(out _);
        return (uint)scan < (uint)keys.Length && (keys[scan] || _pressed[scan]);
    }

    public bool IsDown(int pad, GamepadButton button)
    {
        var device = Pad(pad);
        return device != 0 && GetGamepadButton(device, button switch
        {
            GamepadButton.South => SDL3.SDL.GamepadButton.South,
            GamepadButton.East => SDL3.SDL.GamepadButton.East,
            GamepadButton.West => SDL3.SDL.GamepadButton.West,
            GamepadButton.North => SDL3.SDL.GamepadButton.North,
            GamepadButton.LeftBumper => SDL3.SDL.GamepadButton.LeftShoulder,
            GamepadButton.RightBumper => SDL3.SDL.GamepadButton.RightShoulder,
            GamepadButton.Start => SDL3.SDL.GamepadButton.Start,
            GamepadButton.Select => SDL3.SDL.GamepadButton.Back,
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        });
    }

    public float ReadAxis(int pad, GamepadAxis axis)
    {
        var device = Pad(pad);
        if (device == 0) return 0;
        short value = GetGamepadAxis(device, axis switch
        {
            GamepadAxis.LeftX => SDL3.SDL.GamepadAxis.LeftX,
            GamepadAxis.LeftY => SDL3.SDL.GamepadAxis.LeftY,
            GamepadAxis.RightX => SDL3.SDL.GamepadAxis.RightX,
            GamepadAxis.RightY => SDL3.SDL.GamepadAxis.RightY,
            GamepadAxis.LeftTrigger => SDL3.SDL.GamepadAxis.LeftTrigger,
            GamepadAxis.RightTrigger => SDL3.SDL.GamepadAxis.RightTrigger,
            _ => throw new ArgumentOutOfRangeException(nameof(axis))
        });
        return axis is GamepadAxis.LeftTrigger or GamepadAxis.RightTrigger
            ? Math.Max(0f, value / 32767f) : value / (value < 0 ? 32768f : 32767f);
    }

    public void Close()
    {
        if (!_ownsSdl) return;
        foreach (var pad in _pads)
            if (pad.Pointer != 0) CloseGamepad(pad.Pointer);
        _pads.Clear();
        if (Window != 0) DestroyWindow(Window);
        Window = 0;
        Quit();
        _ownsSdl = false;
        Volatile.Write(ref _claimed, 0);
    }

    private Vector2 Size(bool drawable)
    {
        if (Window == 0) return Vector2.Zero;
        int width, height;
        bool valid = drawable ? GetWindowSizeInPixels(Window, out width, out height) : GetWindowSize(Window, out width, out height);
        return valid ? new(width, height) : Vector2.Zero;
    }

    private nint Pad(int pad) => (uint)pad < (uint)_pads.Count ? _pads[pad].Pointer : 0;

    private void AddPad(uint id)
    {
        if (_pads.Any(pad => pad.Pointer != 0 && pad.Id.Equals(id))) return;
        var device = OpenGamepad(id);
        if (device == 0)
        {
            Console.Error.WriteLine(SdlCall.Error("open a gamepad").Message);
            return;
        }
        var index = _pads.FindIndex(pad => pad.Pointer == 0);
        if (index >= 0) _pads[index] = (id, device);
        else _pads.Add((id, device));
    }
}
