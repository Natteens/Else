using System.Buffers.Binary;
using System.IO.Compression;

namespace Else;

internal sealed record DecodedImage(int Width, int Height, byte[] Pixels);

internal static class PngDecoder
{
    public const int MaxFileBytes = 32 * 1024 * 1024;
    public const int MaxDimension = 4096;
    private static readonly uint[] CrcTable = BuildCrcTable();

    public static byte[] ReadFile(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < 8 or > MaxFileBytes)
            throw new InvalidDataException($"'{path}': PNG exceeds limits or is truncated.");
        var bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        if (file.ReadByte() != -1)
            throw new InvalidDataException($"'{path}': PNG changed while reading.");
        return bytes;
    }

    public static DecodedImage Decode(ReadOnlySpan<byte> png)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (png.Length > MaxFileBytes || !png.StartsWith(signature))
            throw new InvalidDataException("Invalid PNG signature or file size.");

        png = png[8..];
        int width = 0, height = 0, channels = 0;
        bool sawData = false, dataEnded = false, sawPalette = false;
        using var compressed = new MemoryStream();
        while (png.Length >= 12)
        {
            uint rawLength = BinaryPrimitives.ReadUInt32BigEndian(png);
            if (rawLength > png.Length - 12)
                throw new InvalidDataException("Truncated PNG chunk.");
            int length = (int)rawLength;
            var type = png.Slice(4, 4);
            foreach (byte letter in type)
                if (letter is not (>= 65 and <= 90 or >= 97 and <= 122))
                    throw new InvalidDataException("Invalid PNG chunk name.");
            if ((type[2] & 32) != 0)
                throw new InvalidDataException("Invalid reserved PNG chunk bit.");
            var data = png.Slice(8, length);
            if (Crc(png.Slice(4, length + 4)) != BinaryPrimitives.ReadUInt32BigEndian(png[(8 + length)..]))
                throw new InvalidDataException("Invalid PNG chunk CRC.");
            png = png[(length + 12)..];

            if (width == 0 && !type.SequenceEqual("IHDR"u8))
                throw new InvalidDataException("PNG must begin with IHDR.");
            if (sawData && !type.SequenceEqual("IDAT"u8))
                dataEnded = true;
            if (type.SequenceEqual("IHDR"u8))
            {
                if (width != 0 || length != 13)
                    throw new InvalidDataException("Invalid PNG header.");
                uint w = BinaryPrimitives.ReadUInt32BigEndian(data);
                uint h = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
                if (w is 0 or > MaxDimension || h is 0 or > MaxDimension)
                    throw new InvalidDataException($"PNG dimensions must be between 1 and {MaxDimension}.");
                if (data[8] != 8 || data[9] is not (2 or 6) || data[10] != 0 || data[11] != 0 || data[12] != 0)
                    throw new InvalidDataException("PNG must use non-interlaced 8-bit RGB or RGBA.");
                width = (int)w;
                height = (int)h;
                channels = data[9] == 2 ? 3 : 4;
            }
            else if (type.SequenceEqual("IDAT"u8))
            {
                if (dataEnded)
                    throw new InvalidDataException("PNG IDAT chunks must be consecutive.");
                compressed.Write(data);
                sawData = true;
            }
            else if (type.SequenceEqual("IEND"u8))
            {
                if (!sawData || length != 0 || !png.IsEmpty)
                    throw new InvalidDataException("Invalid PNG end chunk.");
                return Inflate(compressed, width, height, channels);
            }
            else if (type.SequenceEqual("PLTE"u8))
            {
                if (sawPalette || sawData || length is 0 or > 768 || length % 3 != 0)
                    throw new InvalidDataException("Invalid optional PNG palette.");
                sawPalette = true;
            }
            else if ((type[0] & 32) == 0 || type.SequenceEqual("tRNS"u8) || type.SequenceEqual("acTL"u8) ||
                type.SequenceEqual("fcTL"u8) || type.SequenceEqual("fdAT"u8))
                throw new InvalidDataException("Unsupported PNG chunk. Use a static RGBA image for transparency.");
        }
        throw new InvalidDataException("PNG is missing its end chunk.");
    }

    private static DecodedImage Inflate(MemoryStream compressed, int width, int height, int channels)
    {
        var encoded = compressed.GetBuffer().AsSpan(0, checked((int)compressed.Length));
        if (encoded.Length < 6)
            throw new InvalidDataException("Truncated PNG zlib stream.");
        uint checksum = BinaryPrimitives.ReadUInt32BigEndian(encoded[^4..]);
        uint sumA = 1, sumB = 0;
        int stride = checked(width * channels);
        var result = new byte[checked(width * height * 4)];
        var previous = new byte[stride];
        var row = new byte[stride];
        compressed.Position = 0;
        using var input = new ZLibStream(compressed, CompressionMode.Decompress);
        int target = 0;
        try
        {
            for (int y = 0; y < height; y++)
            {
                int filter = input.ReadByte();
                if (filter is < 0 or > 4)
                    throw new InvalidDataException("Invalid PNG row filter or truncated pixel data.");
                input.ReadExactly(row);
                sumA = (sumA + (uint)filter) % 65521;
                sumB = (sumB + sumA) % 65521;
                foreach (byte value in row)
                {
                    sumA = (sumA + value) % 65521;
                    sumB = (sumB + sumA) % 65521;
                }
                for (int i = 0; i < stride && filter != 0; i++)
                {
                    int left = i < channels ? 0 : row[i - channels];
                    int up = previous[i];
                    int diagonal = i < channels ? 0 : previous[i - channels];
                    row[i] = unchecked((byte)(row[i] + (filter switch
                    {
                        1 => left, 2 => up, 3 => (left + up) / 2, _ => Paeth(left, up, diagonal)
                    })));
                }
                if (channels == 4)
                {
                    row.CopyTo(result, target);
                    target += stride;
                }
                else
                    for (int i = 0; i < stride; i += 3)
                    {
                        result[target++] = row[i];
                        result[target++] = row[i + 1];
                        result[target++] = row[i + 2];
                        result[target++] = 255;
                    }
                (previous, row) = (row, previous);
            }

            if (input.ReadByte() != -1)
                throw new InvalidDataException("PNG contains more pixels than declared.");
            if ((sumB << 16 | sumA) != checksum)
                throw new InvalidDataException("Invalid PNG zlib checksum.");
        }
        catch (EndOfStreamException error) { throw new InvalidDataException("Truncated PNG pixel data.", error); }
        return new(width, height, result);
    }

    private static int Paeth(int a, int b, int c)
    {
        int estimate = a + b - c;
        int da = Math.Abs(estimate - a), db = Math.Abs(estimate - b), dc = Math.Abs(estimate - c);
        return da <= db && da <= dc ? a : db <= dc ? b : c;
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in bytes)
            crc = CrcTable[(crc ^ value) & 255] ^ (crc >> 8);
        return ~crc;
    }

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < table.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value >> 1) ^ ((value & 1) == 0 ? 0 : 0xEDB88320u);
            table[i] = value;
        }
        return table;
    }
}
