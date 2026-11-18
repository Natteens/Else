using Xunit;

namespace Else.Tests;

public sealed class WorldFailureTests
{
    [Fact]
    public void FailedPassInvalidatesPendingObjectsAndUnbindsPendingComponents()
    {
        using var world = new World();
        var host = world.CreateGameObject("host");
        var failure = host.AddComponent<Failure>();
        Assert.Throws<InvalidOperationException>(world.Update);
        Assert.True(failure.Pending!.IsDestroyed);
        Assert.Null(host.GetComponent<Other>());
        Assert.Same(failure.Other, host.AddComponent(failure.Other));
    }

    [Fact]
    public void DestroyFromCallbackTakesEffectAfterThePass()
    {
        using var world = new World();
        var obj = world.CreateGameObject("host");
        var destroyer = obj.AddComponent<Destroyer>();
        var other = obj.AddComponent<Other>();
        world.Update();
        Assert.True(obj.IsDestroyed);
        Assert.Equal(1, other.Updates);
        Assert.Equal(1, destroyer.Destroyed);
        world.Update();
        Assert.Equal(1, other.Updates);
    }

    public sealed class Failure : Component
    {
        public GameObject? Pending { get; private set; }
        public Other Other { get; } = new();

        private void Update()
        {
            Pending = GameObject.World.CreateGameObject("pending");
            Pending.Transform.Parent = Transform;
            GameObject.AddComponent(Other);
            throw new InvalidOperationException("Failed pass");
        }
    }

    public sealed class Destroyer : Component
    {
        public int Destroyed { get; private set; }
        private void Update() => GameObject.Destroy();
        private void OnDestroy() => Destroyed++;
    }

    public sealed class Other : Component
    {
        public int Updates { get; private set; }
        private void Update() => Updates++;
    }
}
