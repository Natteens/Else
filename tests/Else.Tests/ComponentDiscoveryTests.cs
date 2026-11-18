using System.Reflection;
using System.Reflection.Emit;
using Xunit;

namespace Else.Tests;

public sealed class ComponentDiscoveryTests
{
    [Fact]
    public void DiscoveryIsScopedAndDoesNotConstructComponents()
    {
        var registry = new ComponentRegistry();
        var (assembly, type) = NewType("Gameplay.Example", typeof(ConstructionProbe));
        registry.Discover(assembly);
        Assert.True(registry.TryResolve("Gameplay.Example", out var metadata));
        Assert.Equal(type, metadata.ClrType);
        Assert.False(registry.TryResolve(typeof(Sandbox.RectanglePlayerController).FullName!, out _));
        Assert.False(new ComponentRegistry().TryResolve("Gameplay.Example", out _));
        Assert.Throws<TargetInvocationException>(() => metadata.Construct());
    }

    [Fact]
    public void DiscoveredKeysCollideAcrossAssembliesAndKeepTheOriginal()
    {
        var first = NewType("Gameplay.Duplicate", typeof(Component));
        var second = NewType("Gameplay.Duplicate", typeof(Component));
        var registry = new ComponentRegistry();
        registry.Discover(first.Assembly);
        Assert.Throws<InvalidOperationException>(() => registry.Discover(second.Assembly));
        Assert.True(registry.TryResolve("Gameplay.Duplicate", out var metadata));
        Assert.Equal(first.Type, metadata.ClrType);
    }

    [Fact]
    public void ExplicitFactoryAndAliasWinBeforeDiscovery()
    {
        var registry = new ComponentRegistry();
        registry.Register<Sandbox.RectanglePlayerController>("Custom.Player", () => new(), "Old.Player");
        registry.Discover(typeof(Sandbox.RectanglePlayerController).Assembly);
        Assert.False(registry.TryResolve("Sandbox.PlayerController", out _));
        Assert.True(registry.TryResolve("Old.Player", out var metadata));
        Assert.Equal("Custom.Player", metadata.Id);
    }

    private static (Assembly Assembly, Type Type) NewType(string name, Type parent)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"Test_{Guid.NewGuid():N}"), AssemblyBuilderAccess.RunAndCollect);
        var type = assembly.DefineDynamicModule("Main").DefineType(name, TypeAttributes.Public, parent);
        type.DefineDefaultConstructor(MethodAttributes.Public);
        return (assembly, type.CreateType()!);
    }

    public class ConstructionProbe : Component
    {
        public ConstructionProbe() => throw new InvalidOperationException("Constructed.");
    }
}
