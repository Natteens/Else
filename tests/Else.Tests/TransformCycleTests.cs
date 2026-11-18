using Xunit;

namespace Else.Tests;

public sealed class TransformCycleTests
{
    [Fact]
    public void ReparentingToDescendantFailsAtTheCallSiteAndKeepsHierarchy()
    {
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var child = world.CreateGameObject("Child");
        child.Transform.Parent = root.Transform;

        Assert.Throws<InvalidOperationException>(() => root.Transform.Parent = child.Transform);
        Assert.Null(root.Transform.Parent);
        Assert.Same(root.Transform, child.Transform.Parent);
    }

    [Fact]
    public void SelfParentingFailsAtTheCallSite()
    {
        using var world = new World();
        var obj = world.CreateGameObject("Obj");

        Assert.Throws<InvalidOperationException>(() => obj.Transform.Parent = obj.Transform);
        Assert.Null(obj.Transform.Parent);
    }

    [Fact]
    public void CycleSetFromUpdateIsReportedToTheCallerNotTheFrame()
    {
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var child = world.CreateGameObject("Child");
        child.Transform.Parent = root.Transform;
        var probe = root.AddComponent(new CycleProbe(child));

        world.Update();

        Assert.IsType<InvalidOperationException>(probe.Error);
        Assert.Null(root.Transform.Parent);
        Assert.Same(root.Transform, child.Transform.Parent);
    }

    [Fact]
    public void IndirectCycleFailsAtCallSiteAndKeepsChain()
    {
        using var world = new World();
        var a = world.CreateGameObject("A");
        var b = world.CreateGameObject("B");
        var c = world.CreateGameObject("C");
        b.Transform.Parent = a.Transform;
        c.Transform.Parent = b.Transform;

        Assert.Throws<InvalidOperationException>(() => a.Transform.Parent = c.Transform);
        Assert.Null(a.Transform.Parent);
        Assert.Same(a.Transform, b.Transform.Parent);
        Assert.Same(b.Transform, c.Transform.Parent);
    }

    [Fact]
    public void QueuedReparentsThatFormCycleAreRejectedAtCommitWithConsistentTree()
    {
        using var world = new World();
        var x = world.CreateGameObject("X");
        var y = world.CreateGameObject("Y");
        world.CreateGameObject("Driver").AddComponent(new Scripted(() =>
        {
            x.Transform.Parent = y.Transform;
            y.Transform.Parent = x.Transform;
        }));

        Assert.Throws<InvalidOperationException>(() => world.Update());

        Assert.Same(y.Transform, x.Transform.Parent);
        Assert.Null(y.Transform.Parent);
    }

    [Fact]
    public void ParentQueuedBeforeDestroyTakesChildWithIt()
    {
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var child = world.CreateGameObject("Child");
        world.CreateGameObject("Driver").AddComponent(new Scripted(() =>
        {
            child.Transform.Parent = root.Transform;
            root.Destroy();
        }));

        world.Update();

        Assert.False(world.TryGetGameObject(root.Id, out _));
        Assert.False(world.TryGetGameObject(child.Id, out _));
    }

    [Fact]
    public void DestroyQueuedBeforeParentLeavesChildUnparented()
    {
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var child = world.CreateGameObject("Child");
        world.CreateGameObject("Driver").AddComponent(new Scripted(() =>
        {
            root.Destroy();
            child.Transform.Parent = root.Transform;
        }));

        world.Update();

        Assert.False(world.TryGetGameObject(root.Id, out _));
        Assert.True(world.TryGetGameObject(child.Id, out _));
        Assert.Null(child.Transform.Parent);
    }

    private sealed class Scripted(Action action) : Component
    {
        private void Update() => action();
    }

    private sealed class CycleProbe(GameObject target) : Component
    {
        public Exception? Error { get; private set; }

        private void Update()
        {
            try { GameObject.Transform.Parent = target.Transform; }
            catch (Exception error) { Error = error; }
        }
    }
}
