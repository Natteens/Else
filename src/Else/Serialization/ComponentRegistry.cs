using System.Reflection;

namespace Else;

/// <summary>Owns the registered constructors and metadata for a set of scene component types.</summary>
public sealed class ComponentRegistry
{
    internal AssetDatabase? Assets { get; }

    public ComponentRegistry() { }
    public ComponentRegistry(AssetDatabase assets) => Assets = assets ?? throw new ArgumentNullException(nameof(assets));

    private readonly Dictionary<string, ComponentMetadata> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, ComponentMetadata> _types = [];
    private readonly Dictionary<Type, MemberSchema> _valueSchemas = [];

    /// <summary>Registers a component using an explicit key, or its CLR full name by convention.</summary>
    public ComponentMetadata Register<T>(string? id = null, Func<T>? factory = null, params string[] aliases)
        where T : Component
    {
        return Register(typeof(T), id, factory is null ? null : () => factory(), aliases);
    }

    internal void RegisterGraphics()
    {
        Register<Camera2D>("Else.Camera2D");
        Register<SpriteRenderer>("Else.SpriteRenderer");
    }

    internal void RegisterAnimation() => Register<AnimationPlayer>("Else.AnimationPlayer");

    internal void RegisterPhysics()
    {
        Register<Rigidbody2D>("Else.Rigidbody2D");
        Register<CharacterMotor2D>("Else.CharacterMotor2D");
        Register<BoxCollider2D>("Else.BoxCollider2D");
        Register<CircleCollider2D>("Else.CircleCollider2D");
        Register<CapsuleCollider2D>("Else.CapsuleCollider2D");
        Register<PolygonCollider2D>("Else.PolygonCollider2D");
        Register<SegmentCollider2D>("Else.SegmentCollider2D");
    }

    public void Discover(params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        var added = new HashSet<Type>();
        try
        {
            foreach (var assembly in assemblies.Distinct())
            {
                ArgumentNullException.ThrowIfNull(assembly);
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException error)
                {
                    throw new InvalidOperationException($"Cannot discover gameplay types in {assembly.FullName}: " +
                        string.Join("; ", error.LoaderExceptions.Select(item => item?.Message)), error);
                }

                foreach (var type in types.OrderBy(type => type.FullName, StringComparer.Ordinal))
                {
                    if (!type.IsVisible || type.IsAbstract || type.IsGenericType ||
                        !type.IsSubclassOf(typeof(Component)) || _types.ContainsKey(type))
                        continue;
                    var identity = type.GetCustomAttribute<ComponentTypeAttribute>();
                    Register(type, identity?.Id, null, identity?.Aliases ?? []);
                    added.Add(type);
                }
            }
        }
        catch
        {
            foreach (var id in _ids.Where(pair => added.Contains(pair.Value.ClrType)).Select(pair => pair.Key).ToArray())
                _ids.Remove(id);
            foreach (var type in added)
                _types.Remove(type);
            throw;
        }
    }

    private ComponentMetadata Register(Type type, string? id, Func<Component>? factory, string[] aliases)
    {
        id ??= type.FullName!;
        if (type.IsAbstract || type.IsGenericType)
            throw new InvalidOperationException($"{type} is not a concrete non-generic component.");
        var constructor = type.GetConstructor(Type.EmptyTypes);
        if (factory is null && constructor is null)
            throw new InvalidOperationException($"{type} needs a public parameterless constructor or a registered factory.");

        ArgumentNullException.ThrowIfNull(aliases);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in aliases.Prepend(id))
            if (string.IsNullOrWhiteSpace(key) || !keys.Add(key) || _ids.ContainsKey(key))
                throw new InvalidOperationException($"Blank or duplicate component type key '{key}'.");
        if (_types.ContainsKey(type))
            throw new InvalidOperationException($"{type} is already registered.");

        var schema = new MemberSchema(type);
        foreach (var member in schema.Members)
            ValueCodec.CheckType(member.ValueType, this, $"{member.DeclaringType.FullName}.{member.Name}", []);
        var metadata = new ComponentMetadata(id, type, schema,
            factory ?? (() => (Component)constructor!.Invoke(null)));
        _types.Add(type, metadata);
        foreach (var key in keys)
            _ids.Add(key, metadata);
        return metadata;
    }

    internal IEnumerable<ComponentMetadata> Types => _types.Values;

    internal bool TryResolve(string id, out ComponentMetadata metadata) => _ids.TryGetValue(id, out metadata!);

    internal ComponentMetadata Get(Type type) => _types.TryGetValue(type, out var metadata) ? metadata :
        throw new InvalidOperationException($"Component type '{type.FullName}' is not registered.");

    internal MemberSchema ValueSchema(Type type)
    {
        if (!_valueSchemas.TryGetValue(type, out var schema))
            _valueSchemas.Add(type, schema = new MemberSchema(type));
        return schema;
    }
}

public sealed class ComponentMetadata
{
    private readonly Func<Component> _factory;

    internal ComponentMetadata(string id, Type type, MemberSchema schema, Func<Component> factory)
    {
        Id = id;
        ClrType = type;
        Schema = schema;
        Members = schema.Members.AsReadOnly();
        _factory = factory;
    }

    public string Id { get; }
    public Type ClrType { get; }
    public IReadOnlyList<SerializedMember> Members { get; }
    internal MemberSchema Schema { get; }

    internal Component Construct() => _factory();
}
