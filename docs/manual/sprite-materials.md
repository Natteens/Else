# Sprite shaders and materials

A sprite with no explicit material uses the built-in shader on every backend.
The SDL_GPU device also implements `ISpriteMaterialDevice` for custom shaders.
Drawing a custom material on Raylib raises `NotSupportedException`.

## Create a material

A shader contains vertex and fragment binaries, entry points and a named
fragment parameter layout. A `SpriteMaterialDefinition` pairs it with alpha
or opaque blend state. `CreateInstance` gives you a mutable copy of the
declared default values. Assigning the same instance to several renderers
shares its values. Assign distinct instances when a change should affect only
one renderer. A renderer assignment performs no cloning.

```csharp
using System.Reflection;
using Else;

static class FlashMaterial
{
    public static void Apply(Assembly assembly, SpriteRenderer first, SpriteRenderer second)
    {
        var shader = SpriteShader.FromEmbeddedResources(assembly, "Flash",
            SpriteShaderParameter.Float("Amount"),
            SpriteShaderParameter.Color("Color", new(255, 255, 255)));
        var definition = new SpriteMaterialDefinition(shader);
        var pulse = definition.CreateInstance();
        var steady = definition.CreateInstance();
        var amount = shader.GetParameter("Amount");
        pulse.SetFloat(amount, 1);
        steady.SetFloat(amount, 0.25f);
        first.Material = pulse;
        second.Material = steady;
    }
}
```

Name lookup is ordinal. Unknown names, wrong types, parameters from another
shader and nonfinite floats are rejected. Cache a `SpriteParameterId` for
repeated changes. The renderer snapshots values when it queues a draw. It
keeps draw order and uses the texture and sampling settings of the assigned
`Sprite`, including region and pivot. The device validates texture ownership.

SDL_GPU batches consecutive draws with the same native pipeline, texture,
sampler and bit-identical captured fragment parameters. Pipeline identity
includes the shader, blend state and render-target format. Distinct material
instances with equal values can share a batch. Varying vertex tints can share
a batch because each sprite contributes its own vertex data. For shader
portability, read the supplied vertex attributes and avoid depending on
`SV_VertexID` when the renderer applies a base-vertex offset.

Shaders and materials are CPU data that can be shared between runs. GPU
programs and pipelines belong to each device and are released when it closes.
`Texture2D` still belongs to the run's graphics content context. Samplers and
vertex/index buffers are internal device resources. Shader and material
references are assigned in C# for now. There is no persistent material or
shader asset type, and scene serialization does not store `SpriteRenderer.Material`.

## Compile HLSL

The [graphics sample](../../samples/Else.GraphicsSample/README.md) shows the
complete HLSL and project configuration. Set `ElseSpriteShader` and import
[SpriteShaders.targets](../../src/Else.SdlGpu/SpriteShaders.targets) to embed
a single shader source. DXC emits DXIL and SPIR-V stage resources named
`<name>.vs.dxil`, `<name>.ps.dxil`, `<name>.vs.spv` and `<name>.ps.spv`.
The SDK rebuilds them when the HLSL source or target definition changes.
Games ship the binaries. DXC is needed only at build time.

The fixed vertex layout is clip-space `float2` position, `float2` UV and
`float4` RGBA tint at `TEXCOORD0`, `TEXCOORD1` and `TEXCOORD2`.
Use `VSMain` and `PSMain` with the supplied build target. The fragment
texture and sampler use `t0, space2` and `s0, space2`, paired with
`vk::combinedImageSampler` when compiling SPIR-V. Declare any fragment
parameters as one block in `b0, space3` with one `float4` per slot in the
exact C# declaration order. Float parameters use the x lane, and color
parameters use RGBA normalized to 0–1. Omit the block for shaders with
no parameters. Up to eight slots are supported. Shader metadata is declared
by the application, and the pipeline reports native creation failures.

The shader accepts one sprite texture and this fixed layout. Metal shader
compilation remains pending. See the
[SDL resource-binding rules](https://wiki.libsdl.org/SDL3/SDL_CreateGPUShader).
