using System.Runtime.ExceptionServices;

namespace Else;

internal struct CleanupErrors
{
    private Exception? _first;
    private List<Exception>? _multiple;

    public void Add(Exception error)
    {
        if (_first is null)
            _first = error;
        else
            (_multiple ??= [_first]).Add(error);
    }

    public void Run(Action? cleanup)
    {
        try { cleanup?.Invoke(); }
        catch (Exception error) { Add(error); }
    }

    public readonly void Throw()
    {
        if (_multiple is not null)
            throw new AggregateException(_multiple);
        if (_first is not null)
            ExceptionDispatchInfo.Throw(_first);
    }
}
