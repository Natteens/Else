using System.Numerics;
using System.Text.Json.Serialization;

namespace Else;

/// <summary>A persistent source rectangle whose identity is scoped to its parent image.</summary>
public sealed record SpriteRegion(Guid Id, string Name, PixelRegion Rect)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public float? PivotX { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public float? PivotY { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public float? PixelsPerUnit { get; init; }
    [JsonIgnore] public string SubAsset => $"sprite/{Id:D}";

    public Vector2 GetPivot(TextureImportSettings defaults) => new(PivotX ?? defaults.PivotX, PivotY ?? defaults.PivotY);
    public float GetPixelsPerUnit(TextureImportSettings defaults) => PixelsPerUnit ?? defaults.PixelsPerUnit;
    public Vector2 GetWorldSize(TextureImportSettings defaults) => new Vector2(Rect.Width, Rect.Height) / GetPixelsPerUnit(defaults);

    internal static bool IsSpriteKey(string? key) =>
        key == TextureDescriptor.SpriteKey || key is not null &&
        key.StartsWith("sprite/", StringComparison.Ordinal) &&
        Guid.TryParseExact(key.AsSpan(7), "D", out var id) && id != Guid.Empty &&
        string.Equals(key, $"sprite/{id:D}", StringComparison.Ordinal);

    internal static void Validate(SpriteRegion[]? regions, int width, int height)
    {
        if (regions is null) return;
        if (regions.Length > 65536) throw new InvalidDataException("A texture can have at most 65,536 sprite regions.");
        var ids = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var region in regions)
        {
            if (region is null) throw new InvalidDataException("Sprite region cannot be null.");
            if (region.Id == Guid.Empty || !ids.Add(region.Id))
                throw new InvalidDataException($"Empty or duplicate sprite region ID '{region.Id}'.");
            string name = region.Name;
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name.Any(char.IsControl) ||
                name.Equals("sprite", StringComparison.OrdinalIgnoreCase) || name.Equals("texture", StringComparison.OrdinalIgnoreCase) || !names.Add(name))
                throw new InvalidDataException($"Invalid, reserved or duplicate sprite region name '{name}'.");
            var rect = region.Rect;
            if (rect.X < 0 || rect.Y < 0 || rect.Width <= 0 || rect.Height <= 0 ||
                (long)rect.X + rect.Width > width || (long)rect.Y + rect.Height > height)
                throw new InvalidDataException($"Sprite region '{name}' ({region.Id}) rectangle {rect} does not fit a {width}Ã—{height} image. Edit the region or restore the source image.");
            if (!ValidPivot(region.PivotX) || !ValidPivot(region.PivotY) ||
                region.PixelsPerUnit is { } units && (!float.IsFinite(units) || units <= 0 ||
                    !float.IsFinite(Math.Max(rect.Width, rect.Height) / units)))
                throw new InvalidDataException($"Sprite region '{name}' has an invalid normalized pivot or pixels per unit.");
        }

        static bool ValidPivot(float? value) => value is null || float.IsFinite(value.Value) && value is >= 0 and <= 1;
    }
}

public readonly record struct SpriteGrid(int CellWidth, int CellHeight, string Prefix)
{
    public int X { get; init; }
    public int Y { get; init; }
    public int SpacingX { get; init; }
    public int SpacingY { get; init; }
    public int RightMargin { get; init; }
    public int BottomMargin { get; init; }
}

public sealed class SpriteGridPlan
{
    internal SpriteGridPlan(AssetDatabase owner, AssetId asset, int width, int height, SpriteRegion[] original,
        SpriteRegion[] preserved, SpriteGridCell[] created, SpriteRegion[] removed, PixelRegion[] ambiguities,
        bool replace)
    {
        Owner = owner;
        Asset = asset;
        Width = width;
        Height = height;
        Original = original;
        Preserved = Array.AsReadOnly(preserved);
        Created = Array.AsReadOnly(created);
        Removed = Array.AsReadOnly(removed);
        Ambiguous = Array.AsReadOnly(ambiguities);
        Replace = replace;
    }

    public AssetId Asset { get; }
    public IReadOnlyList<SpriteRegion> Preserved { get; }
    public IReadOnlyList<SpriteGridCell> Created { get; }
    public IReadOnlyList<SpriteRegion> Removed { get; }
    public IReadOnlyList<PixelRegion> Ambiguous { get; }
    public bool Replace { get; }
    internal AssetDatabase Owner { get; }
    internal int Width { get; }
    internal int Height { get; }
    internal SpriteRegion[] Original { get; }
}

public readonly record struct SpriteGridCell(string Name, PixelRegion Rect);
