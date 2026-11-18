using Xunit;

namespace Else.Tests;

public sealed class TimingTests
{
    [Fact]
    public void FirstFrameIsZeroAndSpikesHaveBoundedSteps()
    {
        var clock = new ManualClock();
        var time = new RuntimeTime(new() { FixedDeltaTime = .125f, MaxFixedSteps = 2 }, clock);
        clock.Tick = 8000;
        time.NextFrame();
        Assert.Equal(0, time.Frame.DeltaSeconds);
        clock.Tick += 1000;
        time.NextFrame();
        Assert.Equal(1, time.Frame.DeltaSeconds);
        Assert.True(time.TakeStep());
        Assert.True(time.TakeStep());
        Assert.False(time.TakeStep());
        clock.Tick += 125;
        time.NextFrame();
        Assert.True(time.TakeStep());
        Assert.False(time.TakeStep());
    }

    [Fact]
    public void ScaleChangesSimulationTimeAndZeroPauses()
    {
        var clock = new ManualClock();
        var time = new RuntimeTime(new(), clock);
        using var scope = time.Enter();
        time.NextFrame();
        Time.TimeScale = .5f;
        clock.Tick = 1000;
        time.NextFrame();
        Assert.Equal(.5f, Time.DeltaTime);
        Assert.Equal(1, Time.UnscaledElapsed);
        Assert.Equal(.5, Time.Elapsed);
        Time.TimeScale = 0;
        clock.Tick = 2000;
        time.NextFrame();
        Assert.Equal(0, Time.DeltaTime);
        Assert.Equal(.5, Time.Elapsed);
        Assert.Equal(2, Time.UnscaledElapsed);
        Assert.Equal(3, Time.FrameCount);
        Assert.False(time.TakeStep());
    }

    private sealed class ManualClock : TimeProvider
    {
        public long Tick { get; set; }
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Tick;
    }
}
