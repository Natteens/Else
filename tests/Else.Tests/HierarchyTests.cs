using Xunit;

namespace Else.Tests;

public sealed class HierarchyTests
{
    [Fact]
    public void ParentActivationPropagatesInParentFirstOrderAndRetainsLocalState()
    {
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var child = world.CreateGameObject("Child");
        var disabled = world.CreateGameObject("Disabled");
        child.Transform.Parent = root.Transform;
        disabled.Transform.Parent = root.Transform;
        disabled.Active = false;
        var events = new List<string>();
        root.AddComponent(new Probe(events));
        child.AddComponent(new Probe(events));
        disabled.AddComponent(new Probe(events));
        events.Clear();
        root.Active = false;
        Assert.False(child.ActiveInHierarchy);
        Assert.True(child.Active);
        root.Active = false;
        root.Active = true;
        Assert.True(child.ActiveInHierarchy);
        Assert.False(disabled.ActiveInHierarchy);
        Assert.Equal(new[] { "Root:disable", "Child:disable", "Root:enable", "Child:enable" }, events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeferredDetachAndDestructionFollowRequestOrder(bool detachFirst)
    {
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var child = world.CreateGameObject("Child");
        child.Transform.Parent = root.Transform;
        var events = new List<string>();
        var childProbe = child.AddComponent(new Probe(events));
        root.AddComponent(new Probe(events));
        root.AddComponent(new Mutation(child, detachFirst));
        events.Clear();
        world.Update();
        Assert.False(world.TryGetGameObject(root.Id, out _));
        Assert.Equal(detachFirst, world.TryGetGameObject(child.Id, out _));
        Assert.Equal(detachFirst, world.TryGetComponent(childProbe.Id, out _));
        if (!detachFirst)
            Assert.Equal(new[] { "Child:disable", "Child:destroy", "Root:disable", "Root:destroy" }, events);
    }

    [Fact]
    public void LoadedChildAwakesButStaysDisabledUnderInactiveParent()
    {
        var registry = new ComponentRegistry();
        var events = new List<string>();
        registry.Register<Probe>(factory: () => new Probe(events));
        using var world = new World();
        var child = world.CreateGameObject("Child");
        var root = world.CreateGameObject("Root");
        root.Active = false;
        child.Transform.Parent = root.Transform;
        child.AddComponent(new Probe([]));
        root.AddComponent(new Probe([]));
        using var loaded = SceneSerializer.Instantiate(SceneSerializer.Capture(world, registry, "Test"), registry);
        Assert.False(loaded.Objects[0].ActiveInHierarchy);
        Assert.Equal(new[] { "Root:awake", "Child:awake" }, events);
    }

    [Fact]
    public void DeepHierarchyReparentsAndDestroysWithoutRecursiveCallbacks()
    {
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var ancestor = root;
        for (int i = 0; i < 400; i++)
        {
            var next = world.CreateGameObject("Child");
            next.Transform.Parent = ancestor.Transform;
            ancestor = next;
        }
        root.Active = false;
        Assert.False(ancestor.ActiveInHierarchy);
        ancestor.Transform.Parent = null;
        Assert.True(ancestor.ActiveInHierarchy);
        root.Destroy();
        Assert.Same(ancestor, Assert.Single(world.Objects));
    }

    private sealed class Mutation(GameObject child, bool detachFirst) : Component
    {
        private void Update()
        {
            if (detachFirst)
                child.Transform.Parent = null;
            GameObject.Destroy();
            if (!detachFirst)
                child.Transform.Parent = null;
            GameObject.Destroy();
            Assert.True(GameObject.World.TryGetGameObject(child.Id, out _));
        }
    }

    public sealed class Probe(List<string> events) : Component
    {
        private void Awake() => events.Add($"{GameObject.Name}:awake");
        private void OnEnable() => events.Add($"{GameObject.Name}:enable");
        private void OnDisable() => events.Add($"{GameObject.Name}:disable");
        private void OnDestroy() => events.Add($"{GameObject.Name}:destroy");
    }
}
