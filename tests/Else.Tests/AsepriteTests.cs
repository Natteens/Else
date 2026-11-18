using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Else.Aseprite;
using Xunit;

namespace Else.Tests;

public sealed class AsepriteTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("else-aseprite-");

    [Fact]
    public void FixtureHasTheExpectedStructure()
    {
        var document = AsepriteReader.Read(File.ReadAllBytes(Fixture("Character.aseprite")));

        Assert.Equal(16, document.Width);
        Assert.Equal(16, document.Height);
        Assert.Equal(53, document.Frames.Count);
        Assert.Equal(12, document.Tags.Count);
        Assert.Contains(document.Tags, tag => tag.Name == "Run" && tag.Direction == AsepriteDirection.Forward);
        Assert.NotEmpty(document.Layers);
        Assert.All(document.Frames, frame => Assert.True(frame.DurationMilliseconds > 0));
    }

    [Fact]
    public void ComposedFramesMatchTheManuallyExportedRunSheetPixelForPixel()
    {
        var document = AsepriteReader.Read(File.ReadAllBytes(Fixture("Character.aseprite")));
        var run = document.Tags.Single(tag => tag.Name == "Run");
        var sheet = PngDecoder.Decode(PngDecoder.ReadFile(Fixture("Run.png")));
        int frames = sheet.Width / document.Width;
        Assert.Equal(run.To - run.From + 1, frames);

        int differing = 0;
        for (int frame = 0; frame < frames; frame++)
        {
            var composed = AsepriteCompositor.ComposeFrame(document, run.From + frame);
            for (int y = 0; y < document.Height; y++)
            for (int x = 0; x < document.Width; x++)
            for (int channel = 0; channel < 4; channel++)
            {
                byte expected = sheet.Pixels[(y * sheet.Width + frame * document.Width + x) * 4 + channel];
                if (composed[(y * document.Width + x) * 4 + channel] != expected)
                    differing++;
            }
        }
        Assert.Equal(0, differing);
    }

    [Fact]
    public void PngWriterRoundTripsPixels()
    {
        byte[] pixels = [1, 2, 3, 255, 4, 5, 6, 128, 7, 8, 9, 0, 10, 11, 12, 255, 13, 14, 15, 64, 16, 17, 18, 200];
        var decoded = PngDecoder.Decode(PngWriter.Encode(3, 2, pixels));

        Assert.Equal(3, decoded.Width);
        Assert.Equal(2, decoded.Height);
        Assert.Equal(pixels, decoded.Pixels);
    }

    [Fact]
    public void MalformedHeadersAndFramesAreRejected()
    {
        var valid = Document(2, 2, 32, [Frame(100, Layer("Base"), RawCel(0, 0, 0, 2, 2, Pixels(4)))]);

        var badMagic = (byte[])valid.Clone();
        badMagic[4] = 0;
        Assert.Throws<InvalidDataException>(() => AsepriteReader.Read(badMagic));

        var truncated = valid[..(valid.Length - 3)];
        Assert.Throws<InvalidDataException>(() => AsepriteReader.Read(truncated));

        var short_ = valid[..64];
        Assert.Throws<InvalidDataException>(() => AsepriteReader.Read(short_));

        var zeroDuration = Document(2, 2, 32, [Frame(0, Layer("Base"), RawCel(0, 0, 0, 2, 2, Pixels(4)))]);
        Assert.Throws<InvalidDataException>(() => AsepriteReader.Read(zeroDuration));

        var undefinedLayer = Document(2, 2, 32, [Frame(100, Layer("Base"), RawCel(3, 0, 0, 2, 2, Pixels(4)))]);
        Assert.Throws<InvalidDataException>(() => AsepriteReader.Read(undefinedLayer));

        var wrongRawSize = Document(2, 2, 32, [Frame(100, Layer("Base"), RawCel(0, 0, 0, 2, 2, Pixels(3)))]);
        Assert.Throws<InvalidDataException>(() => AsepriteReader.Read(wrongRawSize));
    }

    [Fact]
    public void UnsupportedFeaturesAreRejectedInsteadOfIgnored()
    {
        Assert.Throws<NotSupportedException>(() => AsepriteReader.Read(Document(2, 2, 8, [Frame(100, Layer("Base"), RawCel(0, 0, 0, 2, 2, Pixels(4)))])));
        Assert.Throws<NotSupportedException>(() => AsepriteReader.Read(Document(2, 2, 32, [Frame(100, Layer("Folder", type: 1), RawCel(0, 0, 0, 2, 2, Pixels(4)))])));
        Assert.Throws<NotSupportedException>(() => AsepriteReader.Read(Document(2, 2, 32, [Frame(100, Layer("Multiply", blend: 1), RawCel(0, 0, 0, 2, 2, Pixels(4)))])));
        Assert.Throws<NotSupportedException>(() => AsepriteReader.Read(Document(2, 2, 32, [Frame(100, Chunk(0x2007, [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]))])));
        Assert.Throws<NotSupportedException>(() => AsepriteReader.Read(Document(2, 2, 32, [Frame(100, Chunk(0x2016, []))])));
        Assert.Throws<NotSupportedException>(() => AsepriteReader.Read(Document(2, 2, 32, [Frame(100, Layer("Base"), Tags((0, 0, 0, 2, "Loop")))])));
        Assert.Throws<NotSupportedException>(() => AsepriteReader.Read(Document(2, 2, 32, [Frame(100, Layer("Base"), Cel(0, 3, [0, 0, 0, 0]))])));
    }

    [Fact]
    public void CompressedCelsAreBoundedByTheirDeclaredSize()
    {
        var expected = Pixels(4);
        var tooLarge = Document(2, 2, 32, [Frame(100, Layer("Base"), CompressedCel(0, 2, 2, [.. expected, 0, 0, 0, 0]))]);
        var error = Assert.Throws<InvalidDataException>(() => AsepriteReader.Read(tooLarge));
        Assert.Contains("expands", error.Message);

        var tooSmall = Document(2, 2, 32, [Frame(100, Layer("Base"), CompressedCel(0, 2, 2, expected[..8]))]);
        error = Assert.Throws<InvalidDataException>(() => AsepriteReader.Read(tooSmall));
        Assert.Contains("shorter", error.Message);

        var exact = AsepriteReader.Read(Document(2, 2, 32, [Frame(100, Layer("Base"), CompressedCel(0, 2, 2, expected))]));
        Assert.Equal(expected, exact.Frames[0].Cels[0].Pixels);
    }

    [Fact]
    public void CelsOutsideTheCanvasAreClipped()
    {
        var document = AsepriteReader.Read(Document(2, 2, 32,
            [Frame(100, Layer("Base"), RawCel(0, -1, -1, 2, 2, Pixels(4)))]));

        var frame = AsepriteCompositor.ComposeFrame(document, 0);

        Assert.Equal(new byte[] { 3, 3, 3, 255 }, frame[..4]);
    }

    [Fact]
    public void LinkedCelsReuseTheCelOfTheirTargetFrame()
    {
        var document = AsepriteReader.Read(Document(2, 2, 32,
            [
                Frame(100, Layer("Base"), RawCel(0, 0, 0, 2, 2, Pixels(4))),
                Frame(100, LinkedCel(0, 0)),
            ]));

        Assert.Equal(AsepriteCompositor.ComposeFrame(document, 0), AsepriteCompositor.ComposeFrame(document, 1));
    }

    [Fact]
    public void LayerOpacityAndHiddenLayersAffectTheComposite()
    {
        var document = AsepriteReader.Read(Document(1, 1, 32,
            [
                Frame(100,
                    Layer("Base", opacity: 128), RawCel(0, 0, 0, 1, 1, [0, 0, 255, 255]),
                    Layer("Hidden", visible: false), RawCel(1, 0, 0, 1, 1, [255, 0, 0, 255])),
            ]));

        var pixel = AsepriteCompositor.ComposeFrame(document, 0);

        Assert.Equal(0, pixel[0]);
        Assert.Equal(0, pixel[1]);
        Assert.Equal(255, pixel[2]);
        Assert.Equal(128, pixel[3]);
    }

    [Theory]
    [InlineData(AsepriteDirection.Forward, new[] { 0, 1, 2 })]
    [InlineData(AsepriteDirection.Reverse, new[] { 2, 1, 0 })]
    [InlineData(AsepriteDirection.PingPong, new[] { 0, 1, 2, 1 })]
    [InlineData(AsepriteDirection.PingPongReverse, new[] { 2, 1, 0, 1 })]
    public void TagDirectionsDefineTheirPlaybackOrder(AsepriteDirection direction, int[] expected)
    {
        var tag = new AsepriteTag("Cycle", 0, 2, direction);

        Assert.Equal(expected, AsepriteImporter.PlaybackOrder(tag).ToArray());
    }

    [Fact]
    public void ReimportKeepsRegionIdentitiesAndGeneratedClipsLoad()
    {
        var folder = Path.Combine(_directory.FullName, "Assets");
        Directory.CreateDirectory(folder);
        string source = Path.Combine(folder, "Hero.aseprite");
        File.Copy(Fixture("Character.aseprite"), source);

        var first = AsepriteImporter.Import(source, folder);
        var firstSprites = ReadSprites(first.SheetPath + ".meta");
        var second = AsepriteImporter.Import(source, folder);
        var secondSprites = ReadSprites(second.SheetPath + ".meta");

        Assert.Equal(first.SheetId, second.SheetId);
        Assert.Equal(firstSprites, secondSprites);
        Assert.Equal(53, secondSprites.Count);

        var assets = new AssetDatabase(folder);
        assets.Refresh();
        var run = assets.Entries.Single(entry => entry.Path == "Hero.aseprite.Run.anim");
        var clip = assets.LoadAnimation(run.Id);
        var track = Assert.IsType<AnimationTrack<AssetReference>>(Assert.Single(clip.Tracks));
        Assert.Equal(8, track.KeyCount);
        Assert.Equal(first.SheetId, track.Keys[0].Value.Id);
        Assert.Equal("sprite/" + secondSprites["Run_00"].ToString("D"), track.Keys[0].Value.SubAsset);
    }

    public void Dispose() => _directory.Delete(recursive: true);

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static Dictionary<string, Guid> ReadSprites(string metaPath)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(metaPath));
        var sprites = new Dictionary<string, Guid>(StringComparer.Ordinal);
        foreach (var entry in document.RootElement.GetProperty("sprites").EnumerateArray())
            sprites[entry.GetProperty("name").GetString()!] = Guid.Parse(entry.GetProperty("id").GetString()!);
        return sprites;
    }

    private static byte[] Pixels(int pixelCount)
    {
        var pixels = new byte[pixelCount * 4];
        for (int pixel = 0; pixel < pixelCount; pixel++)
        {
            pixels[pixel * 4] = (byte)pixel;
            pixels[pixel * 4 + 1] = (byte)pixel;
            pixels[pixel * 4 + 2] = (byte)pixel;
            pixels[pixel * 4 + 3] = 255;
        }
        return pixels;
    }

    private static byte[] Document(int width, int height, int depth, byte[][] frames, uint flags = 1)
    {
        var body = frames.SelectMany(frame => frame).ToArray();
        var header = new byte[128];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0), (uint)(header.Length + body.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), 0xA5E0);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)frames.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(12), (ushort)depth);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(14), flags);
        return header.Concat(body).ToArray();
    }

    private static byte[] Frame(int duration, params byte[][] chunks)
    {
        var body = chunks.SelectMany(chunk => chunk).ToArray();
        var header = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0), (uint)(header.Length + body.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), 0xF1FA);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), (ushort)chunks.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), (ushort)duration);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), (uint)chunks.Length);
        return header.Concat(body).ToArray();
    }

    private static byte[] Chunk(ushort type, byte[] data)
    {
        var bytes = new byte[6 + data.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0), (uint)bytes.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), type);
        data.CopyTo(bytes, 6);
        return bytes;
    }

    private static byte[] Layer(string name, bool visible = true, int opacity = 255, int type = 0, int blend = 0)
    {
        var data = new List<byte>();
        Add16(data, visible ? 1 : 0);
        Add16(data, type);
        Add16(data, 0);
        Add16(data, 0);
        Add16(data, 0);
        Add16(data, blend);
        data.Add((byte)opacity);
        data.AddRange(new byte[3]);
        AddString(data, name);
        return Chunk(0x2004, data.ToArray());
    }

    private static byte[] CelHeader(ushort layer, short x, short y, int opacity, int type)
    {
        var data = new List<byte>();
        Add16(data, layer);
        Add16(data, x);
        Add16(data, y);
        data.Add((byte)opacity);
        Add16(data, type);
        Add16(data, 0);
        data.AddRange(new byte[5]);
        return data.ToArray();
    }

    private static byte[] RawCel(ushort layer, short x, short y, int width, int height, byte[] pixels, int opacity = 255)
    {
        var data = new List<byte>(CelHeader(layer, x, y, opacity, 0));
        Add16(data, width);
        Add16(data, height);
        data.AddRange(pixels);
        return Chunk(0x2005, data.ToArray());
    }

    private static byte[] CompressedCel(ushort layer, int width, int height, byte[] pixels)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(pixels);
        var data = new List<byte>(CelHeader(layer, 0, 0, 255, 2));
        Add16(data, width);
        Add16(data, height);
        data.AddRange(compressed.ToArray());
        return Chunk(0x2005, data.ToArray());
    }

    private static byte[] LinkedCel(ushort layer, ushort frame)
    {
        var data = new List<byte>(CelHeader(layer, 0, 0, 255, 1));
        Add16(data, frame);
        return Chunk(0x2005, data.ToArray());
    }

    private static byte[] Cel(ushort layer, int type, byte[] payload)
    {
        var data = new List<byte>(CelHeader(layer, 0, 0, 255, type));
        data.AddRange(payload);
        return Chunk(0x2005, data.ToArray());
    }

    private static byte[] Tags(params (ushort From, ushort To, byte Direction, ushort Repeat, string Name)[] tags)
    {
        var data = new List<byte>();
        Add16(data, tags.Length);
        data.AddRange(new byte[8]);
        foreach (var tag in tags)
        {
            Add16(data, tag.From);
            Add16(data, tag.To);
            data.Add(tag.Direction);
            Add16(data, tag.Repeat);
            data.AddRange(new byte[6 + 3 + 1]);
            AddString(data, tag.Name);
        }
        return Chunk(0x2018, data.ToArray());
    }

    private static void Add16(List<byte> data, int value)
    {
        data.Add((byte)value);
        data.Add((byte)(value >> 8));
    }

    private static void AddString(List<byte> data, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Add16(data, bytes.Length);
        data.AddRange(bytes);
    }
}
