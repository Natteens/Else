using Else;
using System.Globalization;

try
{
    if (args.Length < 2)
        throw new ArgumentException("Use refresh <project>, prepare <project> <output>, sprites <project> <image>, slice <project> <image> <width> <height> <prefix> [options], or aseprite <project> <source file>.");

    string projectPath = Path.GetFullPath(args[1]);
    var project = GameProject.Load(projectPath);
    var assets = project.OpenAssets(projectPath);
    if (args is ["refresh", _])
    {
        assets.Refresh();
        return 0;
    }
    if (args[0] is "sprites" or "slice")
    {
        EditSprites(args, assets);
        return 0;
    }
    if (args is ["aseprite", _, _])
    {
        ImportAseprite(args, assets);
        return 0;
    }
    if (args is not ["prepare", _, var destination])
        throw new ArgumentException("Expected refresh or prepare.");

    ProjectBuild.Prepare(project, assets, destination);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"ELSEPROJECT: {error.Message}");
    return 1;
}


static void ImportAseprite(string[] arguments, AssetDatabase assets)
{
    assets.ReadSource();
    if (!assets.TryGet(arguments[2], out var entry) || entry!.Kind != AssetKind.Source)
        throw new ArgumentException($"'{arguments[2]}' is not an indexed source file.");
    var result = Else.Aseprite.AsepriteImporter.Import(assets.GetPath(entry.Id, AssetKind.Source), Path.GetDirectoryName(assets.GetPath(entry.Id, AssetKind.Source))!);
    assets.Refresh();
    Console.WriteLine($"Sheet {result.SheetPath} ({result.Regions.Count} regions)");
    foreach (var clip in result.Clips) Console.WriteLine($"Clip {clip}");
    foreach (var stale in result.StaleClips) Console.WriteLine($"Stale, not deleted: {stale}");
}

static void EditSprites(string[] arguments, AssetDatabase assets)
{
    if (arguments.Length < 3)
        throw new ArgumentException("Specify an image path relative to the project's asset root.");
    assets.ReadSource();
    if (!assets.TryGet(arguments[2], out var entry) || entry!.Kind != AssetKind.Texture)
        throw new ArgumentException($"'{arguments[2]}' is not an indexed texture.");
    if (arguments is ["sprites", _, _])
    {
        foreach (var region in assets.GetSpriteRegions(entry.Id))
            Console.WriteLine($"{region.SubAsset}  {region.Name}  {region.Rect.X},{region.Rect.Y},{region.Rect.Width},{region.Rect.Height}");
        return;
    }
    if (arguments[0] != "slice" || arguments.Length < 6)
        throw new ArgumentException("Use slice <project> <image> <width> <height> <prefix> [--offset x y] [--spacing x y] [--margin right bottom] [--replace] [--apply].");

    int ReadNumber(int index) => index < arguments.Length && int.TryParse(arguments[index], NumberStyles.None,
        CultureInfo.InvariantCulture, out int value) ? value : throw new ArgumentException("Expected a nonnegative grid integer.");

    var grid = new SpriteGrid(ReadNumber(3), ReadNumber(4), arguments[5]);
    bool replace = false, apply = false;
    var seen = new HashSet<string>(StringComparer.Ordinal);
    for (int i = 6; i < arguments.Length; i++)
    {
        string option = arguments[i];
        if (!seen.Add(option)) throw new ArgumentException($"Repeated option '{option}'.");
        switch (option)
        {
            case "--replace": replace = true; break;
            case "--apply": apply = true; break;
            case "--offset": grid = grid with { X = ReadNumber(++i), Y = ReadNumber(++i) }; break;
            case "--spacing": grid = grid with { SpacingX = ReadNumber(++i), SpacingY = ReadNumber(++i) }; break;
            case "--margin": grid = grid with { RightMargin = ReadNumber(++i), BottomMargin = ReadNumber(++i) }; break;
            default: throw new ArgumentException($"Unknown option '{option}'.");
        }
    }

    var plan = assets.PlanSpriteGrid(entry.Id, grid, replace);
    Console.WriteLine($"Preserved {plan.Preserved.Count}; new {plan.Created.Count}; removed {plan.Removed.Count}; ambiguous {plan.Ambiguous.Count}.");
    foreach (var cell in plan.Created) Console.WriteLine($"+ {cell.Name} {cell.Rect}");
    foreach (var region in plan.Removed) Console.WriteLine($"- {region.Name} {region.SubAsset}");
    foreach (var rectangle in plan.Ambiguous) Console.WriteLine($"? {rectangle}");
    if (apply) assets.ApplySpriteGrid(plan);
}
