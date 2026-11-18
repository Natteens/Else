using System.Numerics;

namespace Else;

public sealed class InputAction<T>
{
    private readonly ActionState _state;
    private readonly Func<Vector2, T> _convert;

    internal InputAction(ActionState state, Func<Vector2, T> convert)
    {
        _state = state;
        _convert = convert;
    }

    public T Value => _convert(_state.Value);
    public bool IsHeld => _state.Value != Vector2.Zero;
    /// <summary>Reports a transition from neutral to active for the current frame or fixed pass.</summary>
    public bool WasPressed => (_state.Edges & ActionState.Edge.Press) != 0;
    /// <summary>Reports a transition from active to neutral for the current frame or fixed pass.</summary>
    public bool WasReleased => (_state.Edges & ActionState.Edge.Release) != 0;
}

internal sealed class ActionState(InputContext owner, InputBinding[] bindings)
{
    private Edge _frame;
    private Edge _pending;
    private Edge _fixed;

    public Vector2 Value { get; private set; }
    public Edge Edges => owner.InFixedStep ? _fixed : _frame;

    public void Sample(InputSnapshot input, bool seed)
    {
        var best = Vector2.Zero;
        var strength = 0f;
        foreach (var binding in bindings)
        {
            var candidate = binding.Read(input);
            var magnitude = candidate.LengthSquared();
            if (magnitude > strength)
            {
                best = candidate;
                strength = magnitude;
            }
        }

        _frame = Edge.None;
        if (!seed)
        {
            if (Value == Vector2.Zero && best != Vector2.Zero)
                _frame = Edge.Press;
            else if (Value != Vector2.Zero && best == Vector2.Zero)
                _frame = Edge.Release;
        }
        _pending |= _frame;
        Value = best;
    }

    public void BeginFixed()
    {
        _fixed = _pending;
        _pending = Edge.None;
    }

    public void Reset()
    {
        Value = Vector2.Zero;
        _frame = _pending = _fixed = Edge.None;
    }

    [Flags]
    internal enum Edge { None = 0, Press = 1, Release = 2 }
}
