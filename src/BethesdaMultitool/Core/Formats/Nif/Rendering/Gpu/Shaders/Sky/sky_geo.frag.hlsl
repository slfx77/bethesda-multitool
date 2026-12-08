// Sky-GEOMETRY fragment shader. One shader, three modes (selected per draw via uScrollMode.z), each
// paired with its own blend-state PSO:
//   mode 0 = atmosphere : authored BlendColor weights, or the fallback horizon->top gradient, OPAQUE.
//   mode 1 = stars      : the star texture on the dome's OWN UVs, ADDITIVE, night-faded.
//   mode 2 = clouds      : the cloud texture on the dome's OWN UVs, ALPHA, tinted + scrolled.
// Sampling the NIF's authored UVs (no gnomonic/stereographic projection) is what kills the tiling and
// the horizon seam. +Z is up.

Texture2D    textures[] : register(t0, space1);
SamplerState sSky       : register(s0);

cbuffer SkyGeo : register(b0)
{
    float4x4 uViewProj;
    float4 uCamPosScale;
    float4 uTintParam;     // rgb = layer tint, a = layer fade/opacity
    float4 uScrollMode;    // xy = cloud UV scroll, z = mode, w = authored atmosphere blend weights
    uint   uTexIndex;      // bindless diffuse index
    uint   uFallbackRamp;  // 1 -> FO3/FNV 3-row fallback horizon ramp
    float  uSkyColorBias;  // Skyrim HNAM[7], added by BSSky shader programs
    float  uStarColorScale;// Skyrim shipped Stars technique 3 = 1.5; other games = 1
    float4 uSkyUpper;      // recovered SKY BlendColor[2]
    float4 uSkyLower;      // recovered SKY BlendColor[1]
    float4 uSkyHorizon;    // recovered SKY BlendColor[0]
};

struct PSInput
{
    float4 Position : SV_Position;
    float3 vDir     : TEXCOORD0;
    float2 vUv      : TEXCOORD1;
    float4 vColor   : COLOR0;    // NIF per-vertex RGBA; ALPHA = the artist-baked cloud-dome horizon fade
};

float4 main(PSInput input) : SV_Target
{
    float3 dir = normalize(input.vDir);
    int mode = (int)(uScrollMode.z + 0.5);

    if (mode == 0)
    {
        if (uScrollMode.w > 0.5)
        {
            // Fallout 3/FNV SKY.vso is exactly:
            //   BlendColor[0] * vertex.r + BlendColor[1] * vertex.g + BlendColor[2] * vertex.b.
            // Vertex RGB therefore stores three blend WEIGHTS, not a literal color. Vertex alpha is the
            // authored coverage. The fixed dome blends over the renderer background.
            // Other candidate domes retain the opaque composition below.
            float3 weighted = (input.vColor.r * uSkyHorizon.rgb)
                            + (input.vColor.g * uSkyLower.rgb)
                            + (input.vColor.b * uSkyUpper.rgb);
            if (uSkyHorizon.w < 0.0)
                return float4(weighted + uSkyColorBias.xxx, input.vColor.a);
            float3 atmosphere = lerp(uSkyHorizon.rgb, weighted, input.vColor.a)
                              + uSkyColorBias.xxx;
            return float4(atmosphere, 1.0);
        }

        // Missing-asset fallback only.
        // FO3/FNV (uFallbackRamp == 1): 3-row elevation ramp over the SAME rows Atmosphere::Update
        // feeds SkyShader::pBlendColor — row0 = SkyColor[8] NAM0 Horizon, row1 = SkyColor[7]
        // SkyLower, row2 = SkyColor[0] SkyUpper, stored UNCONDITIONALLY (no sun-elevation gate on
        // row 0): tools/GhidraProject/atmosphere_decompiled.txt, asm 0x8246884C-0x82468924. The dome
        // must meet the fogged terrain with the authored Horizon row; the 2-row fallback below uses
        // the CPU-shaped HorizonGlow horizon, which collapses to saturated SkyLower at noon (glow=0)
        // — the reported sharp fog/skybox horizon seam. Only the row MAPPING is decompile-grounded;
        // the ~12° Horizon->SkyLower band width approximates the authored dome's row0/row1
        // vertex-weight transition (this procedural fallback mesh carries no authored weights).
        if (uFallbackRamp == 1)
        {
            const float kLowerBandZ = 0.2079; // sin(12°), inside the 10-15° horizon band
            float z = saturate(dir.z);
            float3 band = lerp(uSkyHorizon.rgb, uSkyLower.rgb, saturate(z / kLowerBandZ));
            float3 ramp = lerp(band, uSkyUpper.rgb, saturate((z - kLowerBandZ) / (1.0 - kLowerBandZ)));
            return float4(ramp + uSkyColorBias.xxx, 1.0);
        }

        // Every other game: shaped horizon -> authored sky upper by elevation. Kept BIT-IDENTICAL to
        // the pre-ramp math — the 3-row mapping above is grounded in FNV's decompile only.
        float3 sky = lerp(uTintParam.rgb, uSkyUpper.rgb, saturate(dir.z));
        return float4(sky + uSkyColorBias.xxx, 1.0);
    }

    // Stars / clouds: the NIF's OWN authored UVs (no projection => no tiling stretch, no horizon seam).
    float2 uv = input.vUv + uScrollMode.xy;
    float4 tex = textures[NonUniformResourceIndex(uTexIndex)].Sample(sSky, uv);

    // Retail SKY*.vso treats vertex RGB as weights for three BlendColor rows. Oblivion's selector is read:
    // its Clouds::Initialize overwrites every cloud vertex's RGB with (1,0,0) and keeps the alpha (0x541790;
    // BMT's Tes4SkyCloudRules does the same at load), so the tint is BlendColor0 and the magnitude below
    // is exactly 1 there. The magnitude is kept as the fallback for the games whose cloud selector is
    // unread (FO3/FNV/Skyrim and later): hard-coding R could blacken a cap whose stored selector is B, and
    // multiplying literal RGB would turn one-hot (1,0,0)/(0,0,1) selectors into a red/blue tint. The cloud dome's
    // horizon fade is BAKED INTO that vertex alpha (verified in clouds.nif: cloudcloudy's alpha runs ~2 at
    // the rim/horizon to 255 overhead; CloudClear ~70 -> 255; the horizon bands ~170 flat). So the fade is
    // the mesh's `input.vColor.a`, not a guessed shader smoothstep — and stacked caps blend overhead while
    // their rims vanish into the hazy horizon.
    float vertexWeight = max(input.vColor.r, max(input.vColor.g, input.vColor.b));
    if (mode == 1)
    {
        // Stars: additive (PSO SrcAlpha/One). Texture + vertex + night-fade alpha gate the add.
        // Oldrim Stars technique 3: mad(..., bias), then multiply the complete RGB by c1.x=1.5.
        float3 stars = ((tex.rgb * uTintParam.rgb * vertexWeight) + uSkyColorBias.xxx)
                     * uStarColorScale;
        return float4(stars, tex.a * uTintParam.a * input.vColor.a);
    }

    // Clouds: alpha (PSO SrcAlpha/InvSrcAlpha), tinted by daylight, opacity-scaled, vertex-alpha faded.
    // Clouds: alpha (PSO SrcAlpha/InvSrcAlpha). Color = cloud texture × the weather's PNAM tint (the
    // engine's per-draw cloud color uniform). The per-vertex RGB is intentionally NOT applied — these cap
    // meshes carry a blue-ish vertex tint that reads as a strong red cast, and the PNAM color is the
    // authoritative cloud color. Alpha = texture α × cloudOpacity × the mesh's baked vertex-alpha horizon
    // fade (cloudcloudy ~2 at the rim → 255 overhead), so clouds dense overhead, clean toward the horizon.
    return float4((tex.rgb * uTintParam.rgb * vertexWeight) + uSkyColorBias.xxx,
                  saturate(tex.a * uTintParam.a * input.vColor.a));
}
