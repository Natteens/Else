using System.Text.Json;
using Else.Editor;
using Xunit;

namespace Else.Tests;

public sealed class SceneAuthoringTests
{
    [Fact]
    public void SandboxEditsRoundTripThroughRuntimeSceneFormat()
    {
        using var fixture = new SandboxCopy();
        using var project = fixture.Open();
        var doc = project.Document;
        var initial = doc.Data;
        var player = initial.Objects.Single(obj => obj.Name == "Player");
        var movement = player.Components[0];
        var sprite = player.Components[1];
        var speed = Member(project, movement, "Speed");
        var resource = Member(project, sprite, "Sprite");
        var texture = project.Assets.Single(entry => entry.Path == "Art/Player.png");
        var input = project.Assets.Single(entry => entry.Kind == AssetKind.Input);
        doc.Transform(player.Id, new() { Position = [4, -3, 0], Rotation = player.Transform.Rotation, Scale = player.Transform.Scale });
        doc.SetValue(player.Id, movement.Id, speed, JsonSerializer.SerializeToElement(6.25f));
        doc.SetValue(player.Id, sprite.Id, resource, JsonSerializer.SerializeToElement<object?>(null));
        Assert.Throws<InvalidDataException>(() => doc.SetValue(player.Id, sprite.Id, resource,
            JsonSerializer.SerializeToElement(new { asset = input.Id, subAsset = "sprite" })));
        var assigned = JsonSerializer.SerializeToElement(new { asset = texture.Id, subAsset = "sprite" });
        doc.SetValue(player.Id, sprite.Id, resource, assigned);
        Assert.True(doc.Undo());
        Assert.Equal(JsonValueKind.Null, doc.Data.Objects[0].Components[1].Values["Sprite"].ValueKind);
        Assert.True(doc.Redo());
        Assert.True(JsonElement.DeepEquals(assigned, doc.Data.Objects[0].Components[1].Values["Sprite"]));
        var created = doc.Create();
        doc.Rename(created, "Saved object");
        doc.Save();
        Assert.False(doc.Dirty);
        Assert.True(doc.Undo());
        Assert.True(doc.Dirty);
        Assert.True(doc.Redo());
        Assert.False(doc.Dirty);

        using var reopened = fixture.Open();
        var restored = reopened.Document.Data;
        Assert.Equal(initial.Id, restored.Id);
        Assert.Equal(initial.Objects.Select(obj => obj.Id).Append(created), restored.Objects.Select(obj => obj.Id));
        Assert.Equal("Saved object", restored.Objects[^1].Name);
        Assert.Equal(new[] { 4f, -3f, 0f }, restored.Objects[0].Transform.Position);
        Assert.Equal(player.Components.Select(item => item.Id), restored.Objects[0].Components.Select(item => item.Id));
        Assert.Equal(6.25f, restored.Objects[0].Components[0].Values["Speed"].GetSingle());
        Assert.True(JsonElement.DeepEquals(assigned, restored.Objects[0].Components[1].Values["Sprite"]));

        var registry = new ComponentRegistry(reopened.Database);
        registry.RegisterGraphics();
        registry.Discover(typeof(Sandbox.PlayerController).Assembly);
        var runtimeScene = SceneSerializer.Load(reopened.Document.Path, registry);
        Assert.Equal(initial.Id, runtimeScene.Id);
        Assert.Single(reopened.Sprites);
    }

    [Fact]
    public void TreeAndComponentCommandsAreAtomicAndPreserveIdentityAcrossHistory()
    {
        using var fixture = new SandboxCopy();
        using var project = fixture.Open();
        var doc = project.Document;
        var state = doc.Data;
        var parent = doc.Create();
        var child = doc.Create(parent);
        var beforeCycle = doc.Data;
        Assert.Throws<InvalidDataException>(() => doc.Reparent(parent, child));
        Assert.Same(beforeCycle, doc.Data);
        Assert.Throws<InvalidDataException>(() => doc.Rename(child, " "));
        Assert.Same(beforeCycle, doc.Data);
        doc.Activate(child, false);
        doc.Reparent(child, null);
        Assert.True(doc.Undo());
        Assert.Equal(parent, Object(child).Parent);
        Assert.False(Object(child).Active);
        Assert.True(doc.Undo());
        Assert.True(Object(child).Active);
        Assert.True(doc.Redo());
        doc.AddComponent(child, "Else.SpriteRenderer");
        Assert.False(doc.CanRedo);
        var added = Assert.Single(Object(child).Components);
        Assert.Empty(added.Values);
        doc.EnableComponent(child, added.Id, false);
        doc.Delete(parent);
        Assert.DoesNotContain(doc.Data.Objects, obj => obj.Id == child);
        Assert.True(doc.Undo());
        Assert.Equal(added.Id, Assert.Single(Object(child).Components).Id);
        Assert.False(Assert.Single(Object(child).Components).Enabled);
        Assert.True(doc.Undo());
        Assert.True(Assert.Single(Object(child).Components).Enabled);
        doc.RemoveComponent(child, added.Id);
        Assert.Empty(Object(child).Components);
        Assert.True(doc.Undo());
        Assert.Equal(added.Id, Assert.Single(Object(child).Components).Id);
        while (doc.Undo()) { }
        Assert.Same(state, doc.Data);
        Assert.False(doc.Dirty);

        ObjectData Object(Guid id) => doc.Data.Objects.Single(obj => obj.Id == id);
    }

    [Fact]
    public void ReferencedObjectsMustBeClearedBeforeDeletionAndUndoRestoresReference()
    {
        using var fixture = new SandboxCopy();
        using var project = fixture.Open();
        var doc = project.Document;
        var player = doc.Data.Objects[0];
        var reset = doc.Data.Objects[1];
        var move = player.Components[0];
        var reference = Member(project, move, "ResetPoint");
        Assert.Throws<InvalidDataException>(() => doc.Delete(reset.Id));
        Assert.False(doc.CanUndo);
        Assert.Throws<InvalidDataException>(() => doc.SetValue(player.Id, move.Id, reference, JsonSerializer.SerializeToElement(Guid.NewGuid())));
        doc.SetValue(player.Id, move.Id, reference, JsonSerializer.SerializeToElement<object?>(null));
        doc.Delete(reset.Id);
        Assert.True(doc.Undo());
        Assert.True(doc.Undo());
        Assert.Equal(reset.Id, doc.Data.Objects[0].Components[0].Values["ResetPoint"].GetGuid());
        Assert.False(doc.Dirty);
    }

    [Fact]
    public void ConflictAndSaveAsUseSeparateSceneIdentityAndPreservePreviousFile()
    {
        using var fixture = new SandboxCopy();
        using var project = fixture.Open();
        var doc = project.Document;
        var original = doc.Data.Id;
        var player = doc.Data.Objects[0].Id;
        doc.Rename(player, "Changed");
        File.AppendAllText(doc.Path, "\n");
        var external = File.ReadAllBytes(doc.Path);
        Assert.Throws<SceneConflictException>(() => doc.Save());
        Assert.Equal(external, File.ReadAllBytes(doc.Path));
        Assert.True(doc.Dirty);
        var originalPath = doc.Path;
        Assert.Throws<IOException>(() => doc.SaveAs(originalPath));
        Assert.Equal(external, File.ReadAllBytes(originalPath));
        var newPath = Path.Combine(Path.GetDirectoryName(originalPath)!, "Copy.scene");
        doc.SaveAs(newPath);
        Assert.NotEqual(original, doc.Data.Id);
        Assert.Equal(doc.Asset.Value, doc.Data.Id);
        Assert.Equal(player, doc.Data.Objects[0].Id);
        Assert.False(doc.Dirty);
        using var copy = fixture.Open(doc.Asset);
        Assert.Equal(doc.Id, copy.Document.Id);
        Assert.Equal("Changed", copy.Document.Data.Objects[0].Name);
        Assert.Equal(external, File.ReadAllBytes(originalPath));
        Assert.True(doc.Undo());
        Assert.NotEqual(original, doc.Id);
        Assert.True(doc.Dirty);
        Assert.True(doc.Redo());
        Assert.False(doc.Dirty);
    }

    [Fact]
    public void SavePreservesOpaqueValuesAndUnresolvedAssets()
    {
        using var fixture = new SandboxCopy();
        using var source = fixture.Open();
        var sourceData = source.Document.Data;
        var player = sourceData.Objects[0];
        var unknown = player.Components[0] with
        {
            Type = "OtherPlugin.Missing",
            Values = new() { ["Opaque"] = JsonSerializer.SerializeToElement(new { version = 42 }) }
        };
        var unresolved = JsonSerializer.SerializeToElement(new { asset = Guid.NewGuid(), subAsset = "sprite" });
        var sprite = player.Components[1] with { Values = new() { ["Sprite"] = unresolved } };
        SceneSerializer.WriteAuthored(source.Document.Path, sourceData with
        {
            Objects = [player with { Components = [unknown, sprite] }, .. sourceData.Objects.Skip(1)]
        });
        using var project = fixture.Open();
        Assert.Null(project.Metadata(unknown));
        Assert.NotEmpty(project.Diagnostics);
        project.Document.Rename(player.Id, "Renamed");
        project.Document.Save();
        using var reopened = fixture.Open();
        var restored = reopened.Document.Data.Objects[0];
        Assert.Equal(unknown.Type, restored.Components[0].Type);
        Assert.True(JsonElement.DeepEquals(unknown.Values["Opaque"], restored.Components[0].Values["Opaque"]));
        Assert.True(JsonElement.DeepEquals(unresolved, restored.Components[1].Values["Sprite"]));
    }

    [Fact]
    public void ChangedSidecarPreventsSaveEvenWithExplicitOverwrite()
    {
        using var fixture = new SandboxCopy();
        using var project = fixture.Open();
        var doc = project.Document;
        var baseline = File.ReadAllBytes(doc.Path);
        doc.Rename(doc.Data.Objects[0].Id, "Unsaved");
        File.WriteAllText(doc.Path + ".meta", JsonSerializer.Serialize(new { version = 1, id = Guid.NewGuid() }));
        Assert.Throws<InvalidDataException>(() => doc.Save(overwrite: true));
        Assert.Equal(baseline, File.ReadAllBytes(doc.Path));
        Assert.True(doc.Dirty);
    }

    [Fact]
    public void PresentationNamesAndFiniteInputAreValidated()
    {
        Assert.Equal("Sprite Renderer", EditorWindow.DisplayName("SpriteRenderer"));
        Assert.Equal("Max Health", EditorWindow.DisplayName("MaxHealth"));
        Assert.Equal("Jump Force", EditorWindow.DisplayName("_jumpForce"));
        Assert.Equal(new[] { 1.25f, -2f, 3f }, EditorWindow.ParseFloats("1.25, -2, 3", 3));
        Assert.Throws<FormatException>(() => EditorWindow.ParseFloats("NaN, 2, 3", 3));
        Assert.Throws<FormatException>(() => EditorWindow.ParseFloats("1, 2", 3));
    }

    private static SerializedMember Member(EditorProject project, ComponentData component, string key) =>
        Assert.Single(project.Metadata(component)!.Members, member => member.Name == key);

    private sealed class SandboxCopy : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("else-editor-author-");
        private readonly string _project;

        public SandboxCopy()
        {
            string source = EditorPrototypeTests.FindSandbox();
            _project = Path.Combine(_directory.FullName, "Else.Sandbox.elseproject");
            File.Copy(Path.Combine(source, "Else.Sandbox.elseproject"), _project);
            foreach (var file in Directory.EnumerateFiles(Path.Combine(source, "Assets"), "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(_directory.FullName, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination);
            }
        }

        public EditorProject Open(AssetId? scene = null) =>
            EditorProject.Open(_project, typeof(Sandbox.PlayerController).Assembly.Location, scene: scene);

        public void Dispose() => _directory.Delete(recursive: true);
    }
}
