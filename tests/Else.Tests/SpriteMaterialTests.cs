using System.Numerics;
using Xunit;

namespace Else.Tests;

public sealed class SpriteMaterialTests
{
    [Fact]
    public void SharedDefinitionsCreateIndependentValuesWithDeclaredDefaults()
    {
        var shader = Shader(SpriteShaderParameter.Float("Flash", 0.25f),
            SpriteShaderParameter.Color("Tint", new(255, 0, 0, 255)));
        var definition = new SpriteMaterialDefinition(shader);
        var first = definition.CreateInstance();
        var second = definition.CreateInstance();
        Assert.Same(first.Definition, second.Definition);
        Assert.Equal(new Vector4(.25f, 0, 0, 0), first.ParameterValues[0]);
        Assert.Equal(new Vector4(1, 0, 0, 1), first.ParameterValues[1]);

        first.SetFloat(shader.GetParameter("Flash"), 0.75f);
        first.SetColor("Tint", new(0, 255, 0, 255));
        Assert.Equal(0.75f, first.ParameterValues[0].X);
        Assert.Equal(new Vector4(0, 1, 0, 1), first.ParameterValues[1]);
        Assert.Equal(0.25f, second.ParameterValues[0].X);
        Assert.Equal(new Vector4(1, 0, 0, 1), second.ParameterValues[1]);

        var renderer = new SpriteRenderer { Material = first };
        Assert.Same(first, renderer.Material);
    }

    [Fact]
    public void InvalidNamesTypesAndForeignParameterIdsAreRejected()
    {
        var shader = Shader(SpriteShaderParameter.Float("Flash"));
        var material = new SpriteMaterialDefinition(shader).CreateInstance();
        Assert.Throws<ArgumentException>(() => material.SetFloat("Unknown", 0));
        Assert.Throws<ArgumentException>(() => material.SetColor("Flash", new(0, 0, 0)));
        Assert.Throws<ArgumentException>(() => material.SetFloat(Shader(SpriteShaderParameter.Float("Flash")).GetParameter("Flash"), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => material.SetFloat("Flash", float.NaN));
        Assert.Throws<ArgumentException>(() => Shader(SpriteShaderParameter.Float("Flash"), SpriteShaderParameter.Float("Flash")));
        Assert.Throws<NotSupportedException>(() => shader.GetStages(ShaderBinaryFormat.SpirV));
        Assert.Throws<ArgumentException>(() => new SpriteShaderStages(ShaderBinaryFormat.Dxil, [1, 2, 3, 4], "DXBC"u8));
    }

    [Fact]
    public void BytecodeIsCopiedAndMaterialsStayOutOfExistingSceneMetadata()
    {
        var data = "DXBC"u8.ToArray();
        var stages = new SpriteShaderStages(ShaderBinaryFormat.Dxil, data, data);
        data[0] = 0;
        Assert.Equal((byte)'D', stages.Vertex[0]);
        Assert.Equal((byte)'D', stages.Fragment[0]);

        var registry = new ComponentRegistry();
        registry.RegisterGraphics();
        Assert.True(registry.TryResolve("Else.SpriteRenderer", out var sprite));
        Assert.DoesNotContain(sprite.Members, item => item.Name == nameof(SpriteRenderer.Material));
        Assert.Contains(sprite.Members, item => item.Name == nameof(SpriteRenderer.Sprite));
    }

    private static SpriteShader Shader(params SpriteShaderParameter[] parameters) =>
        new("Test", "VSMain", "PSMain", [new(ShaderBinaryFormat.Dxil, "DXBC"u8, "DXBC"u8)], parameters);
}
