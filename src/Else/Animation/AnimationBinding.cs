namespace Else;

/// <summary>Owns the base value of one component member and mixes the contributions of the players that target it.</summary>
/// <remarks>
/// The base value is captured when the first player acquires the member and restored when the last player releases it.
/// Within one frame, continuous contributions are mixed in the order the players update: each contribution blends the
/// running value toward its sample by its weight. Discrete contributions replace the value when their weight is positive.
/// </remarks>
internal sealed class AnimationBlendTarget<T>
{
    private readonly Func<T> _get;
    private readonly Action<T> _set;
    private readonly bool _continuous;
    private T _base = default!;
    private T _mixed = default!;
    private long _frame = long.MinValue;
    private bool _mixedThisFrame;
    private int _owners;
    private T _lastWritten = default!;
    private bool _wrote;

    public AnimationBlendTarget(Func<T> get, Action<T> set, bool continuous)
    {
        _get = get;
        _set = set;
        _continuous = continuous;
    }

    /// <summary>Whether no player currently targets this member.</summary>
    public bool Idle => _owners == 0;

    public void Acquire()
    {
        if (_owners++ == 0)
            _base = _get();
    }

    /// <summary>Releases one owner. The last owner restores the base value unless gameplay changed the member since the last animation write.</summary>
    public void Release()
    {
        if (_owners == 0)
            return;
        if (--_owners > 0)
            return;
        if (_wrote && EqualityComparer<T>.Default.Equals(_get(), _lastWritten))
            _set(_base);
        _wrote = false;
    }

    public void Contribute(T value, float weight, long frame)
    {
        if (!_continuous)
        {
            if (weight > 0)
                Write(value);
            return;
        }
        if (_frame != frame)
        {
            _frame = frame;
            _mixedThisFrame = false;
        }
        _mixed = AnimationValues.Lerp(_mixedThisFrame ? _mixed : _base, value, weight);
        _mixedThisFrame = true;
        Write(_mixed);
    }

    private void Write(T value)
    {
        _lastWritten = value;
        _wrote = true;
        _set(value);
    }
}

/// <summary>Shares blend targets between the players of one world, keyed by the target object and member name.</summary>
internal sealed class AnimationBlendRegistry
{
    private readonly Dictionary<(object Target, string Member), object> _targets = [];

    public AnimationBlendTarget<T> Acquire<T>(object target, string member, Func<T> get, Action<T> set, bool continuous)
    {
        var key = (target, member);
        if (!_targets.TryGetValue(key, out var existing))
        {
            existing = new AnimationBlendTarget<T>(get, set, continuous);
            _targets.Add(key, existing);
        }
        var blend = (AnimationBlendTarget<T>)existing;
        blend.Acquire();
        return blend;
    }

    public void Release<T>(object target, string member, AnimationBlendTarget<T> blend)
    {
        blend.Release();
        if (blend.Idle)
            _targets.Remove((target, member));
    }

    public void Clear() => _targets.Clear();
}

/// <summary>Connects one track to one member of its resolved target.</summary>
internal abstract class AnimationBinding
{
    public abstract void Attach(AnimationBlendRegistry registry);
    public abstract void Detach(AnimationBlendRegistry registry);
    public abstract void Apply(float time, long frame, float weight);
}

internal sealed class ValueBinding<T>(AnimationTrack<T> track, object target, string member, Func<T> get, Action<T> set) : AnimationBinding
{
    private AnimationBlendTarget<T>? _blend;

    public override void Attach(AnimationBlendRegistry registry) =>
        _blend = registry.Acquire(target, member, get, set, track.IsContinuous);

    public override void Detach(AnimationBlendRegistry registry)
    {
        if (_blend is null)
            return;
        registry.Release(target, member, _blend);
        _blend = null;
    }

    public override void Apply(float time, long frame, float weight) =>
        _blend!.Contribute(track.Sample(time), weight, frame);
}

/// <summary>Writes a sprite track to a <see cref="Sprite"/> member. The sprites are resolved once when the binding is created.</summary>
internal sealed class SpriteBinding(AnimationTrack<AssetReference> track, Sprite[] sprites, object target, string member,
    Func<Sprite> get, Action<Sprite> set) : AnimationBinding
{
    private AnimationBlendTarget<Sprite>? _blend;

    public override void Attach(AnimationBlendRegistry registry) =>
        _blend = registry.Acquire(target, member, get, set, continuous: false);

    public override void Detach(AnimationBlendRegistry registry)
    {
        if (_blend is null)
            return;
        registry.Release(target, member, _blend);
        _blend = null;
    }

    public override void Apply(float time, long frame, float weight) =>
        _blend!.Contribute(sprites[track.Find(time)], weight, frame);
}
