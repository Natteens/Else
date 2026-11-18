using System.Reflection;

namespace Else;

/// <summary>Editable project settings and their portable content references.</summary>
public sealed class GameProject
{
    public required int Version { get; init; }
    public required string Name { get; init; }
    public required string AssetRoot { get; init; }
    public required AssetId StartupScene { get; init; }
    public AssetId? Input { get; init; }
    public string? InputNamespace { get; init; }
    public ApplicationSettings Settings { get; init; } = new();

    public static GameProject Load(string path)
    {
        var project = AssetFiles.Read<GameProject>(path);
        project.Validate(path);
        return project;
    }

    public AssetDatabase OpenAssets(string projectPath) =>
        new(AssetFiles.FromRoot(Path.GetDirectoryName(Path.GetFullPath(projectPath))!, AssetRoot));

    internal void Validate(string path)
    {
        if (Version != 1 || string.IsNullOrWhiteSpace(Name) || StartupScene.IsEmpty || Settings is null ||
            Input is { IsEmpty: true } ||
            Input is not null && (InputNamespace is null || !InputNamespace.Split('.').All(InputAsset.IsIdentifier)))
            throw new InvalidDataException($"'{path}': invalid version, name, startup scene, input namespace or settings.");
        AssetFiles.Normalize(AssetRoot);
        Settings.Validate();
    }

    internal void ValidateAssets(AssetDatabase assets)
    {
        assets.Resolve(StartupScene, AssetKind.Scene);
        if (Input is { } input)
            assets.Resolve(input, AssetKind.Input);
    }
}

internal sealed record ImportedTexture(AssetId Id, TextureDescriptor Descriptor,
    string Texture = TextureDescriptor.TextureKey, string Sprite = TextureDescriptor.SpriteKey);

internal sealed record RuntimeProject(GameProject Project, AssetEntry[] Entries, ImportedTexture[]? Textures = null)
{
    public static (ApplicationSettings Settings, IGame Game) Prepare(string path, Assembly[] assemblies)
    {
        GameProject project;
        AssetDatabase assets;
        if (Path.GetExtension(path).Equals(".elseproject", StringComparison.OrdinalIgnoreCase))
        {
            project = GameProject.Load(path);
            assets = project.OpenAssets(path);
            assets.ReadSource();
        }
        else
        {
            var manifest = AssetFiles.Read<RuntimeProject>(path);
            project = manifest.Project ?? throw new InvalidDataException($"'{path}': missing project settings.");
            project.Validate(path);
            var root = AssetFiles.FromRoot(Path.GetDirectoryName(Path.GetFullPath(path))!, project.AssetRoot);
            assets = AssetDatabase.FromManifest(root, manifest.Entries ?? throw new InvalidDataException($"'{path}': missing asset entries."), manifest.Textures);
        }

        project.ValidateAssets(assets);
        var registry = new ComponentRegistry(assets);
        registry.RegisterGraphics();
        registry.RegisterPhysics();
        registry.RegisterAnimation();
        registry.Discover(assemblies);
        InputAsset? controls = project.Input is { } input ? assets.LoadInput(input) : null;
        var scene = SceneSerializer.Load(assets.GetPath(project.StartupScene, AssetKind.Scene), registry);
        if (scene.Id != project.StartupScene.Value)
            throw new InvalidDataException($"Startup scene '{scene.Name}' and project asset identity disagree.");
        return (project.Settings, new ProjectGame(scene, registry, controls));
    }

    private sealed class ProjectGame(SceneAsset scene, ComponentRegistry registry, InputAsset? controls) : IGame
    {
        public void Initialize(World world, InputContext input)
        {
            if (controls is not null)
                input.Load(controls, controls.Id);
            SceneSerializer.InstantiateInto(world, scene, registry);
        }

        public void Update(FrameTime time) { }
        public void Shutdown() { }
    }
}
