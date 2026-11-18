namespace Else;

internal sealed class RuntimeTime(ApplicationSettings settings, TimeProvider clock)
{
    private long _lastTimestamp;
    private double _accumulator;
    private int _stepsRemaining;
    private float _scale = 1;

    public FrameTime Frame { get; private set; }
    public float FixedDelta { get; } = settings.FixedDeltaTime;
    public float RealDelta { get; private set; }
    public double RealElapsed { get; private set; }
    public bool InFixedStep { get; set; }
    public float Scale
    {
        get => _scale;
        set
        {
            if (!float.IsFinite(value) || value < 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            _scale = value;
        }
    }

    public void NextFrame()
    {
        var now = clock.GetTimestamp();
        double duration = Frame.FrameNumber == 0 ? 0 : clock.GetElapsedTime(_lastTimestamp, now).TotalSeconds;
        _lastTimestamp = now;
        RealDelta = (float)duration;
        RealElapsed += duration;
        double scaled = duration * Scale;
        Frame = new((float)Math.Min(scaled, float.MaxValue), Frame.ElapsedSeconds + scaled, Frame.FrameNumber + 1);

        _accumulator += scaled;
        var available = Math.Floor(_accumulator / FixedDelta);
        _stepsRemaining = Scale == 0 ? 0 : (int)Math.Min(available, settings.MaxFixedSteps);
        if (Scale != 0 && available > settings.MaxFixedSteps)
            _accumulator = _accumulator % FixedDelta + (double)_stepsRemaining * FixedDelta;
    }

    public bool TakeStep()
    {
        if (_stepsRemaining == 0)
            return false;
        _stepsRemaining--;
        _accumulator = Math.Max(0, _accumulator - FixedDelta);
        return true;
    }

    public Scope Enter()
    {
        var scope = new Scope(Time.Current);
        Time.Current = this;
        return scope;
    }

    internal readonly struct Scope(RuntimeTime? previous) : IDisposable
    {
        public void Dispose() => Time.Current = previous;
    }
}
