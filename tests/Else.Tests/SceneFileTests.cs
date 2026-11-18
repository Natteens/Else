using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace Else.Tests;

public sealed class SceneFileTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("else-scene-").FullName;
    private string FilePath => Path.Combine(_directory, "Main.scene");

    [Fact]
    public void SaveLoadCapturePreservesBytesAndReferenceTypes()
    {
        var registry = CreateRegistry();
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var values = root.AddComponent<Values>();
        var target = world.CreateGameObject("Target");
        var marker = target.AddComponent<Marker>();
        target.Active = false;
        target.Transform.Parent = root.Transform;
        target.Transform.Position = new(1, -2, 3);
        target.Transform.Rotation = Quaternion.CreateFromYawPitchRoll(.82f, .26f, .17f);
        values.Target = marker;
        values.Enabled = false;
        root.AddComponent<Marker>();

        SceneSerializer.Save(FilePath, SceneSerializer.Capture(world, registry, "Main"), registry);
        var before = File.ReadAllBytes(FilePath);
        var data = SceneSerializer.Load(FilePath, registry);
        using var copy = SceneSerializer.Instantiate(data, registry);
        var copiedValues = copy.Objects[0].GetComponent<Values>()!;
        Assert.Equal(new[] { typeof(Values), typeof(Marker) }, copy.Objects[0].Components.Select(component => component.GetType()));
        Assert.Equal(data.Id, copy.SceneId);
        Assert.False(copy.Objects[1].Active);
        Assert.False(copiedValues.Enabled);
        Assert.Equal(root.PersistentId, copy.Objects[0].PersistentId);
        Assert.Equal(values.PersistentId, copiedValues.PersistentId);
        Assert.Same(copy.Objects[1].GetComponent<Marker>(), copiedValues.Target);
        Assert.Equal(values.Color, copiedValues.Color);
        Assert.Equal(values.Offset, copiedValues.Offset);
        Assert.Equal(values.State, copiedValues.State);
        Assert.Equal(values.Text, copiedValues.Text);
        Assert.Equal(values.Scalar, copiedValues.Scalar);
        Assert.Equal(values.Rotation, copiedValues.Rotation);
        Assert.Equal(values.Samples, copiedValues.Samples);
        Assert.Equal(values.Weights, copiedValues.Weights);
        Assert.Equal(values.Nested[0].Read(), copiedValues.Nested[0].Read());
        SceneSerializer.Save(FilePath, SceneSerializer.Capture(copy, registry, "Main"), registry);
        Assert.Equal(before, File.ReadAllBytes(FilePath));
    }

    [Theory]
    [InlineData(false, 41)]
    [InlineData(true, 17)]
    public void SaveCanonicalizesTypeAndMemberAliases(bool hasCurrent, int expected)
    {
        var registry = CreateRegistry();
        var document = WriteFixture(registry);
        var component = document["objects"]![0]!["components"]![0]!;
        component["type"] = "Old.Values";
        var values = component["values"]!.AsObject();
        values["OldScalar"] = 41;
        if (hasCurrent)
            values["Scalar"] = 17;
        else
            values.Remove("Scalar");
        File.WriteAllText(FilePath, document.ToJsonString());
        var scene = SceneSerializer.Load(FilePath, registry);
        using var world = SceneSerializer.Instantiate(scene, registry);
        Assert.Equal(expected, world.Objects[0].GetComponent<Values>()!.Scalar);
        SceneSerializer.Save(FilePath, scene, registry);
        var saved = JsonNode.Parse(File.ReadAllText(FilePath))!["objects"]![0]!["components"]![0]!;
        Assert.Equal("Test.Values", saved["type"]!.GetValue<string>());
        Assert.Equal(expected, saved["values"]!["Scalar"]!.GetValue<int>());
        Assert.Null(saved["values"]!["OldScalar"]);
    }

    [Theory]
    [InlineData("version", "version")]
    [InlineData("duplicate object", "duplicate object id")]
    [InlineData("duplicate component", "duplicate component id")]
    [InlineData("parent", "does not exist")]
    [InlineData("cycle", "cycle")]
    [InlineData("type", "not registered")]
    [InlineData("reference", "does not exist")]
    [InlineData("reference type", "incompatible")]
    [InlineData("enum", "declared name")]
    [InlineData("member", "unknown serialized member")]
    [InlineData("value", "Scalar")]
    [InlineData("transform", "quaternion")]
    [InlineData("aliases", "multiple old keys")]
    public void RejectsInvalidSceneData(string invalid, string reason)
    {
        var registry = CreateRegistry();
        var scene = WriteFixture(registry);
        var first = scene["objects"]![0]!;
        var second = scene["objects"]![1]!;
        var component = first["components"]![0]!;
        var values = component["values"]!.AsObject();
        switch (invalid)
        {
            case "version": scene["version"] = 999; break;
            case "duplicate object": second["id"] = first["id"]!.DeepClone(); break;
            case "duplicate component": second["components"]![0]!["id"] = component["id"]!.DeepClone(); break;
            case "parent": first["parent"] = Guid.NewGuid(); break;
            case "cycle": first["parent"] = second["id"]!.DeepClone(); second["parent"] = first["id"]!.DeepClone(); break;
            case "type": component["type"] = "Unregistered"; break;
            case "reference": values["Target"] = Guid.NewGuid(); break;
            case "reference type": values["Target"] = component["id"]!.DeepClone(); break;
            case "enum": values["State"] = "Invalid"; break;
            case "member": values["Unknown"] = 1; break;
            case "value": values["Scalar"] = "17"; break;
            case "transform": first["transform"]!["rotation"] = JsonNode.Parse("[0,0,0,0]"); break;
            case "aliases": values.Remove("Scalar"); values["OldScalar"] = 41; values["OlderScalar"] = 42; break;
        }
        File.WriteAllText(FilePath, scene.ToJsonString());
        var invalidBytes = File.ReadAllBytes(FilePath);
        var error = Assert.Throws<InvalidDataException>(() => SceneSerializer.Load(FilePath, registry));
        Assert.Contains(reason, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(invalidBytes, File.ReadAllBytes(FilePath));
    }

    [Fact]
    public void FailedSaveKeepsExistingAssetAndCleansTemporaryFile()
    {
        var registry = CreateRegistry();
        WriteFixture(registry);
        var scene = SceneSerializer.Load(FilePath, registry);
        var before = File.ReadAllBytes(FilePath);
        Assert.Throws<InvalidDataException>(() => SceneSerializer.Save(FilePath, scene, new ComponentRegistry()));
        Assert.Equal(before, File.ReadAllBytes(FilePath));

        var directoryTarget = Directory.CreateDirectory(Path.Combine(_directory, "existing")).FullName;
        var replacementError = Record.Exception(() => SceneSerializer.Save(directoryTarget, scene, registry));
        Assert.True(replacementError is IOException or UnauthorizedAccessException);
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_directory));
        Assert.Equal(before, File.ReadAllBytes(FilePath));
    }

    [Fact]
    public void CaptureRejectsCrossWorldAndRemovedTargets()
    {
        var registry = CreateRegistry();
        using var world = new World();
        using var other = new World();
        var owner = world.CreateGameObject("Owner");
        var values = owner.AddComponent<Values>();
        values.Target = other.CreateGameObject("Foreign").AddComponent<Marker>();
        Assert.Contains("Target", Assert.Throws<InvalidDataException>(() => SceneSerializer.Capture(world, registry, "Main")).Message);
        var local = world.CreateGameObject("Local");
        values.Target = local.AddComponent<Marker>();
        local.RemoveComponent(values.Target);
        Assert.Contains("removed", Assert.Throws<InvalidDataException>(() => SceneSerializer.Capture(world, registry, "Main")).Message);
    }

    private JsonNode WriteFixture(ComponentRegistry registry)
    {
        using var world = new World();
        var root = world.CreateGameObject("Root");
        var values = root.AddComponent<Values>();
        values.Target = world.CreateGameObject("Target").AddComponent<Marker>();
        SceneSerializer.Save(FilePath, SceneSerializer.Capture(world, registry, "Main"), registry);
        return JsonNode.Parse(File.ReadAllText(FilePath))!;
    }

    private static ComponentRegistry CreateRegistry()
    {
        var registry = new ComponentRegistry();
        registry.Register<Values>("Test.Values", aliases: ["Old.Values"]);
        registry.Register<Marker>();
        return registry;
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    public enum State { Idle, Running }

    [SerializableValue]
    public struct NestedValue
    {
        [Serialize] private int _internal;
        public Vector4 ColorVector;

        public NestedValue(int value) { _internal = value; ColorVector = new(1, 2, 3, 4); }
        internal (int, Vector4) Read() => (_internal, ColorVector);
    }

    public sealed class Marker : Component;

    public sealed class Values : Component
    {
        [FormerlySerializedAs("OldScalar"), FormerlySerializedAs("OlderScalar")] public int Scalar = -9;
        public Vector2 Offset = new(4.5f, -1);
        public Quaternion Rotation = new(0, 1, 0, 0);
        public Color32 Color = new(12, 24, 48, 96);
        public string? Text = "Else";
        public State State = State.Running;
        public uint?[] Samples = [null, uint.MaxValue];
        public List<double> Weights = [.25, -1.5];
        public List<NestedValue> Nested = [new(73)];
        public Marker? Target;
    }
}
