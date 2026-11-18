using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class InputTests
{
    [Fact]
    public void PressHoldReleaseAndFixedEdgesAreIndependent()
    {
        var device = new Device();
        var input = new InputContext();
        var action = input.CreateMap("Player").AddButton("Jump", InputBinding.Key(Key.Space));
        input.Sample(device);
        device.Keys.Add(Key.Space);
        input.Sample(device);
        Assert.True(action.WasPressed);
        Assert.True(action.IsHeld);
        input.Sample(device);
        Assert.False(action.WasPressed);
        device.Focused = false;
        input.Sample(device);
        Assert.True(action.WasReleased);
        Assert.False(action.IsHeld);

        input.BeginFixed();
        Assert.True(action.WasPressed);
        Assert.True(action.WasPressed);
        Assert.True(action.WasReleased);
        input.EndFixed();
        input.BeginFixed();
        Assert.False(action.WasPressed);
        Assert.False(action.WasReleased);
        input.EndFixed();
        Assert.True(action.WasReleased);
    }

    [Fact]
    public void DigitalNormalizationStrongestBindingAndMapReactivation()
    {
        var device = new Device();
        device.Keys.UnionWith([Key.W, Key.D]);
        var input = new InputContext();
        var map = input.CreateMap("Player");
        var move = map.AddVector2("Move",
            InputBinding.Digital2D(Key.A, Key.D, Key.W, Key.S),
            InputBinding.Stick(0, GamepadAxis.LeftX, GamepadAxis.LeftY));
        var raw = map.AddVector2("Raw", InputBinding.Digital2D(Key.A, Key.D, Key.W, Key.S, normalize: false));
        input.Sample(device);
        Assert.Equal(Vector2.Normalize(new(1, -1)), move.Value);
        Assert.Equal(new Vector2(1, -1), raw.Value);

        map.Enabled = false;
        Assert.Equal(Vector2.Zero, move.Value);
        map.Enabled = true;
        input.Sample(device);
        Assert.False(move.WasPressed);
        Assert.True(move.IsHeld);

        var other = new InputContext();
        Assert.False(other.CreateMap("Player").AddButton("Jump", InputBinding.Key(Key.W)).IsHeld);
    }

    [Fact]
    public void AnalogDeadZoneAndDisconnectReleaseTheAction()
    {
        var device = new Device { Axis = .1f };
        var input = new InputContext();
        var trigger = input.CreateMap("Player").AddAxis("Trigger", InputBinding.Axis(0, GamepadAxis.RightTrigger));
        input.Sample(device);
        Assert.Equal(0, trigger.Value);
        device.Axis = 1;
        input.Sample(device);
        Assert.True(trigger.WasPressed);
        Assert.Equal(1, trigger.Value);
        device.Axis = 0;
        input.Sample(device);
        Assert.True(trigger.WasReleased);
    }

    private sealed class Device : IPhysicalInput
    {
        public bool Focused { get; set; } = true;
        public HashSet<Key> Keys { get; } = [];
        public float Axis { get; set; }

        public bool IsDown(Key key) => Keys.Contains(key);
        public bool IsDown(int pad, GamepadButton button) => false;
        public float ReadAxis(int pad, GamepadAxis axis) => Axis;
    }
}
