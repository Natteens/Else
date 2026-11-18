namespace Else;

public sealed class ApplicationSettings
{
    public string Title { get; init; } = "Else";
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 720;

    /// <summary>Frame cap. Zero leaves the frame rate uncapped.</summary>
    public int TargetFPS { get; init; } = 60;

    public float FixedDeltaTime { get; init; } = 1f / 60;
    public int MaxFixedSteps { get; init; } = 8;

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Title);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Height);
        ArgumentOutOfRangeException.ThrowIfNegative(TargetFPS);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxFixedSteps);
        if (!float.IsFinite(FixedDeltaTime) || FixedDeltaTime <= 0)
            throw new ArgumentOutOfRangeException(nameof(FixedDeltaTime));
    }
}
