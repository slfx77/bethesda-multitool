#include "level_vanburen.hlsli"

struct LevelInput
{
    float3 Position : POSITION;
    float4 Color : COLOR0;          // the document's: linear light, the alpha as it is
    float2 Texture : TEXCOORD0;
    float2 Light : TEXCOORD1;
};

float3 LinearToDisplay(float3 value)
{
    return float3(
        value.r <= 0.0031308 ? value.r * 12.92 : 1.055 * pow(value.r, 1.0 / 2.4) - 0.055,
        value.g <= 0.0031308 ? value.g * 12.92 : 1.055 * pow(value.g, 1.0 / 2.4) - 0.055,
        value.b <= 0.0031308 ? value.b * 12.92 : 1.055 * pow(value.b, 1.0 / 2.4) - 0.055);
}

LevelVertex main(LevelInput input)
{
    LevelVertex output;
    output.Position = mul(float4(input.Position, 1.0), uViewProjection);
    output.vColor = float4(LinearToDisplay(saturate(input.Color.rgb)), input.Color.a);
    output.vTexture = input.Texture;
    output.vLight = input.Light;
    return output;
}
