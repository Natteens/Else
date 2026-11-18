struct VertexOutput
{
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
};

VertexOutput VSMain(float2 position : TEXCOORD0, float2 uv : TEXCOORD1)
{
    VertexOutput output;
    output.position = float4(position, 0, 1);
    output.uv = uv;
    return output;
}

#ifdef __spirv__
[[vk::combinedImageSampler]]
#endif
Texture2D<float4> Source : register(t0, space2);
#ifdef __spirv__
[[vk::combinedImageSampler]]
#endif
SamplerState PointSampler : register(s0, space2);

float4 PSMain(VertexOutput input) : SV_Target0
{
    float4 color = Source.Sample(PointSampler, input.uv);
    return color.bgra;
}
