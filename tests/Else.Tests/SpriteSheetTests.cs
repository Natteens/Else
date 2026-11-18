using System.Text.Json.Nodes;
using Xunit;

namespace Else.Tests;

public sealed class SpriteSheetTests
{
    [Fact]
    public void GridReapplicationKeepsIdentitiesAndLegacyFullSpriteKey()
    {
        using var directory = new Temp();
        var assets = new AssetDatabase(directory.Path);
        assets.Refresh();
        Assert.True(assets.TryGet("Sheet.png", out var entry));
        var plan = assets.PlanSpriteGrid(entry!.Id, new(16, 16, "Run"));
        assets.ApplySpriteGrid(plan);
        var regions = assets.GetSpriteRegions(entry.Id).ToArray();
        Assert.Equal(4, regions.Length);
        Assert.Equal(new PixelRegion(16, 0, 16, 16), regions[1].Rect);
        assets.ApplySpriteGrid(assets.PlanSpriteGrid(entry.Id, new(16,16,"Run")));
        Assert.Equal(regions, assets.GetSpriteRegions(entry.Id));
    }

    [Fact]
    public void EditingMovingAndDuplicatingKeepParentScopedKeys()
    {
        using var temp = new Temp();
        var assets = new AssetDatabase(temp.Path);
        assets.Refresh();
        var id = Assert.Single(assets.Entries).Id;
        Assert.Empty(assets.GetSpriteRegions(id));

        var first = assets.CreateSpriteRegion(id, "First", new(0, 0, 16, 16));
        var second = assets.DuplicateSpriteRegion(id, first.Id, "Second");
        Assert.NotEqual(first.Id, second.Id);
        var edited = first with { Name = "Edited", Rect = new(16, 3, 8, 9), PivotX = .3f, PixelsPerUnit = 12 };
        assets.UpdateSpriteRegion(id, edited);
        assets.ReorderSpriteRegions(id, [second.Id, first.Id]);
        Assert.Equal(first.SubAsset, assets.FindSpriteRegion(id, "edited").SubAsset);
        var settings = assets.GetTextureSettings(id) with { Sampling = TextureSampling.Linear };
        assets.SetTextureSettings(id, settings);
        var sidecar = File.ReadAllBytes(System.IO.Path.Combine(temp.Path, "Sheet.png.meta"));

        Directory.CreateDirectory(System.IO.Path.Combine(temp.Path, "Folder"));
        assets.Refresh();
        assets.Move("Sheet.png", "Renamed.png");
        assets.Move("Renamed.png", "Folder/Renamed.png");
        assets.Move("Folder", "Moved");
        var reopened = new AssetDatabase(temp.Path);
        reopened.ReadSource();
        Assert.Equal("Moved/Renamed.png", new AssetReference(id, first.SubAsset).Resolve(reopened, AssetKind.Texture).Path);
        Assert.Equal(sidecar, File.ReadAllBytes(System.IO.Path.Combine(temp.Path, "Moved", "Renamed.png.meta")));
        Assert.Equal(new[] { second, edited }, reopened.GetSpriteRegions(id));
        var copy = reopened.Duplicate("Moved/Renamed.png", "Copy.png");
        Assert.NotEqual(id, copy);
        Assert.Equal(reopened.GetSpriteRegions(id), reopened.GetSpriteRegions(copy));
        reopened.RemoveSpriteRegion(copy, first.Id);
        Assert.Throws<InvalidDataException>(() => new AssetReference(copy, first.SubAsset).Resolve(reopened, AssetKind.Texture));
        Assert.Equal(id, new AssetReference(id, first.SubAsset).Resolve(reopened, AssetKind.Texture).Id);
    }

    [Fact]
    public void BoundedGridReportsRemovalAndAmbiguousMatchesWithoutWriting()
    {
        using var temp = new Temp();
        var assets = new AssetDatabase(temp.Path);
        assets.Refresh();
        var id = Assert.Single(assets.Entries).Id;
        var manual = assets.CreateSpriteRegion(id, "Manual", new(0, 0, 1, 1));
        var grid = new SpriteGrid(8, 10, "Scan") { X = 2, Y = 3, SpacingX = 3, SpacingY = 2, RightMargin = 2, BottomMargin = 3 };
        var plan = assets.PlanSpriteGrid(id, grid, replace: true);
        Assert.Equal(manual, Assert.Single(plan.Removed));
        Assert.Equal(new[] { new PixelRegion(2, 3, 8, 10), new(13, 3, 8, 10), new(2, 15, 8, 10),
            new(13, 15, 8, 10) }, plan.Created.Select(cell => cell.Rect).ToArray());
        Assert.Single(assets.GetSpriteRegions(id));
        assets.ApplySpriteGrid(plan);
        Assert.Throws<InvalidDataException>(() => new AssetReference(id, manual.SubAsset).Resolve(assets, AssetKind.Texture));
        var first = assets.GetSpriteRegions(id)[0];
        var repeated = assets.PlanSpriteGrid(id, grid, replace: true);
        Assert.Empty(repeated.Created);
        var duplicate = assets.DuplicateSpriteRegion(id, first.Id, "Same rectangle");
        Assert.Throws<InvalidOperationException>(() => assets.ApplySpriteGrid(repeated));
        var ambiguous = assets.PlanSpriteGrid(id, grid, replace: true);
        Assert.Equal(first.Rect, Assert.Single(ambiguous.Ambiguous));
        Assert.DoesNotContain(duplicate, ambiguous.Removed);
        Assert.Throws<InvalidDataException>(() => assets.ApplySpriteGrid(ambiguous));
    }

    [Theory]
    [InlineData("overflow")]
    [InlineData("negative")]
    [InlineData("zero")]
    [InlineData("too big")]
    [InlineData("name")]
    [InlineData("pivot")]
    [InlineData("units")]
    public void InvalidAuthoringLeavesTheOriginalSidecar(string fault)
    {
        using var temp = new Temp();
        var assets = new AssetDatabase(temp.Path);
        assets.Refresh();
        var id = Assert.Single(assets.Entries).Id;
        var region = assets.CreateSpriteRegion(id, "Okay", new(0, 0, 16, 16));
        var invalid = fault switch
        {
            "overflow" => region with { Rect = new(int.MaxValue, 0, 16, 16) },
            "negative" => region with { Rect = new(-1, 0, 16, 16) },
            "zero" => region with { Rect = new(0, 0, 0, 16) },
            "too big" => region with { Rect = new(17, 0, 16, 16) },
            "name" => region with { Name = "sprite" },
            "pivot" => region with { PivotY = float.NaN },
            _ => region with { PixelsPerUnit = 0 }
        };
        string path = System.IO.Path.Combine(temp.Path, "Sheet.png.meta");
        var original = File.ReadAllBytes(path);
        Assert.Throws<InvalidDataException>(() => assets.UpdateSpriteRegion(id, invalid));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void PrepareReusesValidatedPngForMetadataEditsAndKeepsManifestWhenImageShrinks()
    {
        using var temp = new Temp();
        string assetRoot = System.IO.Path.Combine(temp.Path, "Assets");
        Directory.CreateDirectory(assetRoot);
        string source = System.IO.Path.Combine(assetRoot, "Sheet.png");
        File.Move(System.IO.Path.Combine(temp.Path, "Sheet.png"), source);
        using (var world = new World())
            SceneSerializer.Save(System.IO.Path.Combine(assetRoot, "Main.scene"),
                SceneSerializer.Capture(world, new ComponentRegistry(), "Sheet project"), new ComponentRegistry());

        string input = System.IO.Path.Combine(assetRoot, "Controls.input");
        File.Copy(System.IO.Path.Combine(AppContext.BaseDirectory, "ElseContent", "Assets", "Input", "Controls.input"), input);
        var assets = new AssetDatabase(assetRoot);
        assets.Refresh();
        assets.TryGet("Main.scene", out var scene);
        assets.TryGet("Controls.input", out var controls);
        assets.TryGet("Sheet.png", out var sheet);
        var project = new GameProject { Version = 1, Name = "Sheet", StartupScene = scene!.Id, AssetRoot = "Assets",
            Input = controls!.Id, InputNamespace = "SheetGame" };
        var region = assets.CreateSpriteRegion(sheet!.Id, "Region", new(16, 0, 16, 16));
        string output = System.IO.Path.Combine(temp.Path, "Build");
        ProjectBuild.Prepare(project, assets, output);
        string manifest = System.IO.Path.Combine(output, "Runtime", "Project.runtime.json");
        string inputs = System.IO.Path.Combine(output, "Input.g.cs");
        var generated = File.ReadAllBytes(inputs);
        var generatedStamp = File.GetLastWriteTimeUtc(inputs);
        string artifact = Assert.Single(Directory.GetFiles(System.IO.Path.Combine(output, "ImportCache"), "*.png"));
        var stamp = File.GetLastWriteTimeUtc(artifact);
        assets.UpdateSpriteRegion(sheet.Id, region with { Name = "Renamed", PivotY = .2f });
        ProjectBuild.Prepare(project, assets, output);
        var imported = AssetFiles.Read<RuntimeProject>(manifest).Textures!.Single().Descriptor.Sprites!.Single();
        Assert.Equal("Renamed", imported.Name);
        Assert.Equal(region.Id, imported.Id);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(artifact));
        Assert.Equal(generated, File.ReadAllBytes(inputs));
        Assert.Equal(generatedStamp, File.GetLastWriteTimeUtc(inputs));
        var pixels = new byte[32 * (32 * 4 + 1)];
        pixels[1] = 140;
        var editedPng = TextureImportTests.MakePng(32, 6, pixels, height: 32);
        File.WriteAllBytes(source, editedPng);
        ProjectBuild.Prepare(project, assets, output);
        Assert.Equal(2, Directory.GetFiles(System.IO.Path.Combine(output, "ImportCache"), "*.png").Length);
        var runtimeImage = System.IO.Path.Combine(output, "Runtime", "Assets", "Sheet.png");
        Assert.Equal(editedPng, File.ReadAllBytes(runtimeImage));
        var lastValid = File.ReadAllBytes(manifest);

        File.WriteAllBytes(source, TextureImportTests.MakePng(1, 6, [0, 10, 20, 30, 255]));
        Assert.Contains("restore the source image", Assert.Throws<InvalidDataException>(() =>
            ProjectBuild.Prepare(project, assets, output)).Message);
        Assert.Equal(lastValid, File.ReadAllBytes(manifest));
        Assert.Equal(editedPng, File.ReadAllBytes(runtimeImage));
        Assert.Equal(region.Id, Assert.Single(assets.GetSpriteRegions(sheet.Id)).Id);
    }

    [Fact]
    public void SourceScanRejectsDuplicateIdsAndMalformedRectangle()
    {
        using var temp = new Temp();
        var assets = new AssetDatabase(temp.Path);
        assets.Refresh();
        var id = Assert.Single(assets.Entries).Id;
        var region = assets.CreateSpriteRegion(id, "Region", new(0, 0, 16, 16));
        assets.DuplicateSpriteRegion(id, region.Id, "Copy");
        string path = System.IO.Path.Combine(temp.Path, "Sheet.png.meta");
        var document = JsonNode.Parse(File.ReadAllText(path))!;
        var sprites = document["sprites"]!.AsArray();
        sprites[1]!["id"] = region.Id.ToString();
        File.WriteAllText(path, document.ToJsonString());
        Assert.Contains("duplicate", Assert.Throws<InvalidDataException>(assets.ReadSource).Message);
        sprites.RemoveAt(1);
        sprites[0]!["rect"]!.AsObject().Remove("x");
        File.WriteAllText(path, document.ToJsonString());
        Assert.Throws<InvalidDataException>(assets.ReadSource);
    }

    private sealed class Temp : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("else-sheet-");
        public string Path => _directory.FullName;
        public Temp() => File.Copy(System.IO.Path.Combine(AppContext.BaseDirectory, "ElseContent", "Assets", "Art", "Player.png"),
            System.IO.Path.Combine(Path, "Sheet.png"));
        public void Dispose() => _directory.Delete(recursive: true);
    }
}
