using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class SceneTests
{
    [Fact]
    public void MetadataSeparatesPersistenceFromInspectorVisibility()
    {
        var metadata = new ComponentRegistry().Register<Probe>("Test.Probe");
        Assert.Equal(new[] { "Amount", "Child", "Hidden", "Secret" }, metadata.Members.Select(member => member.Name));
        Assert.False(metadata.Members.Single(member => member.Name == "Hidden").VisibleInInspector);
        Assert.Throws<InvalidOperationException>(() => new ComponentRegistry().Register<Unsupported>());
    }

    [Fact]
    public void RoundTripResolvesForwardReferencesBeforeAwake()
    {
        var registry = new ComponentRegistry();
        registry.Register<Probe>("Test.Probe");
        using var original = new World();
        var root = original.CreateGameObject("Root");
        var probe = root.AddComponent<Probe>();
        var child = original.CreateGameObject("Child");
        child.Transform.Parent = root.Transform;
        child.Transform.Position = new Vector3(1, 2, 3);
        probe.Child = child;
        probe.Amount = 42;

        var scene = SceneSerializer.Capture(original, registry, "Example");
        using var first = SceneSerializer.Instantiate(scene, registry);
        using var second = SceneSerializer.Instantiate(scene, registry);
        var firstProbe = first.Objects[0].GetComponent<Probe>()!;
        Assert.Equal(42, firstProbe.AmountAtAwake);
        Assert.Same(first.Objects[1], firstProbe.ChildAtAwake);
        Assert.Same(first.Objects[0].Transform, first.Objects[1].Transform.Parent);
        Assert.Equal(new Vector3(1, 2, 3), first.Objects[1].Transform.Position);
        Assert.Equal(probe.PersistentId, firstProbe.PersistentId);
        Assert.Equal(first.Objects[0].PersistentId, second.Objects[0].PersistentId);
        Assert.NotEqual(first.Objects[0].Id, second.Objects[0].Id);
        Assert.NotEqual(firstProbe.Id, second.Objects[0].GetComponent<Probe>()!.Id);
        Assert.True(first.TryGetGameObject(first.Objects[0].Id, out var found));
        Assert.Same(first.Objects[0], found);
        Assert.False(second.TryGetGameObject(first.Objects[0].Id, out _));
        Assert.False(second.TryGetComponent(firstProbe.Id, out _));
    }

    public class Base : Component
    {
        [Serialize] private int Secret = 7;
        private int _ignored = 13;
        internal int ReadIgnored() => _ignored;
        internal int ReadSecret() => Secret;
    }

    public sealed class Probe : Base
    {
        [Serialize, FormerlySerializedAs("OldAmount")]
        public int Amount { get; set; }
        public GameObject? Child;
        [HideInInspector] public int Hidden;
        [Serialize, NonSerialized] public int AmountAtAwake;
        [NonSerialized] public GameObject? ChildAtAwake;
        private void Awake()
        {
            AmountAtAwake = Amount;
            ChildAtAwake = Child;
        }
    }

    [Fact]
    public void MetadataRejectsHiddenNamesAliasCollisionsAndRecursiveValues()
    {
        var registry = new ComponentRegistry();
        Assert.Contains("Secret", Assert.Throws<InvalidOperationException>(() => registry.Register<HiddenName>()).Message);
        Assert.Contains("conflicting", Assert.Throws<InvalidOperationException>(() => registry.Register<Collision>()).Message);
        Assert.Contains("recursive", Assert.Throws<InvalidOperationException>(() => registry.Register<Recursive>()).Message);
    }

    public sealed class HiddenName : Base { public int Secret; }
    public sealed class Collision : Component
    {
        public int First;
        [FormerlySerializedAs("First")] public int Second;
    }

    [SerializableValue]
    public struct RecursiveValue { public List<RecursiveValue>? Children; }
    public sealed class Recursive : Component { public RecursiveValue Value; }

    public sealed class Unsupported : Component
    {
        public object Service = new();
    }
}
