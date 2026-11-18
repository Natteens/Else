using Xunit;

namespace Else.Tests;

public sealed class SceneLifecycleTests
{
    [Fact]
    public void ParsingSkipsConstructionAndActivationRunsInDocumentOrder()
    {
        var authoring = new ComponentRegistry();
        authoring.Register<Observer>();
        using var source = new World();
        var first = source.CreateGameObject("First");
        var firstObserver = first.AddComponent<Observer>();
        var second = source.CreateGameObject("Second");
        var secondObserver = second.AddComponent<Observer>();
        second.Active = false;
        firstObserver.Partner = secondObserver;
        secondObserver.Partner = firstObserver;

        var scene = SceneSerializer.Capture(source, authoring, "Main");
        var directory = Directory.CreateTempSubdirectory("else-lifecycle-");
        try
        {
            var path = Path.Combine(directory.FullName, "Main.scene");
            SceneSerializer.Save(path, scene, authoring);
            var events = new List<string>();
            var runtime = new ComponentRegistry();
            runtime.Register<Observer>(factory: () =>
            {
                events.Add("construct");
                return new Observer { Events = events };
            });
            var loaded = SceneSerializer.Load(path, runtime);
            Assert.Empty(events);
            using var result = SceneSerializer.Instantiate(loaded, runtime);
            Assert.Equal(new[] { "construct", "construct", "First:Awake:Second", "First:Enable", "Second:Awake:First" }, events);
            result.Update();
            Assert.Equal("First:Start", events[^2]);
            Assert.Equal("First:Update", events[^1]);
            Assert.DoesNotContain("Second:Start", events);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void FailedConstructionDisposesStagedComponentsWithoutCallingAwake()
    {
        var authoring = new ComponentRegistry();
        authoring.Register<Resource>();
        authoring.Register<Broken>();
        var candidate = BuildCandidate(authoring);
        var staged = new Resource();
        var runtime = new ComponentRegistry();
        runtime.Register<Resource>(factory: () => staged);
        runtime.Register<Broken>(factory: () => throw new InvalidOperationException("bad factory"));
        using var empty = new World();
        var error = Assert.Throws<InvalidDataException>(() => SceneSerializer.InstantiateInto(empty, candidate, runtime));
        Assert.Contains("bad factory", error.Message);
        Assert.Equal(0, staged.Awakes);
        Assert.Equal(0, staged.Destroys);
        Assert.True(staged.Disposed);
        Assert.Empty(empty.Objects);
        Assert.Throws<ObjectDisposedException>(() => empty.CreateGameObject("Disposed"));
    }

    [Fact]
    public void FailedAwakeDestroysActivatedComponentsOnly()
    {
        var authoring = new ComponentRegistry();
        authoring.Register<Resource>();
        authoring.Register<Broken>();
        var candidate = BuildCandidate(authoring);
        var first = new Resource();
        var last = new Broken { ThrowOnAwake = true };
        var runtime = new ComponentRegistry();
        runtime.Register<Resource>(factory: () => first);
        runtime.Register<Broken>(factory: () => last);

        Assert.Throws<InvalidOperationException>(() => SceneSerializer.Instantiate(candidate, runtime));
        Assert.Equal(1, first.Awakes);
        Assert.Equal(1, first.Destroys);
        Assert.Equal(1, last.Destroys);
    }

    [Fact]
    public void InvalidCandidateLeavesAnExistingWorldAlone()
    {
        var registry = new ComponentRegistry();
        registry.Register<Resource>();
        registry.Register<Broken>();
        var candidate = BuildCandidate(registry);
        using var current = new World();
        var live = current.CreateGameObject("Live");
        Assert.Throws<InvalidDataException>(() => SceneSerializer.InstantiateInto(current, candidate, new ComponentRegistry()));
        Assert.Throws<InvalidOperationException>(() => SceneSerializer.InstantiateInto(current, candidate, registry));
        Assert.Same(live, Assert.Single(current.Objects));
        Assert.False(live.IsDestroyed);
    }

    private static SceneAsset BuildCandidate(ComponentRegistry registry)
    {
        using var world = new World();
        var obj = world.CreateGameObject("Candidate");
        obj.AddComponent<Resource>();
        obj.AddComponent<Broken>();
        return SceneSerializer.Capture(world, registry, "Candidate");
    }

    public sealed class Observer : Component
    {
        public Observer? Partner;
        [NonSerialized] public List<string>? Events;
        private void Awake() => Events?.Add($"{GameObject.Name}:Awake:{Partner?.GameObject.Name}");
        private void OnEnable() => Events?.Add($"{GameObject.Name}:Enable");
        private void Start() => Events?.Add($"{GameObject.Name}:Start");
        private void Update() => Events?.Add($"{GameObject.Name}:Update");
    }

    public sealed class Resource : Component, IDisposable
    {
        public int Awakes { get; private set; }
        public int Destroys { get; private set; }
        public bool Disposed { get; private set; }
        private void Awake() => Awakes++;
        private void OnDestroy() => Destroys++;
        public void Dispose() => Disposed = true;
    }

    public sealed class Broken : Component
    {
        [NonSerialized] public bool ThrowOnAwake;
        public int Destroys { get; private set; }
        private void Awake()
        {
            if (ThrowOnAwake)
                throw new InvalidOperationException("Awake failed.");
        }
        private void OnDestroy() => Destroys++;
    }
}
