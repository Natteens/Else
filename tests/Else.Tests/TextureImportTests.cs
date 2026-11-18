using System.Buffers.Binary;
using System.IO.Compression;
using Xunit;

namespace Else.Tests;

public sealed class TextureImportTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("else-texture-");

    internal static string Sample => Path.Combine(AppContext.BaseDirectory, "ElseContent", "Assets", "Art", "Player.png");

    [Fact]
    public void DecodesRealPngWithTopLeftRowsAndStraightAlpha()
    {
        var image = PngDecoder.Decode(PngDecoder.ReadFile(Sample));
        Assert.Equal((32, 32), (image.Width, image.Height));
        Assert.Equal(new byte[] { 250, 115, 95, 255 }, Pixel(image, 21, 2));
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, Pixel(image, 21, 31));

        var rgba = PngDecoder.Decode(MakePng(1, 6, [0, 200, 100, 50, 64]));
        Assert.Equal(new byte[] { 200, 100, 50, 64 }, Pixel(rgba, 0, 0));
        var rgb = PngDecoder.Decode(MakePng(1, 2, [0, 20, 30, 40]));
        Assert.Equal(new byte[] { 20, 30, 40, 255 }, Pixel(rgb, 0, 0));
    }

    [Theory]
    [InlineData("crc")]
    [InlineData("unsupported")]
    [InlineData("oversized")]
    [InlineData("too much data")]
    [InlineData("short row")]
    public void RejectsInvalidOrUnsupportedData(string fault)
    {
        byte[] png = fault switch
        {
            "unsupported" => MakePng(1, 3, [0, 1]),
            "oversized" => MakePng(PngDecoder.MaxDimension + 1, 6, [0, 0, 0, 0, 0]),
            "too much data" => MakePng(1, 6, [0, 0, 0, 0, 0, 1]),
            "short row" => MakePng(1, 6, [0, 0]),
            _ => MakePng(1, 6, [0, 1, 2, 3, 4])
        };
        if (fault == "crc")
            png[21] ^= 1;
        Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(png));
    }

    [Fact]
    public void ReimportReusesCacheAndKeepsIdentityAcrossEditsMovesAndRebuilds()
    {
        var root = Directory.CreateDirectory(Path.Combine(_root.FullName, "Assets")).FullName;
        string source = Path.Combine(root, "Player.png");
        File.Copy(Sample, source);
        string cache = Path.Combine(_root.FullName, "Cache");

        var assets = new AssetDatabase(root);
        assets.Refresh();
        AssetId id = Assert.Single(assets.Entries).Id;
        var defaults = assets.GetTextureSettings(id);
        var first = TextureImporter.Import(source, defaults, cache);
        var timestamp = File.GetLastWriteTimeUtc(first.Artifact);
        Assert.Equal(first, TextureImporter.Import(source, defaults, cache));
        Assert.Equal(timestamp, File.GetLastWriteTimeUtc(first.Artifact));

        var settings = defaults with { PixelsPerUnit = 16, PivotX = .25f, Sampling = TextureSampling.Linear };
        assets.SetTextureSettings(id, settings);
        var configured = TextureImporter.Import(source, assets.GetTextureSettings(id), cache);
        Assert.NotEqual(first.Artifact, configured.Artifact);
        Assert.Equal(settings, configured.Descriptor.Settings);

        var sidecar = File.ReadAllBytes(source + ".meta");
        File.WriteAllBytes(source, MakePng(1, 6, [0, 100, 150, 200, 64]));
        assets.Refresh();
        Assert.Equal(id, Assert.Single(assets.Entries).Id);
        Assert.Equal(sidecar, File.ReadAllBytes(source + ".meta"));
        var edited = TextureImporter.Import(source, assets.GetTextureSettings(id), cache);
        Assert.NotEqual(configured.Artifact, edited.Artifact);
        Assert.Equal(1, edited.Descriptor.Width);

        var bytes = File.ReadAllBytes(edited.Artifact);
        Directory.Delete(cache, recursive: true);
        assets.Move("Player.png", "Renamed.png");
        var reopened = new AssetDatabase(root);
        reopened.ReadSource();
        Assert.Equal("Renamed.png", reopened.Resolve(id, AssetKind.Texture).Path);
        var rebuilt = TextureImporter.Import(reopened.GetPath(id, AssetKind.Texture), reopened.GetTextureSettings(id), cache);
        Assert.Equal(edited, rebuilt);
        Assert.Equal(bytes, File.ReadAllBytes(rebuilt.Artifact));
        var duplicate = reopened.Duplicate("Renamed.png", "Copy.png");
        Assert.NotEqual(id, duplicate);
        Assert.Equal(settings, reopened.GetTextureSettings(duplicate));

        File.WriteAllBytes(reopened.GetPath(id, AssetKind.Texture), [1, 2, 3, 4]);
        Assert.Contains("Renamed.png", Assert.Throws<InvalidDataException>(() =>
            TextureImporter.Import(reopened.GetPath(id, AssetKind.Texture), settings, cache)).Message);
        Assert.Equal(bytes, File.ReadAllBytes(rebuilt.Artifact));
    }

    public void Dispose() => _root.Delete(recursive: true);

    private static byte[] Pixel(DecodedImage image, int x, int y) =>
        image.Pixels.AsSpan((y * image.Width + x) * 4, 4).ToArray();

    internal static byte[] MakePng(int width, byte color, byte[] row, int height = 1)
    {
        using var output = new MemoryStream();
        output.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8;
        header[9] = color;
        WriteChunk("IHDR"u8, header);
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            zlib.Write(row);
        WriteChunk("IDAT"u8, compressed.ToArray());
        WriteChunk("IEND"u8, []);
        return output.ToArray();

        void WriteChunk(ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
        {
            Span<byte> integer = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(integer, data.Length);
            output.Write(integer);
            output.Write(type);
            output.Write(data);
            uint crc = uint.MaxValue;
            foreach (var value in type.ToArray().Concat(data.ToArray()))
            {
                crc ^= value;
                for (int i = 0; i < 8; i++)
                    crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xEDB88320u);
            }
            BinaryPrimitives.WriteUInt32BigEndian(integer, ~crc);
            output.Write(integer);
        }
    }
}
