using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class SpriteBatchTests
{
    [Fact]
    public void OnlyConsecutiveIdenticalStateCanBatch()
    {
        var first = new SpriteBatchKey(1, 10, TextureSampling.Nearest, 0, 1);
        var identical = first with { ParameterOffset = 1 };
        var textureB = first with { Texture = 20 };
        var draws = new[] { first, identical, textureB, first };
        Vector4[] values = [Vector4.One, Vector4.One];
        Assert.Equal(2, SpriteBatching.RunEnd(draws, values, 0));
        Assert.Equal(3, SpriteBatching.RunEnd(draws, values, 2));
        Assert.Equal(4, SpriteBatching.RunEnd(draws, values, 3));

        Assert.Equal(1, SpriteBatching.RunEnd([first, identical with { Sampling = TextureSampling.Linear }], values, 0));
        Assert.Equal(1, SpriteBatching.RunEnd([first, identical with { Pipeline = 2 }], values, 0));
        values[1] = Vector4.Zero;
        Assert.Equal(1, SpriteBatching.RunEnd([first, identical], values, 0));
    }

    [Fact]
    public void UniformCompatibilityIsBitExact()
    {
        var first = new SpriteBatchKey(1, 10, TextureSampling.Nearest, 0, 1);
        Vector4[] values = [Vector4.Zero, new(-0f, 0, 0, 0)];
        Assert.Equal(1, SpriteBatching.RunEnd([first, first with { ParameterOffset = 1 }], values, 0));
    }

    [Fact]
    public void BatchSizeAndStaticIndicesStayInRange()
    {
        SpriteBatchKey[] draws = new SpriteBatchKey[SpriteBatching.MaxSpritesPerBatch + 1];
        Assert.Equal(0, SpriteBatching.RunEnd([], [], 0));
        Assert.Equal(SpriteBatching.MaxSpritesPerBatch, SpriteBatching.RunEnd(draws, [], 0));
        var indices = SpriteBatching.CreateIndices();
        Assert.Equal(new ushort[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, indices[..12]);
        Assert.Equal(SpriteBatching.MaxSpritesPerBatch * 4 - 1, (int)indices[^1]);
    }
}
