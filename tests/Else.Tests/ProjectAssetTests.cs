using System.Text.Json.Nodes;
using Xunit;

namespace Else.Tests;

public sealed class ProjectAssetTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("else-assets-");
    private string Root => _directory.FullName;
    private string At(string relative) => Path.Combine(Root, relative);

    [Fact]
    public void RefreshAndMovePreserveSourceDirectoryAndDescendantIdentities()
    {
        Directory.CreateDirectory(At("Data"));
        Directory.CreateDirectory(At("Empty"));
        File.WriteAllText(At("Data/Item.txt"), "original");
        File.WriteAllText(At("Data/transient.tmp"), "temp");
        var assets = new AssetDatabase(Root);
        assets.Refresh();
        var folder = assets.Entries.Single(entry => entry.Path == "Data");
        var item = assets.Entries.Single(entry => entry.Path == "Data/Item.txt");
        Assert.Contains(assets.Entries, entry => entry.Path == "Empty" && entry.Kind == AssetKind.Directory);
        Assert.False(File.Exists(At("Data/transient.tmp.meta")));
        Assert.False(File.Exists(At("Data/Item.txt.meta.meta")));
        byte[] metadata = File.ReadAllBytes(At("Data/Item.txt.meta"));
        var time = File.GetLastWriteTimeUtc(At("Data/Item.txt.meta"));
        File.WriteAllText(At("Data/Item.txt"), "edited");
        assets.Refresh();
        Assert.Equal(time, File.GetLastWriteTimeUtc(At("Data/Item.txt.meta")));

        assets.Move("Data", "data");
        assets.Move("data", "Archive");
        Assert.Equal("Archive", assets.Resolve(folder.Id, AssetKind.Directory).Path);
        Assert.Equal("Archive/Item.txt", assets.Resolve(item.Id, AssetKind.Source).Path);
        Assert.Equal(metadata, File.ReadAllBytes(At("Archive/Item.txt.meta")));
        var duplicate = assets.Duplicate("Archive/Item.txt", "Copy.txt");
        Assert.NotEqual(item.Id, duplicate);

        var rebuilt = new AssetDatabase(Root);
        rebuilt.ReadSource();
        Assert.Equal(assets.Entries.ToArray(), rebuilt.Entries.ToArray());
    }

    [Fact]
    public void LostSidecarIsDiagnosedAndCanBeRestoredExplicitly()
    {
        File.WriteAllText(At("Item.txt"), "data");
        var assets = new AssetDatabase(Root);
        assets.Refresh();
        var original = Assert.Single(assets.Entries);
        File.Delete(At("Item.txt.meta"));
        Assert.Contains("lost", Assert.Throws<InvalidDataException>(assets.Refresh).Message);
        Assert.False(File.Exists(At("Item.txt.meta")));
        assets.RestoreMissingMetadata("Item.txt");
        Assert.Equal(original, Assert.Single(assets.Entries));
        File.Delete(At("Item.txt"));
        Assert.Contains("Orphaned", Assert.Throws<InvalidDataException>(assets.Refresh).Message);
    }

    [Fact]
    public void DuplicateSidecarsPathTraversalAndSceneMismatchesFail()
    {
        File.WriteAllText(At("Item.txt"), "data");
        var assets = new AssetDatabase(Root);
        assets.Refresh();
        File.Copy(At("Item.txt"), At("Copy.txt"));
        File.Copy(At("Item.txt.meta"), At("Copy.txt.meta"));
        Assert.Contains("Duplicate asset", Assert.Throws<InvalidDataException>(assets.Refresh).Message);
        Assert.Throws<InvalidDataException>(() => assets.Move("Item.txt", "../Escaped.txt"));
        File.Delete(At("Copy.txt"));
        File.Delete(At("Copy.txt.meta"));

        using var world = new World();
        var registry = new ComponentRegistry();
        var scene = SceneSerializer.Capture(world, registry, "Main");
        SceneSerializer.Save(At("Main.scene"), scene, registry);
        assets.Refresh();
        var identity = new AssetId(scene.Id);
        Assert.Equal("Main.scene", assets.Resolve(identity, AssetKind.Scene).Path);
        var newIdentity = assets.Duplicate("Main.scene", "Other.scene");
        Assert.NotEqual(identity, newIdentity);
        Assert.Equal(newIdentity.Value, SceneSerializer.Load(At("Other.scene"), registry).Id);
        var meta = JsonNode.Parse(File.ReadAllText(At("Main.scene.meta")))!;
        meta["id"] = Guid.NewGuid();
        File.WriteAllText(At("Main.scene.meta"), meta.ToJsonString());
        Assert.Contains("does not match", Assert.Throws<InvalidDataException>(assets.Refresh).Message);
    }

    [Fact]
    public void RuntimeManifestIsReadOnlyAndCarriesActorReferencesAcrossMoves()
    {
        var controls = Path.Combine(AppContext.BaseDirectory, "ElseContent", "Assets", "Input", "Controls.input");
        File.Copy(controls, At("Controls.input"));
        var assets = new AssetDatabase(Root);
        assets.Refresh();
        var registered = Assert.Single(assets.Entries);

        var registry = new ComponentRegistry(assets);
        registry.Register<ResourceUser>();
        using var world = new World();
        var component = world.CreateGameObject("Resource").AddComponent<ResourceUser>();
        component.Controls = assets.LoadInput(registered.Id);
        component.Unresolved = new AssetReference(new AssetId(Guid.NewGuid()));
        var scene = SceneSerializer.Capture(world, registry, "References");
        assets.Move("Controls.input", "Renamed.input");
        using var copy = SceneSerializer.Instantiate(scene, registry);
        var actual = copy.Objects[0].GetComponent<ResourceUser>()!;
        Assert.Equal(registered.Id, actual.Controls!.Id);
        Assert.Equal(component.Unresolved, actual.Unresolved);
        Assert.Throws<InvalidDataException>(() => actual.Unresolved.Resolve(assets, AssetKind.Input));
        Assert.Throws<InvalidDataException>(() => new AssetReference(registered.Id).Resolve(assets, AssetKind.Scene));

        var other = new AssetDatabase(Root);
        other.ReadSource();
        var wrongRegistry = new ComponentRegistry(other);
        wrongRegistry.Register<ResourceUser>();
        Assert.Throws<InvalidDataException>(() => SceneSerializer.Capture(world, wrongRegistry, "Wrong"));

        File.Delete(At("Renamed.input.meta"));
        var runtime = AssetDatabase.FromManifest(Root, [new(registered.Id, "Renamed.input", AssetKind.Input)]);
        Assert.Throws<InvalidOperationException>(runtime.Refresh);
        Assert.NotNull(runtime.LoadInput(registered.Id));
        Assert.False(File.Exists(At("Renamed.input.meta")));
    }

    public void Dispose() => _directory.Delete(recursive: true);

    public sealed class ResourceUser : Component
    {
        public InputAsset? Controls;
        public AssetReference Unresolved;
    }
}
