using System.Numerics;
using System.Text.Json.Nodes;
using Xunit;

namespace Else.Tests;

public sealed class ProjectInputTests : IDisposable
{
    private static readonly AssetId Id = AssetId.Parse("dce61161-5ce2-4cca-83ce-114c1f6d5977");
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("else-input-");
    private static string Controls => Path.Combine(AppContext.BaseDirectory, "ElseContent", "Assets", "Input", "Controls.input");

    [Fact]
    public void GeneratorIgnoresBindingsButRespondsToSchemaChanges()
    {
        var original = InputAsset.Load(Controls);
        original.Id = Id;
        string code = InputSource.Generate("Example", original);
        var change = JsonNode.Parse(File.ReadAllText(Controls))!;
        change["maps"]![0]!["actions"]![1]!["bindings"]![0]!["controls"]![0] = "J";
        var path = Path.Combine(_directory.FullName, "Controls.input");
        File.WriteAllText(path, change.ToJsonString());
        var bindingOnly = InputAsset.Load(path);
        bindingOnly.Id = Id;
        Assert.Equal(code, InputSource.Generate("Example", bindingOnly));
        change["maps"]![0]!["actions"]![1]!["name"] = "Restart";
        File.WriteAllText(path, change.ToJsonString());
        var renamed = InputAsset.Load(path);
        renamed.Id = Id;
        Assert.Contains("Restart", InputSource.Generate("Example", renamed));
        Assert.NotEqual(code, InputSource.Generate("Example", renamed));
        renamed.Save(path);
        var first = File.ReadAllBytes(path);
        InputAsset.Load(path).Save(path);
        Assert.Equal(first, File.ReadAllBytes(path));
    }

    [Fact]
    public void GeneratedFacadeUsesRealTypedValuesAndCurrentContext()
    {
        var first = new InputContext();
        var second = new InputContext();
        var asset = InputAsset.Load(Controls);
        first.Load(asset, Id);
        second.Load(asset, Id);
        first.Sample(new Device());
        using (ProjectInputContext.Enter(first))
        {
            Vector2 move = Sandbox.Input.Player.Move;
            Assert.Equal(Vector2.UnitX, move);
            Assert.True(Sandbox.Input.Player.Reset.WasPressed);
            Assert.Same(first.GetAction<Vector2>(Id, asset.Maps[0].Actions[0].Id), Sandbox.Input.Player.Actions.Move);
            Assert.Equal(0f, Sandbox.Input.Vehicle.Throttle);
            Sandbox.Input.Vehicle.Enable();
            first.Sample(new Device());
            Assert.Equal(.75f, Sandbox.Input.Vehicle.Throttle);
            Sandbox.Input.Player.Disable();
            Assert.Equal(Vector2.Zero, Sandbox.Input.Player.Move);
        }
        using (ProjectInputContext.Enter(second))
            Assert.Equal(Vector2.Zero, Sandbox.Input.Player.Move);
        first.Close();
        using (ProjectInputContext.Enter(first))
            Assert.Throws<ObjectDisposedException>(() => Sandbox.Input.Player.Move);
        Assert.Throws<InvalidOperationException>(() => Sandbox.Input.Player.Move);
    }

    [Theory]
    [InlineData("version")]
    [InlineData("keyword")]
    [InlineData("helper")]
    [InlineData("duplicateId")]
    [InlineData("invalidBinding")]
    [InlineData("scalarWithVectorBinding")]
    [InlineData("vectorWithScalarBinding")]
    [InlineData("duplicateMapNameDifferentCase")]
    [InlineData("duplicateActionNameDifferentCase")]
    [InlineData("duplicateBindingAcrossMaps")]
    [InlineData("emptyBindings")]
    [InlineData("unknownKind")]
    [InlineData("unknownControl")]
    [InlineData("wrongControlCount")]
    [InlineData("optionOnWrongBinding")]
    [InlineData("blankMapName")]
    public void RejectsInvalidConfigurations(string invalid)
    {
        var value = JsonNode.Parse(File.ReadAllText(Controls))!;
        var map = value["maps"]![0]!;
        var actions = map["actions"]!;
        var vehicle = value["maps"]![1]!;
        var throttle = vehicle["actions"]![0]!["bindings"]![0]!;
        switch (invalid)
        {
            case "version": value["version"] = 2; break;
            case "keyword": map["identifier"] = "class"; break;
            case "helper": actions[0]!["identifier"] = "Actions"; break;
            case "duplicateId": actions[1]!["id"] = actions[0]!["id"]!.DeepClone(); break;
            case "invalidBinding": actions[0]!["bindings"]![1]!["deadZone"] = 5; break;
            case "scalarWithVectorBinding":
                throttle["kind"] = "digital2d";
                throttle["controls"] = JsonNode.Parse("[\"A\",\"D\",\"W\",\"S\"]");
                throttle.AsObject().Remove("deadZone");
                break;
            case "vectorWithScalarBinding":
                actions[0]!["bindings"]![0]!["kind"] = "axis";
                actions[0]!["bindings"]![0]!["controls"] = JsonNode.Parse("[\"RightTrigger\"]");
                break;
            case "duplicateMapNameDifferentCase": vehicle["name"] = "player"; break;
            case "duplicateActionNameDifferentCase": actions[1]!["name"] = "move"; break;
            case "duplicateBindingAcrossMaps": throttle["id"] = actions[0]!["bindings"]![0]!["id"]!.DeepClone(); break;
            case "emptyBindings": actions[1]!["bindings"] = JsonNode.Parse("[]"); break;
            case "unknownKind": actions[1]!["kind"] = "toggle"; break;
            case "unknownControl": actions[1]!["bindings"]![0]!["controls"]![0] = "Q99"; break;
            case "wrongControlCount": actions[1]!["bindings"]![0]!["controls"] = JsonNode.Parse("[\"R\",\"T\"]"); break;
            case "optionOnWrongBinding": actions[1]!["bindings"]![0]!["pad"] = 1; break;
            case "blankMapName": vehicle["name"] = "  "; break;
        }
        var path = Path.Combine(_directory.FullName, "Invalid.input");
        File.WriteAllText(path, value.ToJsonString());
        Assert.Throws<InvalidDataException>(() => InputAsset.Load(path));
    }

    [Fact]
    public void RejectedSecondLoadLeavesFirstContextIntact()
    {
        var context = new InputContext();
        var asset = InputAsset.Load(Controls);
        context.Load(asset, Id);
        var move = context.GetAction<Vector2>(Id, asset.Maps[0].Actions[0].Id);
        var map = context.GetMap(Id, asset.Maps[0].Id);

        Assert.Throws<InvalidOperationException>(() => context.Load(asset, Id));

        context.Sample(new Device());
        Assert.Same(move, context.GetAction<Vector2>(Id, asset.Maps[0].Actions[0].Id));
        Assert.Same(map, context.GetMap(Id, asset.Maps[0].Id));
        Assert.Equal(Vector2.UnitX, move.Value);
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private sealed class Device : IPhysicalInput
    {
        public bool Focused => true;
        public bool IsDown(Key key) => key is Key.D or Key.R;
        public bool IsDown(int pad, GamepadButton button) => false;
        public float ReadAxis(int pad, GamepadAxis axis) => axis == GamepadAxis.RightTrigger ? .75f : 0;
    }
}
