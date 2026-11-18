using System.Numerics;

namespace Else;

public sealed class InputContext
{
    [ThreadStatic] internal static InputContext? CurrentOrNull;
    private readonly Thread _owner = Thread.CurrentThread;
    private readonly Dictionary<Guid, ActionMap> _projectMaps = [];
    private readonly Dictionary<Guid, object> _projectActions = [];
    private AssetId _projectAsset;

    public static InputContext Current => CurrentOrNull ??
        throw new InvalidOperationException("Project input requires an active application on the calling thread.");

    public void Load(InputAsset asset, AssetId id)
    {
        ArgumentNullException.ThrowIfNull(asset);
        CheckOwner();
        if (id.IsEmpty || !asset.Id.IsEmpty && asset.Id != id || !_projectAsset.IsEmpty)
            throw new InvalidOperationException("A context accepts one matching, nonempty project input asset.");
        foreach (var definition in asset.Maps)
            if (_maps.ContainsKey(definition.Name))
                throw new InvalidOperationException($"An input map named '{definition.Name}' already exists.");
        foreach (var definition in asset.Maps)
        {
            var map = CreateMap(definition.Name);
            map.Enabled = definition.Enabled;
            _projectMaps.Add(definition.Id, map);
            foreach (var action in definition.Actions)
            {
                var bindings = action.Bindings.Select(binding => binding.Compiled).ToArray();
                object handle = action.Kind switch
                {
                    "button" => map.AddButton(action.Name, bindings),
                    "scalar" => map.AddAxis(action.Name, bindings),
                    _ => map.AddVector2(action.Name, bindings)
                };
                _projectActions.Add(action.Id, handle);
            }
        }
        _projectAsset = id;
    }

    public InputAction<T> GetAction<T>(AssetId asset, Guid action)
    {
        CheckAsset(asset);
        return _projectActions.TryGetValue(action, out var value) && value is InputAction<T> typed ? typed :
            throw new InvalidOperationException($"Input action '{action}' is missing or has an incompatible value type. Rebuild the project's input API.");
    }

    public ActionMap GetMap(AssetId asset, Guid map)
    {
        CheckAsset(asset);
        return _projectMaps.TryGetValue(map, out var value) ? value :
            throw new InvalidOperationException($"Input map '{map}' is missing. Rebuild the project's input API.");
    }

    private void CheckOwner()
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        if (_owner != Thread.CurrentThread)
            throw new InvalidOperationException("Input belongs to another thread.");
    }

    private void CheckAsset(AssetId id)
    {
        CheckOwner();
        if (id.IsEmpty || id != _projectAsset)
            throw new InvalidOperationException($"Input asset '{id}' is not active in this context.");
    }

    private readonly Dictionary<string, ActionMap> _maps = new(StringComparer.Ordinal);
    private readonly InputSnapshot _snapshot = new();
    internal bool InFixedStep { get; private set; }
    internal bool IsClosed { get; private set; }

    public ActionMap CreateMap(string name)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var map = new ActionMap(this);
        _maps.Add(name, map);
        return map;
    }

    internal void Sample(IPhysicalInput device)
    {
        _snapshot.Begin(device);
        try
        {
            foreach (var map in _maps.Values)
                map.Sample(_snapshot);
        }
        finally { _snapshot.End(); }
    }

    internal void BeginFixed()
    {
        InFixedStep = true;
        foreach (var map in _maps.Values)
            map.BeginFixed();
    }

    internal void EndFixed() => InFixedStep = false;

    internal void Close()
    {
        IsClosed = true;
        InFixedStep = false;
        foreach (var map in _maps.Values)
            map.Reset();
        _maps.Clear();
        _projectMaps.Clear();
        _projectActions.Clear();
    }
}

public sealed class ActionMap
{
    private readonly InputContext _owner;
    private readonly Dictionary<string, ActionState> _actions = new(StringComparer.Ordinal);
    private bool _enabled = true;
    private bool _seed;

    internal ActionMap(InputContext owner) => _owner = owner;

    /// <summary>Controls whether this map samples its bindings.</summary>
    /// <remarks>Disabling clears values and edges. Enabling seeds held state at the next sample.</remarks>
    public bool Enabled
    {
        get => !_owner.IsClosed && _enabled;
        set
        {
            ObjectDisposedException.ThrowIf(_owner.IsClosed, this);
            if (_enabled == value)
                return;
            _enabled = value;
            _seed = value;
            Reset();
        }
    }

    public InputAction<bool> AddButton(string name, params InputBinding[] bindings) =>
        new(Add(name, false, bindings), static value => value.X != 0);

    public InputAction<float> AddAxis(string name, params InputBinding[] bindings) =>
        new(Add(name, false, bindings), static value => value.X);

    public InputAction<Vector2> AddVector2(string name, params InputBinding[] bindings) =>
        new(Add(name, true, bindings), static value => value);

    private ActionState Add(string name, bool vector, InputBinding[] bindings)
    {
        ObjectDisposedException.ThrowIf(_owner.IsClosed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(bindings);
        if (bindings.Length == 0)
            throw new ArgumentException("At least one binding is required.", nameof(bindings));
        foreach (var binding in bindings)
        {
            ArgumentNullException.ThrowIfNull(binding);
            if (binding.IsVector != vector)
                throw new ArgumentException("The binding must match the action dimensions.", nameof(bindings));
        }
        var action = new ActionState(_owner, (InputBinding[])bindings.Clone());
        _actions.Add(name, action);
        return action;
    }

    internal void Sample(InputSnapshot input)
    {
        if (!Enabled)
            return;
        foreach (var action in _actions.Values)
            action.Sample(input, _seed);
        _seed = false;
    }

    internal void BeginFixed()
    {
        foreach (var action in _actions.Values)
            action.BeginFixed();
    }

    internal void Reset()
    {
        foreach (var action in _actions.Values)
            action.Reset();
    }
}
