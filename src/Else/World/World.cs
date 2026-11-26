using System.Diagnostics.CodeAnalysis;

namespace Else;

/// <summary>A thread-affine owner of game objects and component callbacks.</summary>
public sealed class World : IDisposable
{
    private readonly Thread _owner = Thread.CurrentThread;
    private readonly List<GameObject> _objects = [];
    private readonly Dictionary<ObjectId, GameObject> _objectsById = [];
    private readonly Dictionary<ObjectId, Component> _componentsById = [];
    private readonly Queue<(Action Apply, Action? Cancel)> _pending = [];
    internal LifecycleCache Lifecycle { get; } = new();
    internal AnimationBlendRegistry AnimationBlending { get; } = new();
    private bool _dispatching;
    private bool _disposed;
    private bool _sceneOperation;

    private PhysicsSettings2D _physicsSettings = new();
    private PhysicsWorld2D? _physics;
    private PhysicsComponentBinding2D? _physicsComponents;
    private Action? _synchronizePhysics;
    private List<CharacterMotor2D>? _motors;

    /// <summary>Creates the world-owned simulation on first access.</summary>
    public PhysicsWorld2D Physics
    {
        get
        {
            CheckMutable();
            return _physics ??= new(_physicsSettings, automaticallyStepped: true, factory: null);
        }
    }

    /// <summary>Configures simulation defaults before the first use of physics.</summary>
    public void ConfigurePhysics(PhysicsSettings2D settings)
    {
        CheckMutable();
        ArgumentNullException.ThrowIfNull(settings);
        if (_physics is not null) throw new InvalidOperationException("Physics settings must be configured before initialization.");
        _physicsSettings = settings;
    }

    public World() => Objects = _objects.AsReadOnly();

    /// <summary>Live objects in execution order. Read on the world's owning thread.</summary>
    public IReadOnlyList<GameObject> Objects { get; }

    /// <summary>World-owned diagnostic drawing commands.</summary>
    public DebugDrawCommands Debug { get; } = new();

    public Guid? SceneId { get; private set; }

    /// <summary>Finds a live object owned by this world on the calling world thread.</summary>
    public bool TryGetGameObject(ObjectId id, [NotNullWhen(true)] out GameObject? gameObject)
    {
        CheckThread();
        return _objectsById.TryGetValue(id, out gameObject);
    }

    /// <summary>Finds a live attached component owned by this world on the calling world thread.</summary>
    public bool TryGetComponent(ObjectId id, [NotNullWhen(true)] out Component? component)
    {
        CheckThread();
        return _componentsById.TryGetValue(id, out component);
    }

    private void Track(GameObject obj)
    {
        _objectsById.Add(obj.Id, obj);
        _objects.Add(obj);
    }

    internal void Track(Component component)
    {
        _componentsById.Add(component.Id, component);
        if (component is CharacterMotor2D motor) (_motors ??= []).Add(motor);
        if (_physicsComponents is null && component is Collider2D or Rigidbody2D)
        {
            _physicsComponents = new(this);
            _synchronizePhysics = _physicsComponents.Synchronize;
        }
    }
    internal void Untrack(Component component)
    {
        _componentsById.Remove(component.Id);
        if (component is CharacterMotor2D motor) _motors?.Remove(motor);
    }

    public GameObject CreateGameObject(string name)
    {
        CheckMutable();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var obj = new GameObject(this, name, Guid.NewGuid(), active: true);
        Change(() => Track(obj), obj.DestroyCore);
        return obj;
    }

    internal void CheckThread()
    {
        if (_owner != Thread.CurrentThread)
            throw new InvalidOperationException("The world belongs to another thread.");
    }

    internal void CheckMutable()
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_sceneOperation)
            throw new InvalidOperationException("World mutations are unavailable while capturing or hydrating scene values.");
    }

    internal void Change(Action change, Action? cancel = null)
    {
        CheckMutable();
        _pending.Enqueue((change, cancel));
        if (!_dispatching)
            Dispatch(Phase.Commit);
    }

    internal T CaptureScene<T>(Func<Guid, T> capture)
    {
        CheckMutable();
        if (_dispatching)
            throw new InvalidOperationException("Capture requires an idle world.");
        _sceneOperation = true;
        try
        {
            var id = SceneId ?? Guid.NewGuid();
            var result = capture(id);
            SceneId = id;
            return result;
        }
        finally { _sceneOperation = false; }
    }

    internal GameObject StageObject(string name, Guid id, bool active)
    {
        var obj = new GameObject(this, name, id, active);
        Track(obj);
        return obj;
    }

    internal void HydrateScene(Guid sceneId, Action hydrate)
    {
        CheckMutable();
        if (_dispatching || _objects.Count != 0 || SceneId is not null)
            throw new InvalidOperationException("Scene loading requires an idle, empty world without a scene identity.");

        var errors = new CleanupErrors();
        try
        {
            _sceneOperation = true;
            try { hydrate(); }
            finally { _sceneOperation = false; }

            SceneId = sceneId;
            Change(() =>
            {
                var ordered = new List<GameObject>(_objects.Count);
                foreach (var root in _objects)
                    if (root.Hierarchy.Parent is null)
                        ordered.AddRange(Subtree(root));
                foreach (var obj in ordered)
                    obj.EffectiveActive = IsEffectivelyActive(obj);
                foreach (var obj in ordered)
                    foreach (var component in obj.Components)
                        component.AttachFromScene();
            });
            return;
        }
        catch (Exception error) { errors.Add(error); }

        errors.Run(Dispose);
        errors.Throw();
    }

    internal void HydratePrefab(Action hydrate, Action? configure = null)
    {
        CheckMutable();
        if (_dispatching) throw new InvalidOperationException("Prefab instantiation requires an idle world.");
        var existing = _objects.Select(obj => obj.Id).ToHashSet();
        try
        {
            _sceneOperation = true;
            try { hydrate(); }
            finally { _sceneOperation = false; }
            configure?.Invoke();
            var added = _objects.Where(obj => !existing.Contains(obj.Id)).ToArray();
            foreach (var obj in added) obj.EffectiveActive = IsEffectivelyActive(obj);
            foreach (var obj in added)
                foreach (var component in obj.Components) component.AttachFromScene();
        }
        catch
        {
            _sceneOperation = false;
            foreach (var root in _objects.Where(obj => !existing.Contains(obj.Id) &&
                         (obj.Hierarchy.Parent is null || existing.Contains(obj.Hierarchy.Parent.Owner.Id))).ToArray())
                Remove(root);
            throw;
        }
    }

    internal void Update() => Dispatch(Phase.Update);
    internal void FixedUpdate(float seconds = 1f / 60)
    {
        Dispatch(Phase.FixedUpdate);
        if (_motors is { } motors)
            foreach (var motor in motors)
                if (motor.IsEffectivelyActive) motor.ValidateLayout();
        if (_physics is null && _physicsComponents is null && _motors is not { Count: > 0 }) return;
        var physics = Physics;
        _physicsComponents?.Reconcile(physics);
        Dispatch(Phase.Physics, physicsSeconds: seconds);
        if (_motors is { } activeMotors)
            foreach (var motor in activeMotors)
                if (motor.IsEffectivelyActive)
                {
                    motor.ValidateLayout();
                    motor.Advance(physics, seconds);
                }
    }

    internal void DrawPhysicsDiagnostics()
    {
        _physics?.DrawDebug(Debug);
        if (_motors is { } motors)
            foreach (var motor in motors)
                if (motor.IsEffectivelyActive) motor.DrawDiagnostics(Debug);
    }
    internal void Render(SceneRenderer renderer, IGraphicsDevice device, System.Numerics.Vector2 viewport) =>
        Dispatch(Phase.Render, renderer, device, viewport);

    private void Dispatch(Phase phase, SceneRenderer? renderer = null, IGraphicsDevice? device = null, System.Numerics.Vector2 viewport = default, float physicsSeconds = 0)
    {
        CheckMutable();
        if (_dispatching)
            throw new InvalidOperationException("World dispatch cannot be nested.");

        _dispatching = true;
        try
        {
            if (renderer is not null) renderer.RenderCallbacks(this, device!, viewport);
            else if (phase == Phase.Physics) _physics!.Advance(physicsSeconds, _synchronizePhysics);
            else if (phase != Phase.Commit) Tick(phase);
            bool reconcilePhysics = phase == Phase.Physics && _pending.Count != 0;
            while (_pending.TryDequeue(out var change))
                change.Apply();
            if (reconcilePhysics) _physicsComponents?.Reconcile(_physics!);
        }
        catch
        {
            while (_pending.TryDequeue(out var change))
                change.Cancel?.Invoke();
            throw;
        }
        finally
        {
            _dispatching = false;
        }
    }

    internal void Tick(Phase phase)
    {
        foreach (var obj in _objects)
            obj.Tick(phase);
    }

    internal View2D? FindView(System.Numerics.Vector2 viewport)
    {
        foreach (var obj in _objects)
        {
            var components = obj.Components;
            for (int i = 0; i < components.Count; i++)
                if (components[i] is Camera2D camera && camera.IsEffectivelyActive)
                    return camera.CreateView(viewport);
        }
        return null;
    }

    private static List<GameObject> Subtree(GameObject root)
    {
        var ordered = new List<GameObject>();
        var pending = new Stack<GameObject>();
        pending.Push(root);
        while (pending.TryPop(out var obj))
        {
            ordered.Add(obj);
            var children = obj.Hierarchy.Children;
            for (int i = children.Count - 1; i >= 0; i--)
                pending.Push(children[i].Owner);
        }
        return ordered;
    }

    internal void RefreshActivation(GameObject root)
    {
        var changed = new List<GameObject>();
        foreach (var obj in Subtree(root))
        {
            bool effective = IsEffectivelyActive(obj);
            if (obj.EffectiveActive == effective)
                continue;
            obj.EffectiveActive = effective;
            changed.Add(obj);
        }

        var errors = new CleanupErrors();
        foreach (var obj in changed)
            foreach (var component in obj.Components)
                errors.Run(component.SyncActivation);
        errors.Throw();
    }

    private static bool IsEffectivelyActive(GameObject obj) =>
        obj.Active && (obj.Hierarchy.Parent?.Owner.EffectiveActive ?? true);

    internal void Remove(GameObject obj)
    {
        if (!_objectsById.ContainsKey(obj.Id))
            return;
        var ordered = Subtree(obj);
        foreach (var item in ordered)
        {
            _objectsById.Remove(item.Id);
            foreach (var component in item.Components)
                Untrack(component);
        }
        _objects.RemoveAll(item => !_objectsById.ContainsKey(item.Id));
        var errors = new CleanupErrors();
        DestroyReverse(ordered, ref errors);
        errors.Throw();
    }

    private static void DestroyReverse(List<GameObject> ordered, ref CleanupErrors errors)
    {
        for (int i = ordered.Count - 1; i >= 0; i--)
            errors.Run(ordered[i].DestroyCore);
    }

    public void Dispose()
    {
        CheckThread();
        if (_disposed)
            return;
        if (_dispatching || _sceneOperation)
            throw new InvalidOperationException("The world cannot be disposed during a callback or scene operation.");
        _disposed = true;
        _objectsById.Clear();
        _componentsById.Clear();
        _pending.Clear();
        var errors = new CleanupErrors();
        foreach (var obj in _objects)
            if (!obj.IsDestroyed && obj.Hierarchy.Parent is null)
                DestroyReverse(Subtree(obj), ref errors);
        _objects.Clear();
        Lifecycle.Clear();
        AnimationBlending.Clear();
        Debug.Close();
        _physicsComponents?.Clear();
        if (_physics is { } physics) errors.Run(physics.Close);
        _physicsComponents = null;
        _synchronizePhysics = null;
        _motors?.Clear();
        errors.Throw();
    }

    internal enum Phase { Commit, Update, FixedUpdate, Render, Physics }
}
