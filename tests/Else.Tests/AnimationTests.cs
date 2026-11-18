using System.Numerics;
using System.Runtime.CompilerServices;
using Xunit;

namespace Else.Tests;

public sealed class AnimationTests : IDisposable
{
    private const string TargetType = "Else.Tests.AnimationTests+Target";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("else-animation-");

    [Fact]
    public void TrackRejectsOutOfOrderInvalidTimesValuesAndUnsupportedTypes()
    {
        Assert.Throws<ArgumentException>(() => new AnimationTrack<float>("", TargetType, "Value", [new(1, 0f), new(.5f, 1f)]));
        Assert.Throws<ArgumentException>(() => new AnimationTrack<float>("", TargetType, "Value", [new(float.NaN, 0f)]));
        Assert.Throws<ArgumentException>(() => new AnimationTrack<float>("", TargetType, "Value", [new(-1, 0f)]));
        Assert.Throws<ArgumentException>(() => new AnimationTrack<float>("", TargetType, "Value", [new(0, float.NaN)]));
        Assert.Throws<ArgumentException>(() => new AnimationTrack<float>("", TargetType, "Value", []));
        Assert.Throws<ArgumentException>(() => new AnimationTrack<string>("", TargetType, "Name", [new(0, "x")]));
        Assert.Throws<ArgumentException>(() => new AnimationTrack<float>("a//b", TargetType, "Value", [new(0, 1f)]));
        Assert.Throws<ArgumentException>(() => new AnimationTrack<float>("../b", TargetType, "Value", [new(0, 1f)]));
    }

    [Fact]
    public void ContinuousTracksInterpolateAndClampAtTheirEnds()
    {
        var floats = new AnimationTrack<float>("", TargetType, "Value", [new(0, 0f), new(2, 10f)]);
        Assert.Equal(5f, floats.Sample(1));
        Assert.Equal(0f, floats.Sample(-1));
        Assert.Equal(10f, floats.Sample(9));

        var positions = new AnimationTrack<Vector3>("", TargetType, "Position", [new(0, Vector3.Zero), new(1, new(2, 4, 6))]);
        Assert.Equal(new Vector3(1, 2, 3), positions.Sample(.5f));

        var colors = new AnimationTrack<Color32>("", TargetType, "Tint", [new(0, new Color32(0, 0, 0, 255)), new(1, new Color32(255, 100, 0, 255))]);
        Assert.Equal(new Color32(128, 50, 0, 255), colors.Sample(.5f));

        var turns = new AnimationTrack<Quaternion>("", TargetType, "Rotation", [new(0, Quaternion.Identity), new(1, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2))]);
        var halfway = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4);
        Assert.True(MathF.Abs(Quaternion.Dot(turns.Sample(.5f), halfway)) > .9999f);
    }

    [Fact]
    public void DiscreteTracksHoldThePreviousKey()
    {
        var flags = new AnimationTrack<bool>("", TargetType, "Flag", [new(0, false), new(1, true), new(2, false)]);
        Assert.False(flags.Sample(.99f));
        Assert.True(flags.Sample(1));
        Assert.True(flags.Sample(1.5f));
        Assert.False(flags.Sample(2));
    }

    [Fact]
    public void ClipRejectsInvalidDurationTracksAndEvents()
    {
        var track = new AnimationTrack<float>("", TargetType, "Value", [new(0, 0f), new(2, 1f)]);
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnimationClip("Clip", 0, [track]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AnimationClip("Clip", float.NaN, [track]));
        Assert.Throws<ArgumentException>(() => new AnimationClip("Clip", 1, [track]));
        Assert.Throws<ArgumentException>(() => new AnimationClip("Clip", 2, [track, new AnimationTrack<float>("", TargetType, "Value", [new(0, 1f)])]));
        Assert.Throws<ArgumentException>(() => new AnimationClip("Clip", 2, [track], [new(3, "late")]));
        Assert.Throws<ArgumentException>(() => new AnimationClip("Clip", 2, [track], [new(1, " ")]));
    }

    [Fact]
    public void LoopingWrapsAndRaisesLooped()
    {
        var (_, _, player, _) = Setup(Ramp(1));
        player.Loop = true;
        int looped = 0;
        player.Looped += () => looped++;
        player.Play();

        player.Advance(.75f, 1);
        player.Advance(.5f, 2);

        Assert.Equal(AnimationPlaybackState.Playing, player.State);
        Assert.Equal(.25f, player.PlaybackTime, 4);
        Assert.Equal(1, looped);
    }

    [Fact]
    public void OneShotCompletesOnceAndHoldsItsFinalPose()
    {
        var (_, _, player, target) = Setup(Ramp(1));
        player.Loop = false;
        int completed = 0;
        player.Completed += () => completed++;
        player.Play();

        player.Advance(1.5f, 1);
        player.Advance(1f, 2);

        Assert.Equal(AnimationPlaybackState.Completed, player.State);
        Assert.Equal(1, player.PlaybackTime, 4);
        Assert.Equal(1f, target.Value, 4);
        Assert.Equal(1, completed);
    }

    [Fact]
    public void EventsFireOnceInOrderIncludingTimeZeroAndTheClipEnd()
    {
        var (_, _, player, _) = Setup(Events(1f, ("start", 0f), ("mid", .5f), ("end", 1f)));
        var fired = new List<string>();
        player.EventRaised += item => fired.Add(item.Name);
        player.Loop = false;
        player.Play();

        player.Advance(.25f, 1);
        Assert.Equal(["start"], fired);
        player.Advance(.25f, 2);
        Assert.Equal(["start", "mid"], fired);
        player.Advance(.6f, 3);
        Assert.Equal(["start", "mid", "end"], fired);
        Assert.Equal(AnimationPlaybackState.Completed, player.State);
    }

    [Fact]
    public void LargeStepsDeliverEveryCrossedEventInTimeOrder()
    {
        var (_, _, player, _) = Setup(Events(1f, ("start", 0f), ("mid", .5f), ("end", 1f)));
        var fired = new List<string>();
        player.EventRaised += item => fired.Add(item.Name);
        player.Loop = true;
        int looped = 0;
        player.Looped += () => looped++;
        player.Play();

        player.Advance(2.25f, 1);

        Assert.Equal(2, looped);
        Assert.Equal(3, fired.Count(name => name == "start"));
        Assert.Equal(2, fired.Count(name => name == "mid"));
        Assert.Equal(2, fired.Count(name => name == "end"));
        Assert.Equal(.25f, player.PlaybackTime, 4);
        Assert.Equal(["start", "mid", "end", "start", "mid", "end", "start"], fired);
    }

    [Fact]
    public void SeekingNeverFiresEventsAndDoesNotRepeatTheSeekPoint()
    {
        var (_, _, player, _) = Setup(Events(1f, ("start", 0f), ("mid", .5f), ("end", 1f)));
        var fired = new List<string>();
        player.EventRaised += item => fired.Add(item.Name);
        player.Loop = false;

        player.Seek(0);
        player.Play();
        player.Advance(.1f, 1);
        Assert.Empty(fired);

        player.Seek(.5f);
        player.Advance(.1f, 2);
        Assert.Empty(fired);

        player.Advance(.5f, 3);
        Assert.Equal(["end"], fired);
    }

    [Fact]
    public void AHandlerThatStopsThePlayerSkipsTheRemainingEventsOfThatStep()
    {
        var (_, _, player, _) = Setup(Events(1f, ("start", 0f), ("mid", .5f)));
        var fired = new List<string>();
        player.EventRaised += item =>
        {
            fired.Add(item.Name);
            player.Stop();
        };
        player.Play();

        player.Advance(1f, 1);

        Assert.Equal(["start"], fired);
        Assert.Equal(AnimationPlaybackState.Stopped, player.State);
    }

    [Fact]
    public void PauseHoldsTimeAndStopRewinds()
    {
        var (_, _, player, _) = Setup(Ramp(1));
        player.Play();
        player.Advance(.3f, 1);
        player.Pause();
        player.Advance(.5f, 2);
        Assert.Equal(.3f, player.PlaybackTime, 4);
        player.Resume();
        player.Advance(.2f, 3);
        Assert.Equal(.5f, player.PlaybackTime, 4);
        player.Stop();
        Assert.Equal(0, player.PlaybackTime);
        Assert.Equal(AnimationPlaybackState.Stopped, player.State);
    }

    [Fact]
    public void SpeedScalesTimeAndNegativeSpeedIsRejected()
    {
        var (_, _, player, _) = Setup(Ramp(1));
        player.Speed = 2;
        player.Loop = false;
        player.Play();
        player.Advance(.25f, 1);
        Assert.Equal(.5f, player.PlaybackTime, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => player.Speed = -1);
        Assert.Throws<ArgumentOutOfRangeException>(() => player.Weight = 1.5f);
    }

    [Fact]
    public void StoppingRestoresTheBaseValueAndDestroyingTheObjectDoesToo()
    {
        var (world, obj, player, target) = Setup(Constant(10));
        player.Play();
        player.Advance(.1f, 1);
        Assert.Equal(10f, target.Value);
        player.Stop();
        Assert.Equal(5f, target.Value);

        player.Play();
        player.Advance(.1f, 2);
        obj.Destroy();
        Assert.Equal(5f, target.Value);
        Assert.False(world.TryGetGameObject(obj.Id, out _));
    }

    [Fact]
    public void TwoPlayersMixAContinuousMemberByWeightInUpdateOrderAndRestoreTheBaseLast()
    {
        var (world, obj, first, target) = Setup(Constant(10));
        var second = obj.AddComponent(new AnimationPlayer { Clip = Constant(20) });
        first.Weight = 1;
        second.Weight = .5f;
        first.Play();
        second.Play();

        first.Advance(.1f, 1);
        second.Advance(.1f, 1);
        Assert.Equal(15f, target.Value, 4);

        first.Advance(.1f, 2);
        second.Advance(.1f, 2);
        Assert.Equal(15f, target.Value, 4);

        first.Stop();
        Assert.Equal(15f, target.Value, 4);
        second.Stop();
        Assert.Equal(5f, target.Value, 4);
        Assert.NotNull(world);
    }

    [Fact]
    public void DiscreteValuesTakeTheLastContributionInUpdateOrder()
    {
        var (_, obj, first, target) = Setup(Flag(true));
        var second = obj.AddComponent(new AnimationPlayer { Clip = Flag(false) });
        first.Play();
        second.Play();
        first.Advance(.1f, 1);
        second.Advance(.1f, 1);
        Assert.False(target.Flag);
    }

    [Fact]
    public void ATrackOnAChildObjectWritesThatChild()
    {
        var (_, obj, player, _) = Setup(Constant(10));
        var child = obj.World.CreateGameObject("Arm");
        child.Transform.Parent = obj.Transform;
        var armTarget = child.AddComponent(new Target());
        player.Clip = new AnimationClip("Arm", 1, [new AnimationTrack<float>("Arm", TargetType, "Value", [new(0, 3f), new(1, 3f)])]);
        player.Play();
        player.Advance(.1f, 1);
        Assert.Equal(3f, armTarget.Value);
    }

    [Fact]
    public void MissingTargetsFailWithTheTrackAndObjectNamed()
    {
        var (_, _, player, _) = Setup(new AnimationClip("Broken", 1,
            [new AnimationTrack<float>("Missing", TargetType, "Value", [new(0, 1f), new(1, 2f)])]));
        var error = Assert.Throws<InvalidOperationException>(() => player.Play());
        Assert.Contains("child 'Missing'", error.Message);
        Assert.Contains("Broken", error.Message);
    }

    [Fact]
    public void MembersMustExistAndMatchTheTrackType()
    {
        var (_, _, missing, _) = Setup(new AnimationClip("Missing", 1, [new AnimationTrack<float>("", TargetType, "Nothing", [new(0, 1f), new(1, 2f)])]));
        Assert.Throws<InvalidOperationException>(() => missing.Play());

        var (_, _, wrongType, _) = Setup(new AnimationClip("Wrong", 1, [new AnimationTrack<bool>("", TargetType, "Value", [new(0, true)])]));
        var error = Assert.Throws<InvalidOperationException>(() => wrongType.Play());
        Assert.Contains("not Boolean", error.Message);
    }

    [Fact]
    public void ClipRoundTripsThroughTheProjectAssetDatabaseAndIsCached()
    {
        var clip = new AnimationClip("Blink", 1,
            [
                new AnimationTrack<float>("", TargetType, "Value", [new(0, 0f), new(1, 1f)]),
                new AnimationTrack<Color32>("", TargetType, "Tint", [new(0, new Color32(1, 2, 3)), new(1, new Color32(4, 5, 6, 7))]),
            ],
            [new(0, "start"), new(.5f, "mid")]);
        clip.Save(Path.Combine(_directory.FullName, "Blink.anim"));

        var assets = new AssetDatabase(_directory.FullName);
        assets.Refresh();
        var id = assets.Entries.Single(entry => entry.Kind == AssetKind.Animation).Id;
        var loaded = assets.LoadAnimation(id);

        Assert.Equal(id, loaded.Id);
        Assert.Equal("Blink", loaded.Name);
        Assert.Equal(1f, loaded.Duration);
        Assert.Equal(2, loaded.Tracks.Count);
        Assert.Equal(new Color32(4, 5, 6, 7), ((AnimationTrack<Color32>)loaded.Tracks[1]).Sample(1));
        Assert.Equal(["start", "mid"], loaded.Events.Select(item => item.Name));
        Assert.Same(loaded, assets.LoadAnimation(id));
    }

    [Theory]
    [InlineData("""{"version":2,"name":"A","duration":1,"tracks":[]}""")]
    [InlineData("""{"version":1,"name":"A","duration":1,"tracks":[],"extra":true}""")]
    [InlineData("""{"version":1,"name":"A","duration":1,"tracks":[{"target":"","component":"Else.Tests.AnimationTests+Target","member":"Value","kind":"matrix","keys":[]}]}""")]
    [InlineData("""{"version":1,"name":"A","duration":1,"tracks":[{"target":"","component":"Else.Tests.AnimationTests+Target","member":"Value","kind":"float","keys":[{"time":1,"value":0},{"time":0.5,"value":1}]}]}""")]
    [InlineData("""{"version":1,"name":"A","duration":1,"tracks":[{"target":"","component":"Else.Tests.AnimationTests+Target","member":"Tint","kind":"color","keys":[{"time":0,"value":[300,0,0,255]}]}]}""")]
    [InlineData("""{"version":1,"name":"A","duration":1,"tracks":[{"target":"","component":"Else.Tests.AnimationTests+Target","member":"Value","kind":"sprite","keys":[{"time":0,"value":{"asset":"8f6b5d1e-6a2c-4a8d-9d3c-2b1f0e9a7c11","subAsset":"sprite"}}]}]}""")]
    [InlineData("""{"version":1,"name":"A","duration":1,"events":[{"time":0,"name":""}],"tracks":[]}""")]
    [InlineData("""{"version":1,"name":"A","duration":1,"tracks":[{"target":"","component":"X","member":"Value","kind":"float","keys":[{"time":0,"value":0,"extra":1}]}]}""")]
    public void InvalidClipFilesAreRejectedWithTheirPath(string json)
    {
        var root = Directory.CreateTempSubdirectory("else-animation-invalid-");
        try
        {
            var path = Path.Combine(root.FullName, "Bad.anim");
            File.WriteAllText(path, json);
            var assets = new AssetDatabase(root.FullName);
            assets.Refresh();
            var id = assets.Entries.Single(entry => entry.Kind == AssetKind.Animation).Id;
            var error = Assert.Throws<InvalidDataException>(() => assets.LoadAnimation(id));
            Assert.Contains("Bad.anim", error.Message);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void AnimationPlayerClipReferenceSurvivesSceneRoundTrip()
    {
        var clip = Constant(10);
        clip.Save(Path.Combine(_directory.FullName, "Constant.anim"));
        var assets = new AssetDatabase(_directory.FullName);
        assets.Refresh();
        var id = assets.Entries.Single(entry => entry.Kind == AssetKind.Animation).Id;
        var stored = assets.LoadAnimation(id);

        var registry = new ComponentRegistry(assets);
        registry.Register<AnimationPlayer>();
        registry.Register<Target>();
        using var world = new World();
        var actor = world.CreateGameObject("Actor");
        actor.AddComponent(new Target());
        var player = actor.AddComponent(new AnimationPlayer());
        player.Clip = stored;

        var scene = SceneSerializer.Capture(world, registry, "Scene");
        using var loaded = SceneSerializer.Instantiate(scene, registry);
        var loadedPlayer = loaded.Objects.Single().GetComponent<AnimationPlayer>()!;
        Assert.Same(stored, loadedPlayer.Clip);
        Assert.Equal(id, loadedPlayer.Clip!.Id);
    }

    [Fact]
    public void ExternalWriteDuringPlaybackIsKeptWhenThePlayerStops()
    {
        var (_, _, player, target) = Setup(Constant(10));
        player.Play();
        player.Advance(.1f, 1);
        target.Value = 42;
        player.Stop();
        Assert.Equal(42f, target.Value);
    }

    [Fact]
    public void UpdateOrderDecidesWhichWeightedContributionWinsAndRestoresTheBase()
    {
        using var world = new World();
        var obj = world.CreateGameObject("Actor");
        var target = obj.AddComponent(new Target());
        var one = obj.AddComponent(new AnimationPlayer { Clip = Constant(10), Weight = 1 });
        var two = obj.AddComponent(new AnimationPlayer { Clip = Constant(20), Weight = .5f });

        one.Play();
        two.Play();
        one.Advance(.1f, 1);
        two.Advance(.1f, 1);
        Assert.Equal(15f, target.Value, 4);
        one.Stop();
        two.Stop();
        Assert.Equal(5f, target.Value, 4);

        two.Play();
        one.Play();
        two.Advance(.1f, 2);
        one.Advance(.1f, 2);
        Assert.Equal(10f, target.Value, 4);
        one.Stop();
        two.Stop();
        Assert.Equal(5f, target.Value, 4);
    }

    [Fact]
    public void ChangingTheClipDuringPlaybackRestoresTheTargetAndStops()
    {
        var (_, _, player, target) = Setup(Constant(10));
        player.Play();
        player.Advance(.1f, 1);
        Assert.Equal(10f, target.Value);

        player.Clip = Constant(20);

        Assert.Equal(5f, target.Value);
        Assert.Equal(AnimationPlaybackState.Stopped, player.State);
    }

    [Fact]
    public void DisablingRestoresTheTargetAndReEnablingResumesFromTheSameTime()
    {
        var (_, obj, player, target) = Setup(Ramp(1));
        player.Play();
        player.Advance(.3f, 1);

        obj.Active = false;
        Assert.Equal(5f, target.Value);
        Assert.Equal(.3f, player.PlaybackTime, 4);

        obj.Active = true;
        player.Advance(.2f, 2);
        Assert.Equal(.5f, player.PlaybackTime, 4);
        Assert.Equal(.5f, target.Value, 4);
    }

    [Fact]
    public void ComponentAndMemberAliasesResolveRenamedTargets()
    {
        using var world = new World();
        var obj = world.CreateGameObject("Actor");
        var aliased = obj.AddComponent(new AliasedTarget());
        var renamed = obj.AddComponent(new Renamed());
        var clip = new AnimationClip("Old names", 1,
            [
                new AnimationTrack<float>("", "Else.Tests.AnimationTests+FormerTarget", "Value", [new(0, 3f), new(1, 3f)]),
                new AnimationTrack<float>("", "Else.Tests.AnimationTests+Renamed", "Legacy", [new(0, 7f), new(1, 7f)]),
            ]);
        var player = obj.AddComponent(new AnimationPlayer { Clip = clip });
        player.Play();
        player.Advance(.1f, 1);
        Assert.Equal(3f, aliased.Value);
        Assert.Equal(7f, renamed.Amount);
    }

    [Fact]
    public void MissingComponentDiagnosticListsWhatIsAttached()
    {
        var (_, _, player, _) = Setup(new AnimationClip("Missing component", 1,
            [new AnimationTrack<float>("", "Else.Nope", "Value", [new(0, 1f), new(1, 2f)])]));
        var error = Assert.Throws<InvalidOperationException>(() => player.Play());
        Assert.Contains("attached components are", error.Message);
        Assert.Contains(typeof(Target).FullName!, error.Message);
    }

    [Fact]
    public void RestartRewindsAndFiresTheStartEventsAgain()
    {
        var (_, _, player, _) = Setup(Events(1f, ("start", 0f), ("end", 1f)));
        var fired = new List<string>();
        player.EventRaised += item => fired.Add(item.Name);
        player.Loop = false;
        player.Play();
        player.Advance(1.5f, 1);
        Assert.Equal(AnimationPlaybackState.Completed, player.State);

        player.Restart();
        Assert.Equal(AnimationPlaybackState.Playing, player.State);
        Assert.Equal(0, player.PlaybackTime);
        player.Advance(.1f, 2);

        Assert.Equal(new[] { "start", "end", "start" }, fired);
    }

    [Fact]
    public void PlayWithAClipSwitchesToItAndContinuesWhenItIsAlreadyPlaying()
    {
        var (_, _, player, target) = Setup(Constant(10));
        var second = Constant(20);
        player.Play(second);
        player.Advance(.1f, 1);
        Assert.Equal(20f, target.Value);

        player.Play(second);
        Assert.Equal(.1f, player.PlaybackTime, 4);
    }

    [Fact]
    public void RuntimeSpriteTracksWriteSpritesWithoutAProjectAndCannotBeSaved()
    {
        using var world = new World();
        var obj = world.CreateGameObject("Actor");
        var renderer = obj.AddComponent(new SpriteRenderer());
        var first = (Sprite)RuntimeHelpers.GetUninitializedObject(typeof(Sprite));
        var second = (Sprite)RuntimeHelpers.GetUninitializedObject(typeof(Sprite));
        var clip = new AnimationClip("Procedural", 2,
            [new AnimationTrack<Sprite>("", typeof(SpriteRenderer).FullName!, "Sprite", [new(0, first), new(1, second)])]);
        var player = obj.AddComponent(new AnimationPlayer { Clip = clip });

        player.Play();
        player.Advance(.5f, 1);
        Assert.Same(first, renderer.Sprite);
        player.Advance(1f, 2);
        Assert.Same(second, renderer.Sprite);
        player.Stop();
        Assert.Null(renderer.Sprite);
        Assert.Throws<InvalidOperationException>(() => clip.Save(Path.Combine(_directory.FullName, "Procedural.anim")));
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private static (World World, GameObject Object, AnimationPlayer Player, Target Target) Setup(AnimationClip clip)
    {
        var world = new World();
        var obj = world.CreateGameObject("Actor");
        var target = obj.AddComponent(new Target());
        var player = obj.AddComponent(new AnimationPlayer { Clip = clip });
        return (world, obj, player, target);
    }

    private static AnimationClip Ramp(float duration) =>
        new("Ramp", duration, [new AnimationTrack<float>("", TargetType, "Value", [new(0, 0f), new(duration, 1f)])]);

    private static AnimationClip Constant(float value) =>
        new("Constant", 1, [new AnimationTrack<float>("", TargetType, "Value", [new(0, value), new(1, value)])]);

    private static AnimationClip Flag(bool value) =>
        new("Flag", 1, [new AnimationTrack<bool>("", TargetType, "Flag", [new(0, value)])]);

    private static AnimationClip Events(float duration, params (string Name, float Time)[] items) =>
        new("Events", duration, [], items.Select(item => new AnimationEvent(item.Time, item.Name)));

    [ComponentType("Else.Tests.AnimationTests+AliasedTarget", "Else.Tests.AnimationTests+FormerTarget")]
    public sealed class AliasedTarget : Component
    {
        public float Value;
    }

    public sealed class Renamed : Component
    {
        [FormerlySerializedAs("Legacy")]
        public float Amount;
    }

    /// <summary>A component with members that animation tests write.</summary>
    public sealed class Target : Component
    {
        public float Value = 5;
        public bool Flag;
        public Color32 Tint;
    }
}
