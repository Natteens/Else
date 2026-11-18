using System.Text.Json;
using System.Text.Json.Nodes;
using Else;

namespace Else.Aseprite;

/// <summary>The result of importing an Aseprite document into a project's asset folder.</summary>
public sealed record AsepriteImportResult(string SheetPath, AssetId SheetId, IReadOnlyList<string> Regions, IReadOnlyList<string> Clips, IReadOnlyList<string> StaleClips);

/// <summary>Writes a derived sprite sheet, its sprite identities and one animation clip per tag from an Aseprite document.</summary>
/// <remarks>
/// The sheet is "&lt;file&gt;.aseprite.png" beside the source. Frames are placed left to right. Each frame's region is named after its tag
/// and its index within the tag, or "frame_NN" when no tag covers it. Reimporting keeps the identity of every region whose name still exists,
/// so inserting a frame does not redirect references to other frames. Clips are named "&lt;file&gt;.&lt;tag&gt;.anim". Clips and regions
/// that no longer exist are reported, not deleted.
/// </remarks>
public static class AsepriteImporter
{
    private const string DefaultTexture = "{\"sampling\":0,\"pixelsPerUnit\":16,\"pivotX\":0.5,\"pivotY\":0.5}";

    /// <summary>Imports a source document. The asset root must be indexed afterwards to make the new assets available.</summary>
    public static AsepriteImportResult Import(string asepritePath, string assetFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(asepritePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetFolder);
        var document = AsepriteReader.Read(File.ReadAllBytes(asepritePath));
        string baseName = Path.GetFileName(asepritePath);
        string sheetPath = Path.Combine(assetFolder, baseName + ".png");
        string sheetMeta = sheetPath + ".meta";

        var existing = File.Exists(sheetMeta) ? JsonNode.Parse(File.ReadAllText(sheetMeta))!.AsObject() : null;
        AssetId sheetId = existing?["id"] is { } idNode && AssetId.TryParse(idNode.GetValue<string>(), out var parsed) && !parsed.IsEmpty
            ? parsed : new AssetId(Guid.NewGuid());
        var previousRegions = new Dictionary<string, Guid>(StringComparer.Ordinal);
        if (existing?["sprites"] is JsonArray previous)
        {
            foreach (var entry in previous)
                previousRegions[entry!["name"]!.GetValue<string>()] = Guid.Parse(entry["id"]!.GetValue<string>());
        }

        var names = RegionNames(document);
        int frameWidth = document.Width, frames = document.Frames.Count;
        var strip = AsepriteCompositor.ComposeStrip(document);
        var png = PngWriter.Encode(frameWidth * frames, document.Height, strip);
        AssetFiles.WriteBytes(sheetPath, png);

        var regionIds = new Dictionary<string, AssetId>(StringComparer.Ordinal);
        var sprites = new JsonArray();
        for (int frame = 0; frame < frames; frame++)
        {
            string name = names[frame];
            var id = previousRegions.TryGetValue(name, out var kept) ? kept : Guid.NewGuid();
            regionIds[name] = new AssetId(id);
            sprites.Add(new JsonObject
            {
                ["id"] = id.ToString("D"),
                ["name"] = name,
                ["rect"] = new JsonObject { ["x"] = frame * frameWidth, ["y"] = 0, ["width"] = frameWidth, ["height"] = document.Height },
            });
        }
        var metadata = new JsonObject
        {
            ["version"] = 1,
            ["id"] = sheetId.ToString(),
            ["texture"] = existing?["texture"]?.DeepClone() ?? JsonNode.Parse(DefaultTexture),
            ["sprites"] = sprites,
        };
        AssetFiles.Write(sheetMeta, metadata);

        var clips = new List<string>();
        var produced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in document.Tags)
        {
            var keys = new List<AnimationKey<AssetReference>>();
            float time = 0;
            foreach (int frame in PlaybackOrder(tag))
            {
                keys.Add(new AnimationKey<AssetReference>(time, new AssetReference(sheetId, "sprite/" + regionIds[names[frame]].Value.ToString("D"))));
                time += document.Frames[frame].DurationMilliseconds / 1000f;
            }
            var clip = new AnimationClip(tag.Name, time, [new AnimationTrack<AssetReference>("", "Else.SpriteRenderer", "Sprite", keys)]);
            string clipPath = Path.Combine(assetFolder, $"{baseName}.{tag.Name}.anim");
            clip.Save(clipPath);
            clips.Add(clipPath);
            produced.Add(Path.GetFileName(clipPath));
        }

        var stale = Directory.Exists(assetFolder)
            ? Directory.EnumerateFiles(assetFolder, baseName + ".*.anim").Select(Path.GetFileName)
                .Where(name => !produced.Contains(name!)).Select(name => Path.Combine(assetFolder, name!)).ToList()
            : new List<string>();
        return new AsepriteImportResult(sheetPath, sheetId, names.ToList(), clips, stale);
    }

    /// <summary>Region names by frame index. Tagged frames use the first covering tag and their index within it.</summary>
    internal static string[] RegionNames(AsepriteDocument document)
    {
        var names = new string[document.Frames.Count];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int frame = 0; frame < names.Length; frame++)
        {
            var tag = document.Tags.FirstOrDefault(item => frame >= item.From && frame <= item.To);
            names[frame] = tag is null ? $"frame_{frame:00}" : $"{tag.Name}_{frame - tag.From:00}";
            if (!seen.Add(names[frame]))
                throw new InvalidDataException($"Aseprite file: two sprite regions would both be named '{names[frame]}'. Rename the tags so their frame names differ.");
        }
        return names;
    }

    /// <summary>The frame indices a tag plays in one cycle, in Aseprite's playback order.</summary>
    internal static IEnumerable<int> PlaybackOrder(AsepriteTag tag)
    {
        var forward = Enumerable.Range(tag.From, tag.To - tag.From + 1);
        return tag.Direction switch
        {
            AsepriteDirection.Forward => forward,
            AsepriteDirection.Reverse => forward.Reverse(),
            AsepriteDirection.PingPong => PingPong(tag.From, tag.To),
            _ => PingPongReverse(tag.From, tag.To),
        };
    }

    private static IEnumerable<int> PingPong(int from, int to)
    {
        for (int frame = from; frame <= to; frame++)
            yield return frame;
        for (int frame = to - 1; frame > from; frame--)
            yield return frame;
    }

    private static IEnumerable<int> PingPongReverse(int from, int to)
    {
        for (int frame = to; frame >= from; frame--)
            yield return frame;
        for (int frame = from + 1; frame < to; frame++)
            yield return frame;
    }
}