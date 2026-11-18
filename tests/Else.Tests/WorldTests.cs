using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class WorldTests
{
    [Fact]
    public void DeferredRemovalAndActivationRespectLifecycle()
    {
        using var world = new World();
        var obj = world.CreateGameObject("player");
        var probe = obj.AddComponent<Probe>();
        obj.Active = false;
        world.Update();
        obj.Active = true;
        world.FixedUpdate();
        world.Update();
        Assert.Equal(new[] { "awake", "enable", "disable", "enable", "start", "fixed", "update", "disable", "destroy" }, probe.Events);
        Assert.Null(obj.GetComponent<Probe>());
        Assert.NotNull(world.CreateGameObject("other"));
    }

    [Fact]
    public void TransformComposesLocalBeforeParentAndRejectsCycles()
    {
        using var world = new World();
        using var other = new World();
        var parent = world.CreateGameObject("parent");
        var child = world.CreateGameObject("child");
        parent.Transform.Position = new(10, 2, 0);
        parent.Transform.Scale = new(2, 3, 1);
        child.Transform.Position = new(3, 4, 0);
        child.Transform.Parent = parent.Transform;
        Assert.Equal(new Vector3(16, 14, 0), child.Transform.WorldPosition);
        Assert.Throws<InvalidOperationException>(() => parent.Transform.Parent = child.Transform);
        Assert.Throws<InvalidOperationException>(() => child.Transform.Parent = other.CreateGameObject("foreign").Transform);
        parent.Destroy();
        Assert.True(child.IsDestroyed);
        Assert.False(world.TryGetGameObject(child.Id, out _));
        Assert.Throws<ObjectDisposedException>(() => parent.GetComponent<Probe>());
    }

    [Fact]
    public void InvalidConventionReportsTheComponentAndCallback()
    {
        using var world = new World();
        var obj = world.CreateGameObject("invalid");
        var error = Assert.Throws<InvalidOperationException>(() => obj.AddComponent<Invalid>());
        Assert.Contains(nameof(Invalid), error.Message);
        Assert.Contains("Update", error.Message);
    }

    [Fact]
    public void CallbackCanCreateAnObjectThatStartsOnTheNextPass()
    {
        using var world = new World();
        var creator = world.CreateGameObject("creator").AddComponent<Creator>();
        world.Update();
        Assert.NotNull(creator.Child);
        Assert.Equal(0, creator.Child.Calls);
        world.Update();
        Assert.Equal(1, creator.Child.Calls);
    }

    public class BaseProbe : Component
    {
        public List<string> Events { get; } = [];
        private void Awake() => Events.Add("awake");
    }

    public sealed class Probe : BaseProbe
    {
        private void OnEnable() => Events.Add("enable");
        private void OnDisable() => Events.Add("disable");
        private void Start() => Events.Add("start");
        private void FixedUpdate() => Events.Add("fixed");
        private void Update()
        {
            Events.Add("update");
            GameObject.RemoveComponent(this);
        }
        private void OnDestroy() => Events.Add("destroy");
    }

    public sealed class Invalid : Component
    {
        private static void Update(float delta) { }
    }

    public sealed class Creator : Component
    {
        public Child? Child { get; private set; }
        private void Update() => Child ??= GameObject.World.CreateGameObject("child").AddComponent<Child>();
    }

    public sealed class Child : Component
    {
        public int Calls { get; private set; }
        private void Update() => Calls++;
    }
}
