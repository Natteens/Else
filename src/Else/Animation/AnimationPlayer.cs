using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using System.Threading;

namespace Else;

/// <summary>The playback state of an <see cref="AnimationPlayer"/>.</summary>
public enum AnimationPlaybackState
{
    /// <summary>Not playing. The player holds no pose and its members have their base values.</summary>
    Stopped,
    /// <summary>Advancing with the scaled or unscaled frame time.</summary>
    Playing,
    /// <summary>Holding the pose at the current time.</summary>
    Paused,
    /// <summary>A one-shot clip reached its end. The final pose is held.</summary>
    Completed,
}

/// <summary>Plays an <see cref="AnimationClip"/> on its object and on the child objects named by its tracks.</summary>
/// <remarks>
/// <para><b>Timing.</b> <see cref="Update"/> advances the player by <c>Time.DeltaTime</c>, or by <c>Time.UnscaledDeltaTime</c>
/// when <see cref="UseUnscaledTime"/> is set, multiplied by <see cref="Speed"/>. Playback is evaluated only in variable
/// updates. Speed must be nonnegative; reverse playback is not supported.</para>
/// <para><b>Events.</b> An event fires when the playhead passes its time. Events at time zero fire when playback starts from the
/// beginning, after <see cref="Play"/> on a stopped or completed player and when a loop wraps to zero. Events at the clip end fire
/// before the loop wraps or the clip completes. <see cref="Seek"/> and <see cref="Sample"/> never fire events, and an event at the
/// seek position does not fire when playback resumes. A large time step fires every event it crosses, in time order.</para>
/// <para><b>Completion.</b> A one-shot clip raises <see cref="Completed"/> once, after its events, and holds its final pose. A looping clip
/// raises <see cref="Looped"/> at each wrap.</para>
/// <para><b>Blending.</b> Several players may target the same member. Continuous values are mixed in update order, weighted by
/// <see cref="Weight"/>. Discrete values (booleans and sprites) take the last positive-weight contribution. When the last player that
/// targets a member stops, the member returns to the value it had before any player touched it.</para>
/// <para><b>Event handlers.</b> A handler may call playback methods. Remaining events of the current step are then skipped.</para>
/// </remarks>
public sealed class AnimationPlayer : Component
{
    private static long _manualFrames = long.MinValue;

    [Serialize] private AnimationClip? _clip;
    [Serialize] private float _speed = 1;
    [Serialize] private float _weight = 1;
    [Serialize] private bool _loop = true;
    [Serialize] private bool _playOnAwake;
    [Serialize] private bool _unscaledTime;

    private readonly List<AnimationBinding> _bindings = [];
    private bool _bound;
    private AnimationPlaybackState _state;
    private float _time;
    private bool _pending = true;
    private int _version;

    /// <summary>Raised for each event the playhead passes. The argument is the event's clip time.</summary>
    public event Action<AnimationEvent>? EventRaised;

    /// <summary>Raised when a looping clip wraps to its start.</summary>
    public event Action? Looped;

    /// <summary>Raised once when a one-shot clip reaches its end.</summary>
    public event Action? Completed;

    /// <summary>The clip to play. Assigning a clip stops playback and rewinds to zero.</summary>
    public AnimationClip? Clip
    {
        get => _clip;
        set
        {
            if (ReferenceEquals(value, _clip))
                return;
            Unbind();
            _clip = value;
            Rewind();
        }
    }

    /// <summary>Playback rate multiplier. Must be finite and nonnegative. Zero holds the current pose.</summary>
    public float Speed
    {
        get => _speed;
        set
        {
            if (!float.IsFinite(value) || value < 0)
                throw new ArgumentOutOfRangeException(nameof(value), "Speed must be finite and nonnegative. Reverse playback is not supported.");
            _speed = value;
        }
    }

    /// <summary>Contribution weight in [0, 1] when other players target the same members.</summary>
    public float Weight
    {
        get => _weight;
        set
        {
            if (!float.IsFinite(value) || value < 0 || value > 1)
                throw new ArgumentOutOfRangeException(nameof(value), "Weight must be in [0, 1].");
            _weight = value;
        }
    }

    /// <summary>Whether a looping clip wraps. A one-shot clip completes at its end.</summary>
    public bool Loop
    {
        get => _loop;
        set => _loop = value;
    }

    /// <summary>Whether the player starts playing when its object awakes.</summary>
    public bool PlayOnAwake
    {
        get => _playOnAwake;
        set => _playOnAwake = value;
    }

    /// <summary>Whether playback uses <c>Time.UnscaledDeltaTime</c> instead of <c>Time.DeltaTime</c>.</summary>
    public bool UseUnscaledTime
    {
        get => _unscaledTime;
        set => _unscaledTime = value;
    }

    /// <summary>The current playback state.</summary>
    public AnimationPlaybackState State => _state;

    /// <summary>The current position in seconds from the clip start.</summary>
    public float PlaybackTime => _time;

    /// <summary>The length of the assigned clip in seconds, or zero when no clip is assigned.</summary>
    public float Duration => _clip?.Duration ?? 0;

    /// <summary>Whether playback is advancing.</summary>
    public bool IsPlaying => _state == AnimationPlaybackState.Playing;

    /// <summary>Starts playback. A paused player resumes, and a completed player restarts from zero.</summary>
    /// <exception cref="InvalidOperationException">No clip is assigned.</exception>
    public void Play()
    {
        if (_clip is null)
            throw new InvalidOperationException("Assign a clip before playing an animation.");
        if (_state == AnimationPlaybackState.Playing)
            return;
        if (_state == AnimationPlaybackState.Completed)
        {
            _time = 0;
            _pending = true;
        }
        _state = AnimationPlaybackState.Playing;
        _version++;
        EnsureBound();
    }

    /// <summary>Starts the assigned clip from zero, even when it is already playing.</summary>
    /// <exception cref="InvalidOperationException">No clip is assigned.</exception>
    public void Restart()
    {
        if (_clip is null)
            throw new InvalidOperationException("Assign a clip before restarting an animation.");
        _time = 0;
        _pending = true;
        _state = AnimationPlaybackState.Playing;
        _version++;
        EnsureBound();
    }

    /// <summary>Assigns a clip and plays it. Calling it with the clip that is already assigned resumes or continues playback without a rewind.</summary>
    /// <param name="clip">The clip to play.</param>
    public void Play(AnimationClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (!ReferenceEquals(clip, _clip))
            Clip = clip;
        Play();
    }

    /// <summary>Holds the current pose. Does nothing unless the player is playing.</summary>
    public void Pause()
    {
        if (_state != AnimationPlaybackState.Playing)
            return;
        _state = AnimationPlaybackState.Paused;
        _version++;
    }

    /// <summary>Resumes a paused player. Does nothing in other states.</summary>
    public void Resume()
    {
        if (_state != AnimationPlaybackState.Paused)
            return;
        _state = AnimationPlaybackState.Playing;
        _version++;
    }

    /// <summary>Stops playback, rewinds to zero and restores the members this player targets, unless another player still targets them.</summary>
    public void Stop() => Rewind();

    /// <summary>Moves to a time in seconds and applies the pose there. The time is clamped to the clip. Playback continues from it.</summary>
    /// <remarks>A stopped player only records the time, so playback begins there when it starts. Seeking fires no events.</remarks>
    /// <exception cref="InvalidOperationException">No clip is assigned.</exception>
    public void Seek(float seconds)
    {
        if (_clip is null)
            throw new InvalidOperationException("Assign a clip before seeking an animation.");
        if (!float.IsFinite(seconds))
            throw new ArgumentOutOfRangeException(nameof(seconds), "Seek time must be finite.");
        float time = Math.Clamp(seconds, 0, _clip.Duration);
        _time = time;
        _pending = false;
        _version++;
        if (_state == AnimationPlaybackState.Stopped)
            return;
        if (_state == AnimationPlaybackState.Completed && time < _clip.Duration)
            _state = AnimationPlaybackState.Paused;
        EnsureBound();
        ApplyPose(time, Interlocked.Decrement(ref _manualFrames));
    }

    /// <summary>Evaluates the clip at a time and holds that pose. Equivalent to <see cref="Seek"/> that also pauses a stopped player.</summary>
    public void Sample(float seconds)
    {
        if (_clip is null)
            throw new InvalidOperationException("Assign a clip before sampling an animation.");
        if (_state == AnimationPlaybackState.Stopped)
            _state = AnimationPlaybackState.Paused;
        Seek(seconds);
    }

    private void Update() => Advance(_unscaledTime ? Time.UnscaledDeltaTime : Time.DeltaTime, Time.FrameCount);

    private void Awake()
    {
        if (_playOnAwake && _clip is not null)
            Play();
    }

    private void OnEnable()
    {
        if (_state != AnimationPlaybackState.Stopped)
            EnsureBound();
    }

    private void OnDisable() => Unbind();

    /// <summary>Advances playback by <paramref name="seconds"/> of frame time and applies the pose for <paramref name="frame"/>.</summary>
    internal void Advance(float seconds, long frame)
    {
        if (_clip is null || _state == AnimationPlaybackState.Stopped)
            return;
        if (_state != AnimationPlaybackState.Playing)
        {
            ApplyPose(_time, frame);
            return;
        }
        EnsureBound();

        double duration = _clip.Duration;
        double start = _time;
        bool startInclusive = _pending;
        double end = start + (double)seconds * _speed;

        if (end < duration)
        {
            _time = (float)end;
            _pending = false;
            ApplyPose(_time, frame);
            Deliver(start, startInclusive, end, true, _version);
            return;
        }

        if (!_loop)
        {
            _state = AnimationPlaybackState.Completed;
            _time = (float)duration;
            _pending = false;
            int version = ++_version;
            ApplyPose(_time, frame);
            if (Deliver(start, startInclusive, duration, true, version) && version == _version)
                Completed?.Invoke();
            return;
        }

        int wraps = (int)Math.Floor(end / duration);
        double remainder = Math.Clamp(end - wraps * duration, 0, Math.BitDecrement(duration));
        _time = (float)remainder;
        _pending = false;
        int current = ++_version;
        ApplyPose(_time, frame);
        double from = start;
        bool fromInclusive = startInclusive;
        for (int wrap = 0; wrap < wraps; wrap++)
        {
            if (!Deliver(from, fromInclusive, duration, true, current))
                return;
            Looped?.Invoke();
            if (current != _version)
                return;
            from = 0;
            fromInclusive = true;
        }
        Deliver(from, fromInclusive, remainder, true, current);
    }

    private bool Deliver(double from, bool fromInclusive, double to, bool toInclusive, int version)
    {
        var handler = EventRaised;
        var events = _clip!.EventArray;
        if (handler is null || events.Length == 0)
            return true;
        foreach (var item in events)
        {
            if (item.Time < from || (item.Time == from && !fromInclusive))
                continue;
            if (item.Time > to || (item.Time == to && !toInclusive))
                break;
            handler(item);
            if (version != _version)
                return false;
        }
        return true;
    }

    private void Rewind()
    {
        Unbind();
        _state = AnimationPlaybackState.Stopped;
        _time = 0;
        _pending = true;
        _version++;
    }

    private void ApplyPose(float time, long frame)
    {
        float weight = _weight;
        foreach (var binding in _bindings)
            binding.Apply(time, frame, weight);
    }

    private void EnsureBound()
    {
        if (!_bound && HasOwner)
            Bind();
    }

    private void Bind()
    {
        if (_bound || _clip is null)
            return;
        var registry = GameObject.World.AnimationBlending;
        try
        {
            foreach (var track in _clip.Tracks)
                _bindings.Add(CreateBinding(track));
            foreach (var binding in _bindings)
                binding.Attach(registry);
        }
        catch
        {
            DetachAll(registry);
            throw;
        }
        _bound = true;
    }

    private void Unbind()
    {
        if (!_bound)
        {
            _bindings.Clear();
            return;
        }
        DetachAll(GameObject.World.AnimationBlending);
        _bound = false;
    }

    private void DetachAll(AnimationBlendRegistry registry)
    {
        var errors = new CleanupErrors();
        foreach (var binding in _bindings)
            errors.Run(() => binding.Detach(registry));
        _bindings.Clear();
        errors.Throw();
    }

    private AnimationBinding CreateBinding(AnimationTrack track)
    {
        var (target, targetType) = ResolveTarget(track);
        var member = ResolveMember(track, targetType);
        var memberType = member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;

        if (track is AnimationTrack<AssetReference> sprites)
        {
            if (memberType != typeof(Sprite))
                throw Fail(track, $"sprite tracks write Sprite members, and '{track.Member}' is {memberType.Name}");
            var source = _clip!.Source ?? throw Fail(track, "sprite tracks need a clip loaded from a project asset");
            var frames = sprites.Keys.Select(key => source.LoadSprite(key.Value)).ToArray();
            var (get, set) = Accessors<Sprite>(track, target, member);
            return new SpriteBinding(sprites, frames, target, track.Member, get, set);
        }

        if (memberType != track.ValueType)
            throw Fail(track, $"the member type is {memberType.Name}, not {track.ValueType.Name}");
        return track switch
        {
            AnimationTrack<float> typed => Value(typed, target, member),
            AnimationTrack<Vector2> typed => Value(typed, target, member),
            AnimationTrack<Vector3> typed => Value(typed, target, member),
            AnimationTrack<Quaternion> typed => Value(typed, target, member),
            AnimationTrack<Color32> typed => Value(typed, target, member),
            AnimationTrack<bool> typed => Value(typed, target, member),
            AnimationTrack<Sprite> typed => Value(typed, target, member),
            _ => throw Fail(track, "the track type is not supported")
        };
    }

    private AnimationBinding Value<T>(AnimationTrack<T> track, object target, MemberInfo member)
    {
        var (get, set) = Accessors<T>(track, target, member);
        return new ValueBinding<T>(track, target, track.Member, get, set);
    }

    private (object Target, Type TargetType) ResolveTarget(AnimationTrack track)
    {
        var current = GameObject;
        if (track.Target.Length > 0)
        {
            foreach (var segment in track.Target.Split('/'))
            {
                GameObject? child = null;
                foreach (var candidate in current.Transform.Children)
                {
                    if (candidate.Owner.Name == segment)
                    {
                        child = candidate.Owner;
                        break;
                    }
                }
                current = child ?? throw Fail(track, $"child '{segment}' was not found under '{current.Name}'");
            }
        }
        if (track.ComponentType == "Transform")
            return (current.Transform, typeof(Transform));
        foreach (var component in current.Components)
            if (ComponentNamed(component.GetType(), track.ComponentType))
                return (component, component.GetType());
        string attached = current.Components.Count == 0
            ? "none"
            : string.Join(", ", current.Components.Select(component => component.GetType().FullName));
        throw Fail(track, $"component '{track.ComponentType}' is not attached to '{current.Name}'; attached components are: {attached}");
    }

    private MemberInfo ResolveMember(AnimationTrack track, Type type)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        string name = MemberName(type, track.Member);
        var property = type.GetProperty(name, flags);
        if (property is not null)
        {
            if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length != 0)
                throw Fail(track, $"'{type.Name}.{track.Member}' must be a readable and writable property");
            return property;
        }
        var field = type.GetField(name, flags);
        if (field is not null && !field.IsInitOnly)
            return field;
        throw Fail(track, $"'{type.Name}' has no public writable member '{track.Member}'");
    }

    /// <summary>Whether a component type answers to a track's component name: its CLR full name, its <see cref="ComponentTypeAttribute"/> id, or an alias.</summary>
    private static bool ComponentNamed(Type type, string name)
    {
        if (type.FullName == name)
            return true;
        var identity = type.GetCustomAttribute<ComponentTypeAttribute>();
        return identity is not null && (identity.Id == name || identity.Aliases.Contains(name));
    }

    /// <summary>The current member name for a track's member name, following <see cref="FormerlySerializedAsAttribute"/> aliases.</summary>
    private static string MemberName(Type type, string name)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        if (type.GetProperty(name, flags) is not null || type.GetField(name, flags) is not null)
            return name;
        foreach (var property in type.GetProperties(flags))
            if (property.GetCustomAttributes<FormerlySerializedAsAttribute>().Any(alias => alias.Name == name))
                return property.Name;
        foreach (var field in type.GetFields(flags))
            if (field.GetCustomAttributes<FormerlySerializedAsAttribute>().Any(alias => alias.Name == name))
                return field.Name;
        return name;
    }

    private (Func<T> Get, Action<T> Set) Accessors<T>(AnimationTrack track, object target, MemberInfo member)
    {
        var instance = Expression.Constant(target, target.GetType());
        Expression access = member is PropertyInfo property
            ? Expression.Property(instance, property)
            : Expression.Field(instance, (FieldInfo)member);
        var value = Expression.Parameter(typeof(T), "value");
        try
        {
            return (Expression.Lambda<Func<T>>(access).Compile(),
                Expression.Lambda<Action<T>>(Expression.Assign(access, value), value).Compile());
        }
        catch (ArgumentException error)
        {
            throw Fail(track, error.Message);
        }
    }

    private InvalidOperationException Fail(AnimationTrack track, string reason) =>
        new($"Animation '{_clip?.Name}' track '{track.ComponentType}.{track.Member}' on '{track.Target}' cannot bind on '{GameObject.Name}': {reason}.");
}
