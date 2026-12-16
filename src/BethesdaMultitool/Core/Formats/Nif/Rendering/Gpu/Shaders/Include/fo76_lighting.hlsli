// Fallout 76 surface light, read from the shipped shaders012.fxp (docs/formats/reference/fallout4-fallout76.md, Fallout 76
// surface light):
//   DFPrePass 0416   the surface: F0 = _r decoded through its stored format (a one-channel file stands for gray), albedo =
//                    color x (1 - F0), smoothness = _l.r stored as lerp(0.25, 0.99, _l.r), occlusion = _l.g. The 47 hair
//                    programs (e.g. 0288) read no _r: their F0 is 0.01.
//   DFLight 0002     the sun: E = color x NL x shadow, albedo x E, highlight E x F x D x V / 4 with a = (1 - smoothness)^2.
//   DFLight 0018, DFTLLighting 0000 the lamps: the same.
//   DFComposite 0020 the reflection: eight samples of the reflected surroundings, each F x VH x NR x V / NH x horizon.
//   DFComposite 0029 the occlusion of the reflection; 0032: occlusion x (albedo x surroundings x 1.2 + the lit albedo x 0.85).
// Every amount here is linear light, relative to this renderer's lights: its sun color is 0.85 times the game's and its
// ambient 1.2 times the surroundings. The highlight and the reflection are therefore divided by those numbers.

#ifndef FO76_LIGHTING_HLSLI
#define FO76_LIGHTING_HLSLI

#include "fo4_lighting.hlsli"

static const float kFo76SunShare = 0.85;
static const float kFo76AmbientShare = 1.2;
static const float kFo76HairReflectance = 0.01;

struct Fo76Surface
{
    bool Active;
    float3 F0;
    float Roughness;
    float Occlusion;
    float3 View; // toward the eye
};

// The surface of the pixel being shaded; the placed lights add their highlights while they add their diffuse light.
static Fo76Surface gFo76Surface = (Fo76Surface)0;
static float3 gFo76PlacedHighlight = float3(0.0, 0.0, 0.0);

float Fo76Roughness(float smoothness)
{
    return 1.0 - lerp(0.25, 0.99, saturate(smoothness));
}

float3 Fo76Fresnel(float3 f0, float cosine)
{
    return f0 + (1.0 - f0) * exp2(-12.537889 * cosine);
}

// DFLight 0002: the highlight for one unit of E, so the caller multiplies it by the light, NL and the shadow.
float3 Fo76Highlight(float3 N, float3 L, float3 V, float3 f0, float roughness)
{
    float3 H = normalize(V + L);
    float NL = max(dot(N, L), 0.0);
    float NV = max(dot(N, V), 0.0);
    float NH = max(dot(N, H), 0.0);
    float VH = max(dot(V, H), 0.0);
    float a = roughness * roughness;
    float a2 = a * a;
    float d = NH * NH * (a2 - 1.0) + 1.0;
    float k = a * 0.5;
    float visibility = 1.0 / ((NL * (1.0 - k) + k) * (NV * (1.0 - k) + k));
    return Fo76Fresnel(f0, VH) * (a2 * 0.31831 / (d * d) * visibility * 0.25);
}

// DFComposite 0020: the mean of its samples over one even surrounding is F0 x + y. A fit to the integral over roughness
// 0.01 to 0.75 (root mean square 0.014 for x + y and 0.008 for y; up to 0.13 off at grazing angles).
float2 Fo76ReflectionWeights(float roughness, float NV)
{
    float r = roughness;
    float r2 = r * r;
    float t = NV / (0.1539 * r + 0.3143 * r2 + 0.001);
    float sum = 1.0 + r2 * (-0.6104 + NV * (-0.0673 + 0.6343 * NV)) +
        r2 * r2 * (0.5401 + NV * (-0.5637 - 0.8233 * NV)) - (0.6128 - 0.4959 * r) * t * exp2(-t);
    float edge = (1.0 - 2.9913 * r + 2.3131 * r2) * exp2((-12.5379 + 19.9707 * r - 22.3957 * r2) * NV) +
        r2 * (0.0325 - 0.0362 * NV);
    return saturate(float2(sum - edge, edge));
}

// DFComposite 0029: how much of the reflection an occluded surface keeps.
float Fo76ReflectionOcclusion(float NV, float occlusion)
{
    float open = NV + occlusion;
    return saturate(open * open + occlusion - 1.0);
}

#endif
