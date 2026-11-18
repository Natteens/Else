using System.Text.Json;
using System.Text.Json.Nodes;

namespace Else;

public sealed partial class AssetDatabase
{
    private Dictionary<AssetId, SpriteRegion[]> _spriteRegions = [];

    public IReadOnlyList<SpriteRegion> GetSpriteRegions(AssetId id)
    {
        Resolve(id, AssetKind.Texture);
        return Array.AsReadOnly(RegionList(id));
    }

    internal SpriteRegion[] RegionList(AssetId id) =>
        (_authoring ? _spriteRegions.GetValueOrDefault(id) : _descriptors[id].Sprites) ?? [];

    public AssetReference FindSpriteRegion(AssetId id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Resolve(id, AssetKind.Texture);
        foreach (var region in RegionList(id))
            if (string.Equals(region.Name, name, StringComparison.OrdinalIgnoreCase))
                return new(id, region.SubAsset);
        throw new InvalidDataException($"Texture '{id}' has no sprite region named '{name}'.");
    }

    internal void ResolveSpriteKey(AssetId id, string subAsset)
    {
        var entry = Resolve(id, AssetKind.Texture);
        if (!SpriteRegion.IsSpriteKey(subAsset))
            throw new InvalidDataException($"Invalid sprite resource key '{subAsset}' for '{entry.Path}'.");
        if (subAsset == TextureDescriptor.SpriteKey) return;
        var regionID = Guid.ParseExact(subAsset.AsSpan(7), "D");
        foreach (var region in RegionList(id))
            if (region.Id == regionID) return;
        throw new InvalidDataException($"Sprite region '{subAsset}' is missing from '{entry.Path}' ({id}).");
    }

    public SpriteRegion CreateSpriteRegion(AssetId id, string name, PixelRegion rect,
        float? pivotX = null, float? pivotY = null, float? pixelsPerUnit = null)
    {
        var proposal = new SpriteRegion(Guid.NewGuid(), name, rect)
        { PivotX = pivotX, PivotY = pivotY, PixelsPerUnit = pixelsPerUnit };
        var edit = ReadSpriteEdit(id);
        SaveSpriteEdit(edit, [.. edit.Regions, proposal]);
        return proposal;
    }

    /// <summary>Applies an edit to an existing logical region, retaining its ID.</summary>
    public void UpdateSpriteRegion(AssetId id, SpriteRegion region)
    {
        ArgumentNullException.ThrowIfNull(region);
        var edit = ReadSpriteEdit(id);
        var next = (SpriteRegion[])edit.Regions.Clone();
        next[FindRegion(next, region.Id)] = region;
        SaveSpriteEdit(edit, next);
    }

    public SpriteRegion DuplicateSpriteRegion(AssetId id, Guid regionId, string name)
    {
        var edit = ReadSpriteEdit(id);
        var copy = edit.Regions[FindRegion(edit.Regions, regionId)] with { Id = Guid.NewGuid(), Name = name };
        SaveSpriteEdit(edit, [.. edit.Regions, copy]);
        return copy;
    }

    public void RemoveSpriteRegion(AssetId id, Guid regionId)
    {
        var edit = ReadSpriteEdit(id);
        int index = FindRegion(edit.Regions, regionId);
        SaveSpriteEdit(edit, [.. edit.Regions.AsSpan(0, index), .. edit.Regions.AsSpan(index + 1)]);
    }

    public void ReorderSpriteRegions(AssetId id, ReadOnlySpan<Guid> order)
    {
        var edit = ReadSpriteEdit(id);
        if (edit.Regions.Length != order.Length) throw new InvalidDataException("Specify every sprite region exactly once.");
        var byId = edit.Regions.ToDictionary(region => region.Id);
        var next = new SpriteRegion[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            if (!byId.Remove(order[i], out var region)) throw new InvalidDataException($"Unknown or repeated sprite region '{order[i]}'.");
            next[i] = region;
        }
        SaveSpriteEdit(edit, next);
    }

    public SpriteGridPlan PlanSpriteGrid(AssetId id, SpriteGrid grid, bool replace = false)
    {
        var edit = ReadSpriteEdit(id);
        if (grid.CellWidth <= 0 || grid.CellHeight <= 0 || grid.X < 0 || grid.Y < 0 ||
            grid.SpacingX < 0 || grid.SpacingY < 0 || grid.RightMargin < 0 || grid.BottomMargin < 0 ||
            string.IsNullOrWhiteSpace(grid.Prefix) || grid.Prefix != grid.Prefix.Trim() || grid.Prefix.Any(char.IsControl))
            throw new ArgumentException("Use positive cells, nonnegative spacing and margins, and a valid prefix.", nameof(grid));

        var rectangles = edit.Regions.ToLookup(region => region.Rect);
        var preserved = new List<SpriteRegion>();
        var created = new List<SpriteGridCell>();
        var ambiguous = new List<PixelRegion>();
        int cell = 0;
        for (long y = grid.Y; y + grid.CellHeight <= edit.Height - grid.BottomMargin; y += (long)grid.CellHeight + grid.SpacingY)
            for (long x = grid.X; x + grid.CellWidth <= edit.Width - grid.RightMargin; x += (long)grid.CellWidth + grid.SpacingX)
            {
                if (++cell > 65536) throw new InvalidDataException("A grid can generate at most 65,536 cells.");
                var rect = new PixelRegion((int)x, (int)y, grid.CellWidth, grid.CellHeight);
                using var matches = rectangles[rect].GetEnumerator();
                if (!matches.MoveNext())
                    created.Add(new(FormattableString.Invariant($"{grid.Prefix}_{cell - 1:D2}"), rect));
                else
                {
                    var existing = matches.Current;
                    if (matches.MoveNext()) ambiguous.Add(rect);
                    else preserved.Add(existing);
                }
            }
        if (cell == 0) throw new InvalidDataException("The grid contains no complete cells.");
        var retained = preserved.Select(region => region.Id).ToHashSet();
        var undecided = ambiguous.ToHashSet();
        var removed = replace ? edit.Regions.Where(region => !retained.Contains(region.Id) && !undecided.Contains(region.Rect)).ToArray() : [];
        if (!replace) preserved = [.. edit.Regions];
        return new(this, id, edit.Width, edit.Height, edit.Regions, [.. preserved], [.. created], removed, [.. ambiguous], replace);
    }

    public void ApplySpriteGrid(SpriteGridPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!ReferenceEquals(plan.Owner, this)) throw new ArgumentException("The plan belongs to a different asset database.", nameof(plan));
        if (plan.Ambiguous.Count != 0) throw new InvalidDataException($"Multiple sprite regions match {plan.Ambiguous[0]}. Edit the overlapping regions explicitly before reslicing.");
        var edit = ReadSpriteEdit(plan.Asset);
        if (edit.Width != plan.Width || edit.Height != plan.Height || !edit.Regions.SequenceEqual(plan.Original))
            throw new InvalidOperationException("The source dimensions or sprite regions changed. Review a new grid plan.");
        var next = plan.Preserved.Concat(plan.Created.Select(cell => new SpriteRegion(Guid.NewGuid(), cell.Name, cell.Rect)));
        SaveSpriteEdit(edit, (plan.Replace ? next.OrderBy(r => r.Rect.Y).ThenBy(r => r.Rect.X) : next).ToArray());
    }

    private static int FindRegion(SpriteRegion[] regions, Guid id)
    {
        int index = Array.FindIndex(regions, region => region.Id == id);
        if (index < 0) throw new InvalidDataException($"Sprite region '{id}' is missing.");
        return index;
    }

    private SpriteEdit ReadSpriteEdit(AssetId id)
    {
        RequireAuthoring();
        var entry = Resolve(id, AssetKind.Texture);
        string path = AssetFiles.FromRoot(_root, entry.Path);
        string sidecar = path + ".meta";
        var document = AssetFiles.Read<JsonObject>(sidecar);
        Metadata meta;
        try { meta = document.Deserialize<Metadata>(SceneSerializer.JsonOptions)!; }
        catch (JsonException error) { throw new InvalidDataException($"'{sidecar}': {error.Message}", error); }
        if (meta.Version != 1 || meta.Id != id)
            throw new InvalidDataException($"Sidecar for '{entry.Path}' changed. Refresh the asset index.");
        var image = PngDecoder.Decode(PngDecoder.ReadFile(path));
        return new(id, sidecar, document, meta.Sprites ?? [], image.Width, image.Height);
    }

    private void SaveSpriteEdit(SpriteEdit edit, SpriteRegion[] regions)
    {
        try { SpriteRegion.Validate(regions, edit.Width, edit.Height); }
        catch (InvalidDataException error) { throw new InvalidDataException($"'{edit.Sidecar}': {error.Message}", error); }
        if (!edit.Regions.SequenceEqual(regions))
        {
            edit.Document["sprites"] = JsonSerializer.SerializeToNode(regions, SceneSerializer.JsonOptions);
            AssetFiles.Write(edit.Sidecar, edit.Document);
        }
        _spriteRegions[edit.Id] = regions;
    }

    private sealed record SpriteEdit(AssetId Id, string Sidecar, JsonObject Document, SpriteRegion[] Regions, int Width, int Height);
}
