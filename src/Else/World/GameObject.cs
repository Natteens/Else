namespace Else;

public sealed class GameObject
{
    private readonly List<Component> _components = [];
    private readonly Transform _transform;
    private bool _active = true;

    internal GameObject(World world, string name, Guid persistentId, bool active)
    {
        World = world;
        Name = name;
        PersistentId = persistentId;
        _active = active;
        EffectiveActive = active;
        _transform = new(this);
    }

    public World World { get; }
    /// <summary>Gets this instance's process-lifetime runtime identity.</summary>
    public ObjectId Id { get; } = ObjectId.Allocate();
    public Guid PersistentId { get; }
    internal PrefabOrigin? PrefabOrigin { get; set; }
    public string Name { get; }
    internal bool EffectiveActive { get; set; }

    public bool ActiveInHierarchy
    {
        get
        {
            World.CheckThread();
            return EffectiveActive && World.TryGetGameObject(Id, out _);
        }
    }

    internal IReadOnlyList<Component> Components => _components;
    internal Transform Hierarchy => _transform;
    public bool IsDestroyed { get; private set; }

    public Transform Transform
    {
        get { CheckAlive(); return _transform; }
    }

    public bool Active
    {
        get { CheckAlive(); return _active; }
        set
        {
            CheckAlive();
            World.Change(() =>
            {
                if (IsDestroyed || _active == value)
                    return;
                _active = value;
                World.RefreshActivation(this);
            });
        }
    }

    public T AddComponent<T>() where T : Component, new() => AddComponent(new T());

    public T AddComponent<T>(T component) where T : Component
    {
        CheckAlive();
        ArgumentNullException.ThrowIfNull(component);
        World.CheckMutable();
        component.Bind(this, World.Lifecycle);
        World.Change(() =>
        {
            if (IsDestroyed)
            {
                component.CancelBinding();
                return;
            }
            TrackComponent(component);
            component.Attach();
        }, component.CancelBinding);
        return component;
    }

    /// <summary>Returns the first attached component assignable to T.</summary>
    public T? GetComponent<T>() where T : Component
    {
        CheckAlive();
        foreach (var component in _components)
            if (component is T match)
                return match;
        return null;
    }

    public void RemoveComponent(Component component)
    {
        CheckAlive();
        ArgumentNullException.ThrowIfNull(component);
        if (!ReferenceEquals(component.GameObject, this))
            throw new ArgumentException("The component belongs to another object.", nameof(component));
        World.Change(() =>
        {
            var index = _components.FindIndex(item => ReferenceEquals(item, component));
            if (index < 0)
                return;
            _components.RemoveAt(index);
            World.Untrack(component);
            component.Detach();
        });
    }

    /// <summary>Destroys the object and its components at the next world commit.</summary>
    /// <remarks>Outside a world callback, the commit happens immediately.</remarks>
    public void Destroy()
    {
        World.CheckThread();
        if (!IsDestroyed)
            World.Change(() => World.Remove(this));
    }

    internal void StageComponent(Component component, Guid id, bool enabled)
    {
        component.Enabled = enabled;
        component.Bind(this, World.Lifecycle);
        component.PersistentId = id;
        TrackComponent(component);
    }

    private void TrackComponent(Component component)
    {
        World.Track(component);
        _components.Add(component);
    }

    internal void Tick(World.Phase phase)
    {
        foreach (var component in _components)
            component.Tick(phase);
    }

    internal void CheckAlive()
    {
        World.CheckThread();
        ObjectDisposedException.ThrowIf(IsDestroyed, this);
    }

    internal void DestroyCore()
    {
        var errors = new CleanupErrors();
        foreach (var component in _components)
            errors.Run(component.Detach);
        _components.Clear();
        _transform.DetachHierarchy();
        IsDestroyed = true;
        errors.Throw();
    }
}
