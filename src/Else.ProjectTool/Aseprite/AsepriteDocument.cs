using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace Else.Aseprite;

/// <summary>A parsed Aseprite document. Only the supported subset is represented. Unsupported data is rejected while reading.</summary>
public sealed class AsepriteDocument
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required IReadOnlyList<AsepriteLayer> Layers { get; init; }
    public required IReadOnlyList<AsepriteFrame> Frames { get; init; }
    public required IReadOnlyList<AsepriteTag> Tags { get; init; }
}

/// <summary>A visible or hidden normal layer. <paramref name="Opacity"/> is 0 to 255.</summary>
public sealed record AsepriteLayer(string Name, bool Visible, int Opacity);

/// <summary>A frame with its duration in milliseconds and its cels.</summary>
public sealed record AsepriteFrame(int DurationMilliseconds, IReadOnlyList<AsepriteCel> Cels);

/// <summary>A cel with pixel data in RGBA order, or a link to another frame's cel for the same layer.</summary>
public sealed record AsepriteCel(int Layer, int X, int Y, int Opacity, int Width, int Height, byte[]? Pixels, int LinkedFrame);

public enum AsepriteDirection { Forward, Reverse, PingPong, PingPongReverse }

/// <summary>An animation tag: an inclusive frame range and its playback direction.</summary>
public sealed record AsepriteTag(string Name, int From, int To, AsepriteDirection Direction);

/// <summary>Reads the supported subset of the Aseprite file format.</summary>
/// <remarks>
/// Supported: RGBA documents, normal-blend layers, raw, compressed and linked cels, frame durations, and animation tags without repeat counts.
/// Rejected: other color depths, groups, tilemaps, masks, embedded color profiles, non-normal blend modes, tag repeat counts and tilemap cels.
/// Ignored because they do not change the imported sprites or clips: palettes, user data, slices, paths and cel extra data.
/// See https://github.com/aseprite/aseprite/blob/main/docs/ase-file-specs.md
/// </remarks>
public static class AsepriteReader
{
    public const int MaxCanvasSize = 4096;
    private const int HeaderSize = 128;
    private const ushort FileMagic = 0xA5E0;
    private const ushort FrameMagic = 0xF1FA;

    /// <summary>Reads a document from its bytes.</summary>
    /// <exception cref="InvalidDataException">The file is malformed, truncated, or exceeds a declared limit.</exception>
    /// <exception cref="NotSupportedException">The file uses data outside the supported subset.</exception>
    public static AsepriteDocument Read(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.Length < HeaderSize)
            throw Invalid("the file is shorter than the 128-byte header");
        if (BinaryPrimitives.ReadUInt32LittleEndian(file) != file.Length)
            throw Invalid("the declared file size does not match the file length");
        if (U16(file, 4) != FileMagic)
            throw Invalid("the header magic number is not 0xA5E0");

        int frameCount = U16(file, 6);
        int width = U16(file, 8), height = U16(file, 10), depth = U16(file, 12);
        if (depth != 32)
            throw Unsupported($"{depth}-bit documents are not supported; export RGBA (32-bit) color");
        if (width is 0 or > MaxCanvasSize || height is 0 or > MaxCanvasSize)
            throw Invalid($"the canvas size {width}x{height} is outside the supported range");
        if (frameCount == 0)
            throw Invalid("the document has no frames");
        bool layerOpacityValid = (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(14)) & 1) != 0;

        var layers = new List<AsepriteLayer>();
        var frames = new List<AsepriteFrame>(frameCount);
        var tags = new List<AsepriteTag>();
        int offset = HeaderSize;
        for (int index = 0; index < frameCount; index++)
        {
            if (offset + 16 > file.Length)
                throw Invalid($"frame {index} is truncated");
            long frameBytes = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(offset));
            if (frameBytes < 16 || frameBytes > file.Length - offset)
                throw Invalid($"frame {index} has an invalid size");
            if (U16(file, offset + 4) != FrameMagic)
                throw Invalid($"frame {index} has an invalid magic number");
            int duration = U16(file, offset + 8);
            if (duration == 0)
                throw Invalid($"frame {index} has a zero duration");

            var cels = new List<AsepriteCel>();
            int position = offset + 16, end = offset + (int)frameBytes;
            while (position < end)
            {
                if (end - position < 6)
                    throw Invalid($"frame {index} has a truncated chunk header");
                long chunkBytes = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(position));
                if (chunkBytes < 6 || chunkBytes > end - position)
                    throw Invalid($"frame {index} has an invalid chunk size");
                int type = U16(file, position + 4);
                int start = position + 6, chunkEnd = position + (int)chunkBytes;
                switch (type)
                {
                    case 0x2004:
                        layers.Add(ReadLayer(file, start, chunkEnd, layerOpacityValid, layers.Count));
                        break;
                    case 0x2005:
                        cels.Add(ReadCel(file, start, chunkEnd, layers.Count, index));
                        break;
                    case 0x2018:
                        if (index != 0)
                            throw Unsupported("animation tags outside the first frame are not supported");
                        tags.AddRange(ReadTags(file, start, chunkEnd));
                        break;
                    case 0x2007:
                        if (U16(file, start) == 2)
                            throw Unsupported("embedded ICC color profiles are not supported; export with sRGB or no profile");
                        break;
                    case 0x0004 or 0x0011 or 0x2017 or 0x2019 or 0x2020 or 0x2022 or 0x2006:
                        break;
                    case 0x2016:
                        throw Unsupported("layer masks are not supported");
                    default:
                        throw Unsupported($"chunk type 0x{type:X4} is not supported");
                }
                position += (int)chunkBytes;
            }
            frames.Add(new AsepriteFrame(duration, cels));
            offset += (int)frameBytes;
        }
        if (offset != file.Length)
            throw Invalid("the file contains data after the last frame");

        foreach (var tag in tags)
        {
            if (tag.From > tag.To || tag.To >= frames.Count)
                throw Invalid($"tag '{tag.Name}' refers to frames outside the document");
        }
        if (tags.Select(tag => tag.Name).Distinct(StringComparer.Ordinal).Count() != tags.Count)
            throw Invalid("two tags have the same name");
        return new AsepriteDocument
        {
            Width = width,
            Height = height,
            Layers = layers.AsReadOnly(),
            Frames = frames.AsReadOnly(),
            Tags = tags.AsReadOnly(),
        };
    }

    private static AsepriteLayer ReadLayer(byte[] file, int start, int end, bool opacityValid, int index)
    {
        if (end - start < 18)
            throw Invalid($"layer {index} is truncated");
        int flags = U16(file, start), type = U16(file, start + 2), blend = U16(file, start + 10);
        string name = ReadString(file, start + 16, end, $"layer {index} name");
        if (type == 1)
            throw Unsupported($"layer '{name}' is a group; group layers are not supported");
        if (type == 2)
            throw Unsupported($"layer '{name}' is a tilemap; tilemap layers are not supported");
        if (type != 0)
            throw Invalid($"layer '{name}' has unknown type {type}");
        if (blend != 0)
            throw Unsupported($"layer '{name}' uses blend mode {blend}; only Normal is supported");
        int opacity = opacityValid ? file[start + 12] : 255;
        return new AsepriteLayer(name, (flags & 1) != 0, opacity);
    }

    private static AsepriteCel ReadCel(byte[] file, int start, int end, int layerCount, int frameIndex)
    {
        if (end - start < 16)
            throw Invalid($"cel in frame {frameIndex} is truncated");
        int layer = U16(file, start);
        if (layer >= layerCount)
            throw Invalid($"cel in frame {frameIndex} refers to undefined layer {layer}");
        int x = (short)U16(file, start + 2), y = (short)U16(file, start + 4);
        int opacity = file[start + 6], type = U16(file, start + 7);
        int data = start + 16;
        switch (type)
        {
            case 0:
            {
                var (width, height) = ReadSize(file, data, end, frameIndex);
                if (end - (data + 4) != (long)width * height * 4)
                    throw Invalid($"raw cel in frame {frameIndex} does not contain {width}x{height} RGBA pixels");
                return new AsepriteCel(layer, x, y, opacity, width, height, file.AsSpan(data + 4, width * height * 4).ToArray(), -1);
            }
            case 1:
                if (end - data < 2)
                    throw Invalid($"linked cel in frame {frameIndex} is truncated");
                return new AsepriteCel(layer, x, y, opacity, 0, 0, null, U16(file, data));
            case 2:
            {
                var (width, height) = ReadSize(file, data, end, frameIndex);
                var pixels = Inflate(file, data + 4, end, width * height * 4, frameIndex);
                return new AsepriteCel(layer, x, y, opacity, width, height, pixels, -1);
            }
            case 3:
                throw Unsupported("tilemap cels are not supported");
            default:
                throw Invalid($"cel in frame {frameIndex} has unknown type {type}");
        }
    }

    private static (int Width, int Height) ReadSize(byte[] file, int data, int end, int frameIndex)
    {
        if (end - data < 4)
            throw Invalid($"cel in frame {frameIndex} is truncated");
        int width = U16(file, data), height = U16(file, data + 2);
        if (width is 0 or > MaxCanvasSize || height is 0 or > MaxCanvasSize)
            throw Invalid($"cel in frame {frameIndex} has an invalid size {width}x{height}");
        return (width, height);
    }

    /// <summary>Inflates a zlib stream and rejects any output that is not exactly the declared size.</summary>
    private static byte[] Inflate(byte[] file, int start, int end, int expected, int frameIndex)
    {
        using var input = new MemoryStream(file, start, end - start, writable: false);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        var output = new byte[expected];
        int total = 0;
        while (total < expected)
        {
            int read = zlib.Read(output, total, expected - total);
            if (read == 0)
                break;
            total += read;
        }
        if (total != expected)
            throw Invalid($"compressed cel in frame {frameIndex} is shorter than its declared size");
        if (zlib.ReadByte() != -1)
            throw Invalid($"compressed cel in frame {frameIndex} expands beyond its declared size");
        return output;
    }

    private static IEnumerable<AsepriteTag> ReadTags(byte[] file, int start, int end)
    {
        int count = U16(file, start);
        int position = start + 10;
        var result = new List<AsepriteTag>(count);
        for (int index = 0; index < count; index++)
        {
            if (end - position < 19)
                throw Invalid($"tag {index} is truncated");
            int from = U16(file, position), to = U16(file, position + 2), direction = file[position + 4];
            int repeat = U16(file, position + 5);
            string name = ReadString(file, position + 17, end, $"tag {index} name");
            if (direction > 3)
                throw Invalid($"tag '{name}' has unknown direction {direction}");
            if (repeat != 0)
                throw Unsupported($"tag '{name}' has a repeat count; tag repeat counts are not supported");
            if (name.Length == 0)
                throw Invalid($"tag {index} has an empty name");
            result.Add(new AsepriteTag(name, from, to, (AsepriteDirection)direction));
            position += 19 + Encoding.UTF8.GetByteCount(name);
        }
        return result;
    }

    private static string ReadString(byte[] file, int position, int end, string description)
    {
        if (end - position < 2)
            throw Invalid($"{description} is truncated");
        int length = U16(file, position);
        if (length > end - position - 2)
            throw Invalid($"{description} extends past its chunk");
        return Encoding.UTF8.GetString(file, position + 2, length);
    }

    private static int U16(byte[] file, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(offset));

    private static InvalidDataException Invalid(string message) => new($"Aseprite file: {message}.");

    private static NotSupportedException Unsupported(string message) => new($"Aseprite file: {message}.");
}