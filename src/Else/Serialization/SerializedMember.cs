using System.Reflection;
using System.Runtime.CompilerServices;

namespace Else;

/// <summary>A readable and writable member selected by Else's serialization conventions.</summary>
public sealed class SerializedMember
{
    private readonly MemberInfo _member;

    internal SerializedMember(MemberInfo member, Type valueType)
    {
        _member = member;
        ValueType = valueType;
        VisibleInInspector = !member.IsDefined(typeof(HideInInspectorAttribute));
        Aliases = Array.AsReadOnly(member.GetCustomAttributes<FormerlySerializedAsAttribute>()
            .Select(attribute => attribute.Name).Order(StringComparer.Ordinal).ToArray());
    }

    public string Name => _member.Name;
    public Type DeclaringType => _member.DeclaringType!;
    public Type ValueType { get; }
    public bool VisibleInInspector { get; }
    public IReadOnlyList<string> Aliases { get; }

    internal object? Read(object owner) => _member is FieldInfo field
        ? field.GetValue(owner) : ((PropertyInfo)_member).GetValue(owner);

    internal void Write(object owner, object? value)
    {
        if (_member is FieldInfo field)
            field.SetValue(owner, value);
        else
            ((PropertyInfo)_member).SetValue(owner, value);
    }
}

internal sealed class MemberSchema
{
    public List<SerializedMember> Members { get; } = [];
    public Dictionary<string, SerializedMember> Keys { get; } = new(StringComparer.Ordinal);

    public MemberSchema(Type type)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
            BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (var current = type; current != typeof(Component) && current != typeof(ValueType) && current != typeof(object);
             current = current.BaseType!)
        {
            foreach (var field in current.GetFields(flags))
            {
                if (field.IsInitOnly || field.IsLiteral || field.IsDefined(typeof(NonSerializedAttribute)) ||
                    field.IsDefined(typeof(CompilerGeneratedAttribute)))
                    continue;
                if (field.IsPublic || field.IsDefined(typeof(SerializeAttribute)))
                    Members.Add(new(field, field.FieldType));
            }
            foreach (var property in current.GetProperties(flags))
            {
                if (!property.IsDefined(typeof(SerializeAttribute)))
                    continue;
                if (property.GetMethod is not { IsStatic: false } || property.SetMethod is not { IsStatic: false } setter ||
                    property.GetIndexParameters().Length != 0 || property.PropertyType.IsByRef ||
                    setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)))
                    throw new InvalidOperationException($"{current.FullName}.{property.Name} must be a readable, writable instance property without an index or init-only setter.");
                Members.Add(new(property, property.PropertyType));
            }
        }

        Members.Sort((left, right) => StringComparer.Ordinal.Compare(left.Name, right.Name));
        foreach (var member in Members)
        {
            AddKey(member.Name, member);
            foreach (var alias in member.Aliases)
                AddKey(alias, member);
        }

        void AddKey(string key, SerializedMember member)
        {
            if (string.IsNullOrWhiteSpace(key) || !Keys.TryAdd(key, member))
                throw new InvalidOperationException($"{type.FullName}.{member.Name} has a blank or conflicting serialized key '{key}'.");
        }
    }
}
