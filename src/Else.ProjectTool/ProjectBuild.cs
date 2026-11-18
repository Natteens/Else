using System.Text;

namespace Else;

internal static class ProjectBuild
{
    internal static void Prepare(GameProject project, AssetDatabase assets, string destination)
    {
        assets.ReadSource();
        project.ValidateAssets(assets);
        Directory.CreateDirectory(destination);
        var built = new GameProject
        {
            Version = project.Version, Name = project.Name, AssetRoot = "Assets", StartupScene = project.StartupScene,
            Input = project.Input, InputNamespace = project.InputNamespace, Settings = project.Settings
        };
        var entries = assets.RuntimeEntries();
        var runtime = Path.Combine(destination, "Runtime");
        Directory.CreateDirectory(runtime);
        var imports = new Dictionary<AssetId, (string Artifact, TextureDescriptor Descriptor)>();
        foreach (var entry in entries)
            if (entry.Kind == AssetKind.Texture)
                imports.Add(entry.Id, TextureImporter.Import(assets.GetPath(entry.Id, entry.Kind),
                    assets.GetTextureSettings(entry.Id), Path.Combine(destination, "ImportCache"), assets.RegionList(entry.Id)));
        string source = project.Input is { } input ? InputSource.Generate(project.InputNamespace!, assets.LoadInput(input)) : "";
        foreach (var entry in entries)
        {
            string from = assets.GetPath(entry.Id, entry.Kind);
            string to = Path.Combine(runtime, "Assets", entry.Path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            byte[] content = File.ReadAllBytes(imports.TryGetValue(entry.Id, out var imported) ? imported.Artifact : from);
            AssetFiles.WriteBytes(to, content);
        }
        AssetFiles.Write(Path.Combine(runtime, "Project.runtime.json"), new RuntimeProject(built, entries,
            imports.Select(pair => new ImportedTexture(pair.Key, pair.Value.Descriptor)).ToArray()));
        string paths = "Project.runtime.json\n" + string.Concat(entries.Select(entry => $"Assets/{entry.Path}\n"));
        AssetFiles.WriteBytes(Path.Combine(destination, "RuntimePaths.txt"), Encoding.UTF8.GetBytes(paths));
        AssetFiles.WriteBytes(Path.Combine(destination, "Input.g.cs"), Encoding.UTF8.GetBytes(source));
    }
}
