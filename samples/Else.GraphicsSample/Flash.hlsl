struct VertexOutput
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    float4 tint : TEXCOORD1;
};

VertexOutput VSMain(float2 position : TEXCOORD0, float2 uv : TEXCOORD1, float4 tint : TEXCOORD2)
{
    VertexOutput result;
    result.position = float4(position, 0, 1);
    result.uv = uv;
    result.tint = tint;
    return result;
}

#ifdef __spirv__
[[vk::combinedImageSampler]]
#endif
Texture2D<float4> Sprite : register(t0, space2);
#ifdef __spirv__
[[vk::combinedImageSampler]]
#endif
SamplerState Sampling : register(s0, space2);

cbuffer Material : register(b0, space3)
{
    float4 FlashAmount;
    float4 FlashColor;
};

float4 PSMain(VertexOutput input) : SV_Target0
{
    float4 color = Sprite.Sample(Sampling, input.uv) * input.tint;
    return float4(lerp(color.rgb, FlashColor.rgb, saturate(FlashAmount.x)), color.a);
}
