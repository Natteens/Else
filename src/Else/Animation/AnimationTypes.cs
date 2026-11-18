using System.Numerics;
using System.Runtime.CompilerServices;

namespace Else;

/// <summary>A value at a clip time in seconds, measured from the start of the clip.</summary>
public readonly record struct AnimationKey<T>(float Time, T Value);

/// <summary>A named notification at a clip time in seconds. Delivered by <see cref="AnimationPlayer.EventRaised"/>.</summary>
public readonly record struct AnimationEvent(float Time, string Name);

/// <summary>A curve that writes one public member of a component or of a <see cref="Transform"/>.</summary>
/// <remarks>
/// Track value types are <c>float</c>, <c>Vector2</c>, <c>Vector3</c>, <c>Quaternion</c> and <see cref="Color32"/>, which
/// interpolate between keys, and <c>bool</c> and <see cref="AssetReference"/> (for sprites), which hold the previous key.
/// </remarks>
public abstract class AnimationTrack
{
    private protected AnimationTrack(string target, string componentType, string member, Type valueType)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentException.ThrowIfNullOrWhiteSpace(componentType);
        ArgumentException.ThrowIfNullOrWhiteSpace(member);
        AnimationValues.CheckSupported(valueType);
        if (target.Length > 0 && target.Split('/').Any(segment => segment.Length == 0 || segment is "." or ".."))
            throw new ArgumentException($"Target path '{target}' must contain nonempty child names separated by '/'.", nameof(target));
        Target = target;
        ComponentType = componentType;
        Member = member;
        ValueType = valueType;
    }

    /// <summary>Child object path from the player's object, using '/' separators. Empty targets the player's own object.</summary>
    public string Target { get; }

    /// <summary>The CLR full name of the component type, or <c>Transform</c> to target the object's transform.</summary>
    public string ComponentType { get; }

    /// <summary>The name of a public field or property of the target.</summary>
    public string Member { get; }

    /// <summary>The track's value type.</summary>
    public Type ValueType { get; }

    /// <summary>Number of keys.</summary>
    public abstract int KeyCount { get; }

    /// <summary>Time of the last key in seconds.</summary>
    public abstract float LastKeyTime { get; }

    /// <summary>Whether values interpolate between keys (<c>true</c>) or hold the previous key (<c>false</c>).</summary>
    public bool IsContinuous => AnimationValues.IsContinuous(ValueType);
}

/// <summary>A typed animation track with keys sorted by strictly increasing time.</summary>
public sealed class AnimationTrack<T> : AnimationTrack
{
    private readonly AnimationKey<T>[] _keys;

    /// <summary>Creates a track after validating its keys.</summary>
    /// <param name="target">Child path from the player's object, or empty for the player's object.</param>
    /// <param name="componentType">The component's CLR full name, or <c>Transform</c>.</param>
    /// <param name="member">The public member to write.</param>
    /// <param name="keys">Keys with strictly increasing times in seconds that are finite and nonnegative.</param>
    /// <exception cref="ArgumentException">A key is out of order, has an invalid time or value, or the type is unsupported.</exception>
    public AnimationTrack(string target, string componentType, string member, IEnumerable<AnimationKey<T>> keys)
        : base(target, componentType, member, typeof(T))
    {
        ArgumentNullException.ThrowIfNull(keys);
        _keys = keys.ToArray();
        if (_keys.Length == 0)
            throw new ArgumentException("A track needs at least one key.", nameof(keys));
        for (int i = 0; i < _keys.Length; i++)
        {
            var key = _keys[i];
            if (!float.IsFinite(key.Time) || key.Time < 0)
                throw new ArgumentException($"Key {i} time must be finite and nonnegative.", nameof(keys));
            if (i > 0 && key.Time <= _keys[i - 1].Time)
                throw new ArgumentException($"Key times must strictly increase; key {i} does not follow key {i - 1}.", nameof(keys));
            if (!AnimationValues.IsValid(key.Value))
                throw new ArgumentException($"Key {i} has an invalid value.", nameof(keys));
        }
    }

    /// <summary>Keys sorted by time.</summary>
    public IReadOnlyList<AnimationKey<T>> Keys => _keys;

    public override int KeyCount => _keys.Length;

    public override float LastKeyTime => _keys[^1].Time;

    /// <summary>Samples the track at a time in seconds. Times before the first key or after the last key clamp to those keys.</summary>
    public T Sample(float time)
    {
        if (time <= _keys[0].Time)
            return _keys[0].Value;
        int index = Find(time);
        if (index == _keys.Length - 1 || !IsContinuous)
            return _keys[index].Value;
        var from = _keys[index];
        var to = _keys[index + 1];
        return AnimationValues.Lerp(from.Value, to.Value, (time - from.Time) / (to.Time - from.Time));
    }

    /// <summary>Index of the last key whose time is at or before <paramref name="time"/>, or 0 before the first key.</summary>
    internal int Find(float time)
    {
        if (time <= _keys[0].Time)
            return 0;
        if (time >= _keys[^1].Time)
            return _keys.Length - 1;
        int low = 0, high = _keys.Length - 1;
        while (low < high - 1)
        {
            int middle = (low + high) >> 1;
            if (_keys[middle].Time <= time) low = middle;
            else high = middle;
        }
        return low;
    }

    internal AnimationKey<T> KeyAt(int index) => _keys[index];
}

/// <summary>Value rules shared by tracks, clips and the blender.</summary>
internal static class AnimationValues
{
    internal static bool IsContinuous(Type type) =>
        type == typeof(float) || type == typeof(Vector2) || type == typeof(Vector3) ||
        type == typeof(Quaternion) || type == typeof(Color32);

    internal static void CheckSupported(Type type)
    {
        if (!IsContinuous(type) && type != typeof(bool) && type != typeof(AssetReference) && type != typeof(Sprite))
            throw new ArgumentException($"Animation tracks do not support '{type}'. Supported types are float, Vector2, Vector3, Quaternion, Color32, bool, persistent sprite references and runtime sprites.");
    }

    internal static bool IsValid<T>(T value)
    {
        if (value is float number) return float.IsFinite(number);
        if (value is Vector2 vector2) return float.IsFinite(vector2.X) && float.IsFinite(vector2.Y);
        if (value is Vector3 vector3) return float.IsFinite(vector3.X) && float.IsFinite(vector3.Y) && float.IsFinite(vector3.Z);
        if (value is Quaternion quaternion) return float.IsFinite(quaternion.X) && float.IsFinite(quaternion.Y) && float.IsFinite(quaternion.Z) && float.IsFinite(quaternion.W);
        if (value is AssetReference reference) return !reference.Id.IsEmpty && reference.SubAsset is not null && SpriteRegion.IsSpriteKey(reference.SubAsset);
        if (typeof(T) == typeof(Sprite)) return value is not null;
        return true;
    }

    internal static T Lerp<T>(T from, T to, float t)
    {
        if (typeof(T) == typeof(float))
        {
            float result = float.Lerp(Unsafe.As<T, float>(ref from), Unsafe.As<T, float>(ref to), t);
            return Unsafe.As<float, T>(ref result);
        }
        if (typeof(T) == typeof(Vector2))
        {
            var result = Vector2.Lerp(Unsafe.As<T, Vector2>(ref from), Unsafe.As<T, Vector2>(ref to), t);
            return Unsafe.As<Vector2, T>(ref result);
        }
        if (typeof(T) == typeof(Vector3))
        {
            var result = Vector3.Lerp(Unsafe.As<T, Vector3>(ref from), Unsafe.As<T, Vector3>(ref to), t);
            return Unsafe.As<Vector3, T>(ref result);
        }
        if (typeof(T) == typeof(Quaternion))
        {
            var result = Quaternion.Slerp(Unsafe.As<T, Quaternion>(ref from), Unsafe.As<T, Quaternion>(ref to), t);
            return Unsafe.As<Quaternion, T>(ref result);
        }
        if (typeof(T) == typeof(Color32))
        {
            var a = Unsafe.As<T, Color32>(ref from);
            var b = Unsafe.As<T, Color32>(ref to);
            var result = new Color32(Channel(a.R, b.R, t), Channel(a.G, b.G, t), Channel(a.B, b.B, t), Channel(a.A, b.A, t));
            return Unsafe.As<Color32, T>(ref result);
        }
        throw new InvalidOperationException($"'{typeof(T)}' is not an interpolated animation value.");
    }

    private static byte Channel(byte from, byte to, float t) =>
        (byte)Math.Clamp(MathF.Round(from + (to - from) * t), 0f, 255f);
}
