namespace Else;

/// <summary>Time for the application running on the calling thread.</summary>
public static class Time
{
    [ThreadStatic] internal static RuntimeTime? Current;

    private static RuntimeTime Context => Current ??
        throw new InvalidOperationException("Time requires an active application on this thread.");

    /// <summary>Gets scaled frame seconds, or the fixed step duration during a fixed pass.</summary>
    public static float DeltaTime => Context.InFixedStep ? Context.FixedDelta : Context.Frame.DeltaSeconds;
    public static float UnscaledDeltaTime => Context.RealDelta;
    public static double Elapsed => Context.Frame.ElapsedSeconds;
    public static double UnscaledElapsed => Context.RealElapsed;
    public static long FrameCount => Context.Frame.FrameNumber;
    public static float FixedDeltaTime => Context.FixedDelta;

    /// <summary>Gets or sets the finite, nonnegative scale applied at the next frame sample.</summary>
    public static float TimeScale
    {
        get => Context.Scale;
        set => Context.Scale = value;
    }
}
