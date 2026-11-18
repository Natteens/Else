namespace Else;

internal readonly struct ProjectInputContext(InputContext? previous) : IDisposable
{
    public void Dispose() => InputContext.CurrentOrNull = previous;

    public static ProjectInputContext Enter(InputContext context)
    {
        var scope = new ProjectInputContext(InputContext.CurrentOrNull);
        InputContext.CurrentOrNull = context;
        return scope;
    }
}
