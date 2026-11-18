using System.Text.Json;

namespace Else;

internal static class AssetFiles
{
    private static readonly HashSet<string> ExcludedNames =
        new(["bin", "obj", ".else", ".git"], StringComparer.OrdinalIgnoreCase);

    public static bool IsContent(string name) => !ExcludedNames.Contains(name) && !name.StartsWith('.') &&
        !name.EndsWith('~') && !name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) &&
        !name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string[] parts = path.Replace('\\', '/').Split('/');
        foreach (var part in parts)
        {
            if (part is "" or "." or ".." || part.EndsWith('.') || part.EndsWith(' ') ||
                part.Any(c => char.IsControl(c) || "<>:\"|?*;".Contains(c)))
                throw new InvalidDataException($"Invalid portable relative path '{path}'.");
            string stem = part.Split('.')[0].ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" ||
                stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] is >= '0' and <= '9')
                throw new InvalidDataException($"Reserved path segment '{part}'.");
        }
        return string.Join('/', parts);
    }

    public static string FromRoot(string root, string relative)
    {
        var current = root;
        RejectLink(current);
        foreach (var part in Normalize(relative).Split('/'))
        {
            current = Path.Combine(current, part);
            RejectLink(current);
        }
        return current;
    }

    public static void RejectLink(string path)
    {
        if (File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null)
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException($"Links and reparse points are excluded: '{path}'.");
    }

    public static T Read<T>(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(file, SceneSerializer.JsonOptions)
                ?? throw new InvalidDataException($"'{path}': expected a JSON document.");
        }
        catch (JsonException error) { throw new InvalidDataException($"'{path}': {error.Message}", error); }
    }

    public static void Write<T>(string path, T document, bool overwrite = true) =>
        WriteBytes(path, JsonSerializer.SerializeToUtf8Bytes(document, SceneSerializer.JsonOptions), overwrite);

    public static void WriteBytes(string path, byte[] bytes, bool overwrite = true)
    {
        if (overwrite && File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            return;
        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".{Guid.NewGuid():N}.tmp");
        var errors = new CleanupErrors();
        bool created = false;
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                file.Write(bytes);
            }
            File.Move(temporary, path, overwrite);
            created = false;
        }
        catch (Exception error) { errors.Add(error); }
        if (created)
            errors.Run(() => File.Delete(temporary));
        errors.Throw();
    }
}
