using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     The FO3/FNV hair material read from a shape's own shader block: the slot-2 LayerMap path and whether the
///     shape draws the AnisoMap specular program (SM3003) or the plain one (SM3002).
/// </summary>
/// <param name="LayerTexturePath">Texture-set slot 2 (the <c>_hl</c> LayerMap), or null when the slot is empty.</param>
/// <param name="Specular">BSShaderFlags bit 0: SM3003 with the AnisoMap lobe; clear selects SM3002.</param>
internal readonly record struct FalloutHairMaterial(string? LayerTexturePath, bool Specular);

/// <summary>
///     Selects the FO3/FNV hair permutation (SM3002, SM3003 and their shadow and LL siblings) from the NIF shader block
///     alone, so every path that extracts the shape (actor hair, eyebrow head parts, creature parts, the raw NIF
///     viewer and world references) carries it. Oblivion, Skyrim and later NIFs never resolve it (BsVersion gate).
/// </summary>
internal static class FalloutHairMaterialPolicy
{
    /// <summary>
    ///     The AnisoMap the SM3003 family samples at s4. Fallout3.exe builds "%saniso.dds" into DAT_0131a4a8
    ///     (fo3_decomp2.txt:1794-1797, function at 0x00B66CB0) with the prefix Data\Textures\Effects\
    ///     (fo3_decomp2.txt:1624-1625); the only aniso.dds in either game is this path (BC3, 256 x 256, 9 mips).
    /// </summary>
    internal const string AnisoTexturePath = @"textures\effects\aniso.dds";

    /// <summary>
    ///     TextureState.w tag of SM3002 (hair without specular): tinted lerp(Base, Layer, Layer.a), no specular
    ///     term (SM3002.pso:151-158). Clear of every other tag (-1 default, -2/-3/-5/-6 Starfield, -4 Skyrim hair).
    /// </summary>
    internal const float TextureState = -7f;

    /// <summary>
    ///     TextureState.w tag of SM3003 (hair with specular): SM3002's albedo plus the two-lobe AnisoMap sun term
    ///     (SM3003.pso:68-116, 247-253). Demoted to <see cref="TextureState" /> while the AnisoMap is not resident.
    /// </summary>
    internal const float SpecularTextureState = -8f;

    // BSShaderFlags bits read by BSShaderPPLightingProperty::ClarifyShader (Xbox 0x82A40890,
    // nif_shader_parity_decompiled_xbox360.txt:930; flags1 = property +0x20, flags2 = +0x24).
    private const uint SpecularFlag = 1u << 0;

    // flags1 bit 14 sets shader type 1 and returns before the Hair test (1104-1108).
    private const uint EarlyExitShaderFlag = 1u << 14;

    // flags1 bit 11 has its own branch (1109-1125) ahead of the Hair test. Excluding it is a STATED ASSUMPTION, not a
    // read fact (DESIGN-2 OPEN 12): with the Lighting30 switch cRam832b3703 set that branch builds the same 0x114-byte
    // object through 0x82AA40A8 as Hair (1110-1116), with it clear the shape takes type 15 (1118), and the PC default
    // of the switch is unread.
    private const uint Bit11ShaderFlag = 1u << 11;

    // flags2 bit 1 sets shader type 1 and returns before the Hair test (1104-1108).
    private const uint EarlyExitShaderFlag2 = 1u << 1;

    /// <summary>
    ///     Resolves the FO3/FNV hair material of one shape, or null when the shape is not one. The shape must be a
    ///     classic PP block (BsVersion 27 to 34, the gate of <see cref="NifLighting30EmissionPolicy" />) whose flags
    ///     carry Hair (bit 18), and none of ClarifyShader's earlier exits may apply: once Hair is reached the
    ///     property always allocates the 0x114-byte hair object and returns func_0x82aa40a8(new, this) (1126-1133).
    /// </summary>
    /// <param name="nif">Parsed NIF header; only its BS version is read.</param>
    /// <param name="metadata">The shape's shader block metadata, or null when the shape has none.</param>
    /// <returns>The hair material, or null for every other shape.</returns>
    internal static FalloutHairMaterial? Resolve(NifInfo nif, NifShaderTextureMetadata? metadata)
    {
        ArgumentNullException.ThrowIfNull(nif);
        if (nif.BsVersion <= 26 || nif.BsVersion > 34 ||
            metadata is not { ShaderFlags: { } flags } ||
            metadata.PropertyType is not ("BSShaderPPLightingProperty" or "Lighting30ShaderProperty"))
        {
            return null;
        }

        var flags2 = metadata.ShaderFlags2 ?? 0u;
        if ((flags & NifLighting30EmissionPolicy.HairShaderFlag) == 0 ||
            (flags2 & EarlyExitShaderFlag2) != 0 ||
            (flags & EarlyExitShaderFlag) != 0 ||
            (flags & Bit11ShaderFlag) != 0)
        {
            return null;
        }

        // Slot 2 is the LayerMap for the Hair permutation (NifLighting30EmissionPolicy keeps it off the glow route).
        var layer = string.IsNullOrWhiteSpace(metadata.GlowMapPath) ? null : metadata.GlowMapPath;

        // Program choice: the Specular bit selects SM3003 (and 015), clear selects SM3002 (and 014). Read from the
        // program contents and the family's even/odd pattern; the pass-id table is not named yet (DESIGN-2 OPEN 1).
        return new FalloutHairMaterial(layer, (flags & SpecularFlag) != 0);
    }

    /// <summary>
    ///     The TextureState.w tag chosen from the material alone, never from a texture path or residency, so the
    ///     frozen texture-state chain holds no residency fact.
    /// </summary>
    internal static float ResolveTextureState(FalloutHairMaterial hair) =>
        hair.Specular ? SpecularTextureState : TextureState;

    /// <summary>
    ///     Applies AnisoMap residency outside the frozen chain: a SM3003 tag whose AnisoMap is not resident draws as
    ///     SM3002, so the shader never samples a missing AnisoMap. Every other tag is returned unchanged.
    /// </summary>
    internal static float ApplyAnisoResidency(float textureStateW, bool anisoResident) =>
        textureStateW == SpecularTextureState && !anisoResident ? TextureState : textureStateW;

    /// <summary>
    ///     Whether a world draw's sun specular takes the classic specular-LOD fade (ClassicSpecularLodFade): the
    ///     generic sun term (Specular.w above 0, NifSpecularPolicy) or the SM3003 AnisoMap lobe (TextureState.w
    ///     <see cref="SpecularTextureState" />), whose Specular.w NifSpecularPolicy leaves at 0. The fade stands for
    ///     the lobe's LightData[1].w scale (SM3003.pso:70, 247-248; DESIGN-2 OPEN 3), so without this a distant hair
    ///     draw would keep its full highlight.
    /// </summary>
    /// <param name="specular">The draw's packed Specular lanes.</param>
    /// <param name="textureState">The draw's TextureState after AnisoMap residency (a demoted -7 has no lobe).</param>
    /// <returns>True when the fade applies to the draw.</returns>
    internal static bool TakesSpecularLodFade(Vector4 specular, Vector4 textureState) =>
        specular.W > 0f || textureState.W == SpecularTextureState;
}
