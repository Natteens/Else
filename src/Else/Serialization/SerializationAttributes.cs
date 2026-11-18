namespace Else;

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
public sealed class SerializeAttribute : Attribute;

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
public sealed class HideInInspectorAttribute : Attribute;

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property, Inherited = false, AllowMultiple = true)]
public sealed class FormerlySerializedAsAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}

/// <summary>Opts a struct into by-value serialization using the normal member rules.</summary>
[AttributeUsage(AttributeTargets.Struct)]
public sealed class SerializableValueAttribute : Attribute;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ComponentTypeAttribute(string id, params string[] aliases) : Attribute
{
    public string Id { get; } = id;
    public string[] Aliases { get; } = aliases;
}

/// <summary>Suggests an editor icon by semantic name.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ComponentIconAttribute(string key) : Attribute
{
    public string Key { get; } = key;
}
