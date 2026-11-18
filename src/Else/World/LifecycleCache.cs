using System.Reflection;

namespace Else;

internal sealed class LifecycleCache
{
    private static readonly string[] Names =
        ["Awake", "OnEnable", "Start", "Update", "FixedUpdate", "Render", "OnDisable", "OnDestroy"];
    private readonly Dictionary<Type, MethodInfo?[]> _methods = [];

    public Callbacks Bind(Component component)
    {
        var type = component.GetType();
        if (!_methods.TryGetValue(type, out var methods))
        {
            methods = Array.ConvertAll(Names, name => Find(type, name));
            _methods.Add(type, methods);
        }
        Action? BindAt(int index) => methods[index]?.CreateDelegate<Action>(component);
        return new(BindAt(0), BindAt(1), BindAt(2), BindAt(3), BindAt(4), BindAt(5), BindAt(6), BindAt(7));
    }

    public void Clear() => _methods.Clear();

    private static MethodInfo? Find(Type type, string name)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        for (var current = type; current != typeof(Component); current = current.BaseType!)
        {
            MethodInfo? match = null;
            foreach (var method in current.GetMethods(flags))
            {
                if (method.Name != name)
                    continue;
                if (match is not null || method.IsStatic || method.IsGenericMethod ||
                    method.ReturnType != typeof(void) || method.GetParameters().Length != 0 ||
                    method.IsDefined(typeof(System.Runtime.CompilerServices.AsyncStateMachineAttribute)))
                    throw new InvalidOperationException(
                        $"{current.FullName}.{name} must be a single synchronous instance method returning void with no parameters.");
                match = method;
            }
            if (match is not null)
                return match;
        }
        return null;
    }

    internal readonly record struct Callbacks(Action? Awake, Action? Enable, Action? Start,
        Action? Update, Action? FixedUpdate, Action? Render, Action? Disable, Action? Destroy);
}
