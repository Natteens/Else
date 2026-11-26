using Xunit;

namespace Else.Tests;

public sealed class PrefabTests
{
    [Fact]
    public void CaptureRejectsReferencesOutsideHierarchy()
    {
        var registry = new ComponentRegistry();
        registry.Register<Links>("Test.Links");
        using var world = new World();
        var root = world.CreateGameObject("Root");
        root.AddComponent<Links>().Object = world.CreateGameObject("Outside");
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.prefab");
        Assert.Contains("outside the captured scene", Assert.Throws<InvalidDataException>(() =>
            PrefabSerializer.Save(path, new AssetId(Guid.NewGuid()), root, registry)).ToString());
    }

    [Fact]
    public void FailedLifecycleActivationRollsBackStagedObjects()
    {
        var registry = new ComponentRegistry();
        registry.Register<FailingAwake>("Test.FailingAwake");
        using var source = new World();
        var root = source.CreateGameObject("Root");
        root.AddComponent<FailingAwake>();
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.prefab");
        try
        {
            PrefabSerializer.Save(path, new AssetId(Guid.NewGuid()), root, registry);
            var prefab = PrefabSerializer.Load(path, registry);
            using var target = new World();
            FailingAwake.ShouldFail = true;
            try { Assert.Throws<InvalidOperationException>(() => prefab.Instantiate(target, registry)); }
            finally { FailingAwake.ShouldFail = false; }
            Assert.Empty(target.Objects);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void AssetDatabaseCreatesAndIndexesPrefabAssets()
    {
        var rootPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(rootPath, "Prefabs"));
        var registry = new ComponentRegistry();
        registry.Register<Links>("Test.Links");
        using var world = new World();
        var root = world.CreateGameObject("Root");
        root.AddComponent<Links>();
        try
        {
            var assets = new AssetDatabase(rootPath);
            assets.Refresh();
            var id = assets.CreatePrefab("Prefabs/Root.prefab", root, registry);
            assets.ReadSource();
            Assert.Equal(AssetKind.Prefab, assets.Resolve(id, AssetKind.Prefab).Kind);
            Assert.Equal(id, assets.LoadPrefab(id, registry).Id);
        }
        finally { Directory.Delete(rootPath, recursive: true); }
    }

    [Fact]
    public void InstancesRemapTypedReferencesAndPreserveSnapshotProvenance()
    {
        var registry = new ComponentRegistry();
        registry.Register<Links>("Test.Links");
        using var source = new World();
        var root = source.CreateGameObject("Root");
        var child = source.CreateGameObject("Child");
        child.Transform.Parent = root.Transform;
        var rootLinks = root.AddComponent<Links>();
        var childLinks = child.AddComponent<Links>();
        rootLinks.Object = child;
        rootLinks.ComponentReference = childLinks;
        rootLinks.Text = child.PersistentId.ToString("D");
        rootLinks.Asset = new AssetReference(new AssetId(Guid.NewGuid()), "sample/resource");
        rootLinks.Components = [childLinks];
        rootLinks.Nested = new LinkValue { Object = child, Component = childLinks };

        string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.prefab");
        try
        {
            var assetId = new AssetId(Guid.NewGuid());
            PrefabSerializer.Save(path, assetId, root, registry);
            var prefab = PrefabSerializer.Load(path, registry);
            using var world = new World();
            var first = prefab.Instantiate(world, registry);
            var second = prefab.Instantiate(world, registry);
            var firstChild = first.Transform.Children[0].Owner;
            var firstLinks = first.GetComponent<Links>()!;
            Assert.NotEqual(first.PersistentId, root.PersistentId);
            Assert.NotEqual(first.PersistentId, second.PersistentId);
            Assert.NotEqual(firstLinks.PersistentId, second.GetComponent<Links>()!.PersistentId);
            Assert.Same(firstChild, firstLinks.Object);
            Assert.Same(firstChild.GetComponent<Links>(), firstLinks.ComponentReference);
            Assert.Same(firstChild.GetComponent<Links>(), firstLinks.Components[0]);
            Assert.Same(firstChild, firstLinks.Nested.Object);
            Assert.Same(firstChild.GetComponent<Links>(), firstLinks.Nested.Component);
            Assert.Equal(rootLinks.Text, firstLinks.Text);
            Assert.Equal(rootLinks.Asset, firstLinks.Asset);
            Assert.NotSame(second.Transform.Children[0].Owner, firstLinks.Object);

            first.Transform.Position = new System.Numerics.Vector3(9, 0, 0);
            var scene = SceneSerializer.Capture(world, registry, "Prefab snapshot");
            string scenePath = path + ".scene";
            SceneSerializer.Save(scenePath, scene, registry);
            File.Delete(path);
            using var restored = SceneSerializer.Instantiate(SceneSerializer.Load(scenePath, registry), registry);
            var restoredFirst = restored.Objects.Single(obj => obj.Name == "Root" && obj.Transform.Position.X == 9);
            Assert.Same(restoredFirst.Transform.Children[0].Owner, restoredFirst.GetComponent<Links>()!.Object);
            Assert.Equal(assetId, restoredFirst.PrefabOrigin!.SourceAsset);
            Assert.Equal(root.PersistentId, restoredFirst.PrefabOrigin.SourceObjectId);
            Assert.Equal(prefab.Fingerprint, restoredFirst.PrefabOrigin.SourceFingerprint);
            File.Delete(scenePath);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    public sealed class Links : Component
    {
        public GameObject? Object;
        public Component? ComponentReference;
        public string Text = "";
        public AssetReference Asset;
        public Component[] Components = [];
        public LinkValue Nested;
    }

    [SerializableValue]
    public struct LinkValue
    {
        public GameObject? Object;
        public Component? Component;
    }

    public sealed class FailingAwake : Component
    {
        internal static bool ShouldFail;
        private void Awake() { if (ShouldFail) throw new InvalidOperationException("expected activation failure"); }
    }
}
