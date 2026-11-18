using System.Numerics;
using System.Runtime.InteropServices;

namespace Else;

internal readonly record struct SpriteBatchKey(nint Pipeline, nint Texture, TextureSampling Sampling,
    int ParameterOffset, int ParameterCount);

internal static class SpriteBatching
{
    public const int MaxSpritesPerBatch = 4096;
    public const int MaxSpritesPerFrame = 65536;

    public static int RunEnd(ReadOnlySpan<SpriteBatchKey> draws, ReadOnlySpan<Vector4> parameters, int start)
    {
        if (start == draws.Length) return start;
        var first = draws[start];
        var end = Math.Min(draws.Length, start + MaxSpritesPerBatch);
        var values = MemoryMarshal.AsBytes(parameters.Slice(first.ParameterOffset, first.ParameterCount));

        int next = start + 1;
        for (; next < end; next++)
        {
            var key = draws[next];
            if (key.Pipeline != first.Pipeline || key.Texture != first.Texture ||
                key.Sampling != first.Sampling || key.ParameterCount != first.ParameterCount ||
                !values.SequenceEqual(MemoryMarshal.AsBytes(parameters.Slice(key.ParameterOffset, key.ParameterCount))))
                break;
        }
        return next;
    }

    public static ushort[] CreateIndices()
    {
        var indices = new ushort[MaxSpritesPerBatch * 6];
        for (int sprite = 0; sprite < MaxSpritesPerBatch; sprite++)
        {
            int vertex = sprite * 4, index = sprite * 6;
            indices[index] = checked((ushort)vertex);
            indices[index + 1] = checked((ushort)(vertex + 1));
            indices[index + 2] = checked((ushort)(vertex + 2));
            indices[index + 3] = indices[index];
            indices[index + 4] = indices[index + 2];
            indices[index + 5] = checked((ushort)(vertex + 3));
        }
        return indices;
    }
}
