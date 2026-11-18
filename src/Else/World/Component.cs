namespace Else;

/// <summary>Base type for gameplay behavior attached to a game object.</summary>
/// <remarks>Declare optional lifecycle methods as synchronous, parameterless instance methods returning void.</remarks>
public abstract class Component
{
    private GameObject? _owner;
    private bool _attached;
    private bool _enabled = true;
    private bool _active;
    private bool _started;
    private LifecycleCache.Callbacks _callbacks;

    /// <summary>Gets this instance's process-lifetime runtime identity.</summary>
    public ObjectId Id { get; } = ObjectId.Allocate();

    public Guid PersistentId { get; internal set; } = Guid.NewGuid();

    internal bool IsEffectivelyActive => _active;

    internal bool HasOwner => _owner is not null;

    public GameObject GameObject => _owner ??
        throw new InvalidOperationException("The component has no game object.");
    public Transform Transform => GameObject.Transform;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_owner is null)
            {
                _enabled = value;
                return;
            }

            _owner.World.Change(() =>
            {
                _enabled = value;
                SyncActivation();
            });
        }
    }

    internal void Bind(GameObject owner, LifecycleCache lifecycle)
    {
        if (_owner is not null)
            throw new InvalidOperationException("A component instance can only be added once.");
        _callbacks = lifecycle.Bind(this);
        _owner = owner;
    }

    internal void CancelBinding()
    {
        _owner = null;
        _callbacks = default;
    }

    internal void Attach()
    {
        _attached = true;
        _callbacks.Awake?.Invoke();
        SyncActivation();
    }

    internal void AttachFromScene()
    {
        try { Attach(); }
        catch (Exception error)
        {
            throw new InvalidOperationException(
                $"Scene '{GameObject.World.SceneId}', object '{GameObject.Name}' ({GameObject.PersistentId}), component '{GetType().FullName}' ({PersistentId}): scene activation failed.", error);
        }
    }

    internal void SyncActivation()
    {
        bool active = _attached && _enabled && GameObject.ActiveInHierarchy;
        if (active == _active)
            return;
        _active = active;
        if (active)
            _callbacks.Enable?.Invoke();
        else
            _callbacks.Disable?.Invoke();
    }

    internal void Tick(World.Phase phase)
    {
        if (!_active)
            return;
        if (!_started && phase != World.Phase.Render)
        {
            _started = true;
            _callbacks.Start?.Invoke();
        }
        switch (phase)
        {
            case World.Phase.Update: _callbacks.Update?.Invoke(); break;
            case World.Phase.FixedUpdate: _callbacks.FixedUpdate?.Invoke(); break;
            case World.Phase.Render when _started: _callbacks.Render?.Invoke(); break;
        }
    }

    internal void Detach()
    {
        if (!_attached)
        {
            _callbacks = default;
            if (this is IDisposable cleanup)
                cleanup.Dispose();
            return;
        }
        _attached = false;
        var errors = new CleanupErrors();
        errors.Run(SyncActivation);
        errors.Run(_callbacks.Destroy);
        _callbacks = default;
        errors.Throw();
    }
}
