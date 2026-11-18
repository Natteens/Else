using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Else.Editor;

internal static class EditorIcons
{
    private static readonly Dictionary<string, Geometry> Glyphs = new Dictionary<string, string>
    {
        ["object"] = "M 1 5 L 8 1 L 15 5 L 15 12 L 8 16 L 1 12 Z M 3 6 L 8 9 L 13 6 L 8 8 Z",
        ["scene"] = "M 1 2 H 15 V 14 H 1 Z M 3 4 V 12 H 13 V 4 Z",
        ["folder"] = EditorUI.FolderIcon,
        ["script"] = "M 2 1 H 10 L 14 5 V 15 H 2 Z M 5 7 V 9 H 11 V 7 Z M 5 11 V 13 H 11 V 11 Z",
        ["camera"] = "M 1 4 H 10 V 7 L 15 4 V 12 L 10 9 V 12 H 1 Z",
        ["texture"] = "M 1 2 H 15 V 14 H 1 Z M 3 12 H 13 L 9 6 L 6 10 L 5 8 Z",
        ["sprite"] = "M 8 0 L 16 8 L 8 16 L 0 8 Z M 8 4 L 4 8 L 8 12 L 12 8 Z",
        ["component"] = "M 2 3 H 6 L 8 1 L 10 3 H 14 V 14 H 2 Z M 5 7 V 10 H 11 V 7 Z",
        ["heart"] = "M 8 15 L 1 8 Q -1 3 4 2 Q 7 2 8 5 Q 9 2 12 2 Q 17 3 15 8 Z",
        ["save"] = "M 1 1 H 12 L 15 4 V 15 H 1 Z M 4 2 V 6 H 11 V 2 Z M 4 9 V 13 H 12 V 9 Z"
    }.ToDictionary(pair => pair.Key, pair => Geometry.Parse(pair.Value), StringComparer.OrdinalIgnoreCase);

    public static Control Label(string key, string text) => new StackPanel
    {
        Orientation = Orientation.Horizontal, Spacing = 6,
        Children = { new PathIcon { Data = Glyphs.GetValueOrDefault(key) ?? Glyphs["component"], Width = 13, Height = 13 },
            EditorUI.Label(text) }
    };

    public static string Component(ComponentMetadata? metadata)
    {
        var type = metadata?.ClrType;
        if (type == typeof(Camera2D)) return "camera";
        if (type == typeof(SpriteRenderer)) return "sprite";
        return type?.GetCustomAttributesData().FirstOrDefault(attr => attr.AttributeType == typeof(ComponentIconAttribute))
            ?.ConstructorArguments.FirstOrDefault().Value as string ?? "component";
    }

    public static string Asset(AssetKind kind) => kind switch
    {
        AssetKind.Directory => "folder", AssetKind.Scene => "scene", AssetKind.Texture => "texture", _ => "script"
    };
}
