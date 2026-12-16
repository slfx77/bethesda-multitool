// Fallout 4 BSLightingShader pixel math, read from the shipped Fallout4 - Shaders.ba2 > ShadersFX\Shaders011.fxp
// (12,844,936 bytes; FO4-MATERIALS, docs/formats/fallout4-bslighting-materials-20261029.md):
//   C25  group 8 DFPrePass PS 0x2 (the G-buffer): BC5 xy = rg * 2 - 1, z = sqrt(1 - min(dot(xy, xy), 1)), z negated
//        on back faces (movc r2.z, v6.x, z, -z), so only the geometric-normal row flips; T and B do not.
//   C27  group 9 DFLight PS 0x201, the dry else branch: Oren-Nayar diffuse with roughness 1 - s (the cos-phi term is
//        the dot of the UNNORMALIZED tangent-plane projections), a Schlick F0 0.2 / Blinn-normalized specular of power
//        2^(10 s + 1), D G F / 4 capped at 15 and times pi, a backscatter term, a back-light term and the rolloff wrap.
//        The diffuse buffer is stored divided by 3; the composite multiplies it by 3, so the pair cancels here.
//   C28  group 10 DFComposite PS 0x28: color = albedo x 3 x diffuse buffer + the light specular + emission + env, with
//        env = cube at lod 6 (1 - s) + z / 512 x 3 x mask x min(1, sqrt(sat(s - 0.3))) x envScale x 3 x diffuse buffer.
//   R19  group 8 DFPrePass PS 0x1040002 (SkinTint): the actor's body color laid over the body texture.
// Every literal is the disassembler's printed value. The two guarded divisions (max(NL, NV) and the G term's vh and
// nv) only avoid a NaN where the GPU would divide by exactly zero; every finite input keeps the engine's value.

#ifndef FO4_LIGHTING_HLSLI
#define FO4_LIGHTING_HLSLI

// rg in [0, 1] (a BC5 UNORM sample); frontFace false on a back face.
float3 Fo4DecodeNormal(float2 rg, bool frontFace)
{
    float2 xy = rg * 2.0 - 1.0;
    float z = sqrt(1.0 - min(dot(xy, xy), 1.0));
    return float3(xy, frontFace ? z : -z);
}

// One directional light of color lightColor. N unit, L toward the light, V toward the eye. s and mask are the
// G-buffer values (saturated, as a UNORM target stores them: Inferred). acc gathers the diffuse buffer (already times
// 3) and spec the light specular buffer.
void Fo4DirectionalLight(float3 N, float3 L, float3 V, float3 lightColor, float3 albedo, float s, float mask,
    float backlight, float rolloff, inout float3 acc, inout float3 spec)
{
    s = saturate(s);
    mask = saturate(mask);
    float roughness = 1.0 - s;
    float NL = dot(N, L);
    float lit = max(NL, 0.0);
    float c = min(lit, 1.0);
    float NV = dot(V, N);

    // Oren-Nayar (C27): sigma^2 = roughness^2.
    float3 viewProjection = V - N * NV;
    float3 lightProjection = L - N * NL;
    float cosPhi = dot(viewProjection, lightProjection);
    float sigma2 = roughness * roughness;
    float A = 1.0 - 0.5 * (sigma2 / (sigma2 + 0.57));
    float B = 0.45 * (sigma2 / (sigma2 + 0.09));
    float denominator = max(NL, NV);
    float tangentTerm = denominator > 0.0
        ? sqrt(saturate((1.0 - NV * NV) * (1.0 - NL * NL))) / denominator
        : 0.0;
    float diffuse = lit * (max(cosPhi, 0.0) * B * tangentTerm + A);

    // Normalized Blinn specular with Schlick F0 0.2 and the Cook-Torrance geometry term (C27).
    float power = exp2(s * 10.0 + 1.0);
    float3 H = normalize(V + L);
    float nv = saturate(NV);
    float vh = saturate(dot(V, H));
    float nh = saturate(dot(H, N));
    float D = (power + 2.0) * 0.159155 * pow(nh, power);
    float m = min(c, nv);
    float G = vh >= 2.0 * nh * m
        ? 2.0 * nh * (nv == m ? 1.0 : c / max(nv, 1e-8)) / max(vh, 1e-8)
        : 1.0 / max(nv, 1e-8);
    float f5 = pow(saturate(1.0 - vh), 5.0);
    float F = min((1.0 - f5) * 0.2 + f5, 1.0);
    float specular = min(G * F * D * 0.25, 15.0) * mask * 3.141593 * c;

    // Backscatter, back light and the rolloff wrap (C27).
    float back = pow(saturate(1.0 - nv), 0.01) * saturate(dot(V, -L)) * c * roughness;
    float wrap = max(saturate((rolloff + NL) / (rolloff + 1.0)) - c, 0.0);
    acc += lightColor * (diffuse + back) +
        lightColor * albedo * (backlight * saturate(-NL)) +
        lightColor * albedo * wrap;
    spec += lightColor * specular;
}

// The lights and colors of this renderer are encoded values; the terms that the games add up are linear amounts.
float3 LightToLinear(float3 encoded) { return pow(max(encoded, 0.0), 2.2); }
float3 LightToEncoded(float3 amount) { return pow(max(amount, 0.0), 1.0 / 2.2); }

// Hair (R20: DFLight PS 0x201's class-1 branch; Fallout 76's shaders012.fxp, program 0002, has the same function). TL and
// TV are the strand direction against the light and the eye, shift in radians. Every amount here is linear light.
float HairStrand(float TL, float TV, float shift, float power)
{
    float s = -TL * cos(shift) - sqrt(1.0 - min(TL * TL, 1.0)) * sin(shift);
    return pow(max(s * TV + sqrt(1.0 - min(TV * TV, 1.0)) * sqrt(saturate(1.0 - s * s)), 0.0), power);
}

// Fallout 4: the light a hair surface takes, never more than source, the gray texel its palette color came from.
float Fo4HairDiffuse(float source, float lit, float TL, float TV)
{
    return min(source, saturate(1.2 * HairStrand(TL, TV, -0.4, 160.0) + lit));
}

// Fallout 4: the sharp highlight on top, in the light's own color.
float Fo4HairHighlight(float lit, float TL, float TV)
{
    return 0.02 * HairStrand(TL, TV, 0.36, 125.0) * min(lit, 1.0);
}

// Fallout 76: the light added to the ordinary diffuse light, before the mask (the strand texture's blue).
float Fo76HairDiffuse(float TL, float TV)
{
    return 0.89 * HairStrand(TL, TV, 1.2, 98.0);
}

float3 Fo4SrgbToLinear(float3 c)
{
    c = saturate(c);
    float3 high = pow((c + 0.055) / 1.055, 2.4);
    return float3(c.r <= 0.04045 ? c.r / 12.92 : high.r, c.g <= 0.04045 ? c.g / 12.92 : high.g,
        c.b <= 0.04045 ? c.b / 12.92 : high.b);
}

float3 Fo4LinearToSrgb(float3 c)
{
    c = saturate(c);
    float3 high = 1.055 * pow(c, 1.0 / 2.4) - 0.055;
    return float3(c.r <= 0.0031308 ? c.r * 12.92 : high.r, c.g <= 0.0031308 ? c.g * 12.92 : high.g,
        c.b <= 0.0031308 ? c.b * 12.92 : high.b);
}

// The SkinTint material's color (R19). The program works in gamma 2.2: s is the texture there and t the stored body
// color (SetupMaterial raises it to 2.2 and the program undoes that), each channel takes the dark or the light half of the
// overlay by t, and the weight mixes the result with the texture in linear light. texel is the sRGB-encoded
// texture value this renderer works with, and so is the result.
float3 Fo4SkinTint(float3 texel, float4 bodyTint)
{
    float3 base = Fo4SrgbToLinear(texel);
    float3 s = pow(base, 0.454545);
    float3 t = bodyTint.rgb;
    float3 dark = 2.0 * s * t + s * s * (1.0 - 2.0 * t);
    float3 light = sqrt(s) * (2.0 * t - 1.0) + 2.0 * s * (1.0 - t);
    float3 toned = pow(max(float3(t.r < 0.5 ? dark.r : light.r, t.g < 0.5 ? dark.g : light.g,
        t.b < 0.5 ? dark.b : light.b), 0.0), 2.2);
    return Fo4LinearToSrgb(lerp(base, toned, bodyTint.a));
}

// The composite's environment weight (C28): 3 x mask x min(1, sqrt(sat(s - 0.3))) x envScale. The caller multiplies
// the cube sample by it and by the diffuse light.
float Fo4EnvironmentWeight(float mask, float s, float envScale)
{
    return 3.0 * saturate(mask) * min(1.0, sqrt(saturate(saturate(s) - 0.3))) * envScale;
}

// The composite's cube lod (C28): 6 (1 - s) + viewDepth x 0.001953 (the printed literal for 1/512).
float Fo4EnvironmentLod(float s, float viewDepth)
{
    return 6.0 * (1.0 - saturate(s)) + viewDepth * 0.001953;
}

// Where the game looks in a material's cube: the opposite of the mirrored direction, V - 2 (N.V) N with V toward the eye.
// The deferred program (DFComposite PS 0x28), the forward one (Lighting PS 0x101) and the effect programs of Fallout 4 and
// 76 agree, and the cube files are painted for it: the sky lies on the -Z face.
float3 Fo4EnvironmentDirection(float3 V, float3 N)
{
    return reflect(V, N);
}

#endif
