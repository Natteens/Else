using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Xunit;

namespace Else.Tests;

public sealed class ObjectIdTests
{
    [Fact]
    public void HasEightBytesAndValueEquality()
    {
        using var world = new World();
        var obj = world.CreateGameObject("Probe");
        ObjectId id = obj.Id;
        Assert.Equal(8, Unsafe.SizeOf<ObjectId>());
        Assert.Equal(default, ObjectId.None);
        Assert.False(ObjectId.None.IsValid);
        Assert.True(id.IsValid);
        Assert.True(id == obj.Id);
        Assert.True(id != ObjectId.None);
        var lookup = new Dictionary<ObjectId, GameObject> { [id] = obj };
        Assert.Same(obj, lookup[obj.Id]);
    }

    [Fact]
    public void ConcurrentWorldsAllocateDistinctIdsForObjectsAndComponents()
    {
        var ids = new ConcurrentBag<ObjectId>();
        Parallel.For(0, 64, _ =>
        {
            using var world = new World();
            var obj = world.CreateGameObject("Concurrent");
            ids.Add(obj.Id);
            ids.Add(obj.AddComponent<Marker>().Id);
        });
        Assert.Equal(128, ids.Distinct().Count());
    }

    [Fact]
    public void LookupTracksLivenessAndWorldOwnership()
    {
        using var first = new World();
        using var second = new World();
        var obj = first.CreateGameObject("First");
        var component = obj.AddComponent<Marker>();
        Assert.True(first.TryGetGameObject(obj.Id, out var foundObject));
        Assert.Same(obj, foundObject);
        Assert.True(first.TryGetComponent(component.Id, out var foundComponent));
        Assert.Same(component, foundComponent);
        Assert.False(first.TryGetComponent(obj.Id, out _));
        Assert.False(first.TryGetGameObject(ObjectId.None, out _));
        Assert.False(first.TryGetComponent(ObjectId.None, out _));
        Assert.False(second.TryGetGameObject(obj.Id, out _));
        Assert.False(second.TryGetComponent(component.Id, out _));

        obj.RemoveComponent(component);
        Assert.False(first.TryGetComponent(component.Id, out _));
        var attached = obj.AddComponent<Marker>();
        obj.Destroy();
        Assert.True(obj.Id.IsValid);
        Assert.False(first.TryGetGameObject(obj.Id, out _));
        Assert.False(first.TryGetComponent(attached.Id, out _));
        Assert.NotEqual(obj.Id, first.CreateGameObject("Later").Id);

        var live = second.CreateGameObject("Second");
        var liveComponent = live.AddComponent<Marker>();
        second.Dispose();
        Assert.False(second.TryGetGameObject(live.Id, out _));
        Assert.False(second.TryGetComponent(liveComponent.Id, out _));
    }

    [Fact]
    public void LookupFollowsDeferredWorldChanges()
    {
        using var world = new World();
        var original = world.CreateGameObject("Original");
        var removed = original.AddComponent<Marker>();
        var probe = original.AddComponent(new DeferredProbe(removed));
        world.Update();
        Assert.False(world.TryGetGameObject(original.Id, out _));
        Assert.False(world.TryGetComponent(removed.Id, out _));
        Assert.False(world.TryGetComponent(probe.Id, out _));
        Assert.True(world.TryGetGameObject(probe.Pending!.Id, out var found));
        Assert.Same(probe.Pending, found);
        Assert.True(world.TryGetComponent(probe.Added!.Id, out _));
    }

    [Fact]
    public void LifecycleUsesAttachmentOrderEvenWhenComponentsWereConstructedInReverse()
    {
        using var world = new World();
        var obj = world.CreateGameObject("Order");
        var updates = new List<string>();
        var second = new OrderedProbe("second", updates);
        var first = new OrderedProbe("first", updates);
        obj.AddComponent(first);
        obj.AddComponent(second);
        world.Update();
        Assert.Equal(new[] { "first", "second" }, updates);
    }

    public sealed class Marker : Component;

    private sealed class OrderedProbe(string label, List<string> updates) : Component
    {
        private void Update() => updates.Add(label);
    }

    private sealed class DeferredProbe(Component removed) : Component
    {
        public GameObject? Pending { get; private set; }
        public Component? Added { get; private set; }

        private void Update()
        {
            var world = GameObject.World;
            Pending = world.CreateGameObject("Pending");
            Added = Pending.AddComponent<Marker>();
            GameObject.RemoveComponent(removed);
            GameObject.Destroy();

            Assert.False(world.TryGetGameObject(Pending.Id, out _));
            Assert.False(world.TryGetComponent(Added.Id, out _));
            Assert.True(world.TryGetGameObject(GameObject.Id, out _));
            Assert.True(world.TryGetComponent(removed.Id, out _));
        }
    }
}
