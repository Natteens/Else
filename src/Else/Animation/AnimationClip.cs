namespace Else;

/// <summary>Immutable animation data: typed tracks and events over a fixed duration.</summary>
/// <remarks>
/// Clips loaded through <see cref="AssetDatabase.LoadAnimation"/> are persistent assets with an <see cref="Id"/>.
/// A clip created in code has no identity and cannot be referenced from a scene.
/// </remarks>
public sealed class AnimationClip
{
    private readonly AnimationEvent[] _events;

    /// <summary>Creates a clip.</summary>
    /// <param name="name">A display name for diagnostics and the editor.</param>
    /// <param name="duration">Length in seconds. Must be finite and greater than zero.</param>
    /// <param name="tracks">Tracks. Two tracks cannot write the same member of the same target.</param>
    /// <param name="events">Events with finite times in [0, <paramref name="duration"/>]. Events at equal times keep their order.</param>
    /// <exception cref="ArgumentException">A track ends after the clip or two tracks conflict.</exception>
    public AnimationClip(string name, float duration, IEnumerable<AnimationTrack> tracks, IEnumerable<AnimationEvent>? events = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!float.IsFinite(duration) || duration <= 0)
            throw new ArgumentOutOfRangeException(nameof(duration), "Clip duration must be finite and greater than zero.");
        ArgumentNullException.ThrowIfNull(tracks);

        var trackArray = tracks.ToArray();
        var written = new HashSet<(string Target, string ComponentType, string Member)>();
        foreach (var track in trackArray)
        {
            ArgumentNullException.ThrowIfNull(track);
            if (track.LastKeyTime > duration)
                throw new ArgumentException($"Track '{track.ComponentType}.{track.Member}' ends at {track.LastKeyTime}s, after the clip duration of {duration}s.", nameof(tracks));
            if (!written.Add((track.Target, track.ComponentType, track.Member)))
                throw new ArgumentException($"Two tracks write '{track.ComponentType}.{track.Member}' on target '{track.Target}'.", nameof(tracks));
        }

        var eventArray = (events ?? []).ToArray();
        foreach (var item in eventArray)
        {
            if (string.IsNullOrWhiteSpace(item.Name) || !float.IsFinite(item.Time) || item.Time < 0 || item.Time > duration)
                throw new ArgumentException($"Event '{item.Name}' must have a name and a time within the clip duration.", nameof(events));
        }

        Name = name;
        Duration = duration;
        Tracks = Array.AsReadOnly(trackArray);
        _events = eventArray.OrderBy(item => item.Time).ToArray();
        Events = Array.AsReadOnly(_events);
    }

    /// <summary>The clip name.</summary>
    public string Name { get; }

    /// <summary>Length in seconds.</summary>
    public float Duration { get; }

    /// <summary>Tracks in authored order.</summary>
    public IReadOnlyList<AnimationTrack> Tracks { get; }

    /// <summary>Events sorted by time. Equal-time events keep their authored order.</summary>
    public IReadOnlyList<AnimationEvent> Events { get; }

    /// <summary>The persistent asset identity. Empty for clips created in code.</summary>
    public AssetId Id { get; internal set; }

    internal AssetDatabase? Source { get; set; }

    internal AnimationEvent[] EventArray => _events;

    /// <summary>Writes this clip to a JSON file in the current format.</summary>
    /// <param name="path">The destination path. An existing file is replaced.</param>
    public void Save(string path) => AnimationClipFile.Write(path, this);
}
