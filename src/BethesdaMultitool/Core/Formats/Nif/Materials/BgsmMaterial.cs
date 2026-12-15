// Bethesda material file parser (.bgsm = lighting, .bgem = effect), ported from fo76utils (MIT)
// src/bgsmfile.cpp. Fallout 4 and Fallout 76 NIFs don't carry an inline BSShaderTextureSet ref on
// their BSLightingShaderProperty; instead the shader's Name points at a material file under
// materials\ whose texture paths (diffuse, normal, ...) drive rendering.
//
// Beyond texture paths, the render-state fields the engine gives material priority over the NIF's
// inline properties are decoded: the alpha block (opacity, blend enable + modes, test enable +
// threshold), two-sided, and — for lighting materials — specular color/strength/smoothness,
// emissive, environment mapping, and the common-header UV offset/scale.

using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>
///     Parses the texture-path table of a Fallout 4 / Fallout 76 BGSM/BGEM material file. The slots
///     follow the BGSMFile convention (0 = diffuse, 1 = normal, 2 = glow, 3 = gradient, 4 = env map,
///     5 = env mask, 6 = specular, 7 = wrinkles, 8 = reflectance, 9 = lighting).
/// </summary>
/// <remarks>
///     Fallout 4 (version 2) field roles are Read (FO4-MATERIALS: C11's emulated BSShaderData::LoadBinary, the
///     precedence in <see cref="Fallout4MaterialPrecedence" />; docs/formats/fallout4-bslighting-materials-20261029.md).
///     The non-gradient Fallout 4 lighting map reads string 3 and discards it: Fallout4.exe puts it in engine slot 3 (the
///     lookup texture), never the environment cube (C13, K8).
///     The scalar properties carry fo76utils' guards (clamps to 0..1, 0..8 or -256..256), which the renderer
///     relies on. Cut-2 package K6: the model reader carries authored values instead, so the parser also keeps
///     each guarded scalar exactly as stored in a <c>Stored*</c> property, read at the same offset in the same
///     pass. On the Fallout 4 archives the guards change 8 opacities, 40 specular strengths, 3 smoothnesses,
///     6 emissive scales, 11 environment scales, 3 base-color scales, 2 lighting influences and 80 falloff
///     values of the 9,635 material files (TestOutput/cut2-k6-fallout4-reader-20261012/receipts/
///     k6-material-census.json).
/// </remarks>
public sealed class BgsmMaterial
{
    /// <summary>Diffuse / albedo texture slot.</summary>
    public const int SlotDiffuse = 0;

    /// <summary>Normal map slot.</summary>
    public const int SlotNormal = 1;

    /// <summary>Glow / emissive texture slot.</summary>
    public const int SlotGlow = 2;

    private const int SlotCount = 11;

    private readonly string?[] _paths = new string?[SlotCount];

    private BgsmMaterial(byte version, bool isEffect)
    {
        Version = version;
        IsEffect = isEffect;
    }

    /// <summary>Material file version byte (2 = Fallout 4, 20–23 = Fallout 76).</summary>
    public byte Version { get; }

    /// <summary>True for an effect material (<c>.bgem</c> / BGEM magic), false for lighting (<c>.bgsm</c>).</summary>
    public bool IsEffect { get; }

    /// <summary>Diffuse texture path (archive-relative, as stored in the material), or null.</summary>
    public string? Diffuse => _paths[SlotDiffuse];

    /// <summary>Normal-map texture path, or null.</summary>
    public string? Normal => _paths[SlotNormal];

    /// <summary>Material opacity (engine-clamped 0–8; ≤ 1 in practice).</summary>
    public float Alpha { get; private set; } = 1f;

    /// <summary>The material opacity exactly as stored, before the 0..8 guard of <see cref="Alpha" /> (cut-2 package K6).</summary>
    public float StoredAlpha { get; private set; } = 1f;

    /// <summary>The specular color exactly as stored, before the 0..1 guard (lighting materials; cut-2 package K6).</summary>
    public Vector3 StoredSpecularColor { get; private set; }

    /// <summary>
    ///     The specular strength exactly as stored, before the 0..8 guard and the enable rule of
    ///     <see cref="SpecularStrength" /> (lighting materials; cut-2 package K6).
    /// </summary>
    public float StoredSpecularStrength { get; private set; }

    /// <summary>The smoothness exactly as stored, before the 0..8 guard (lighting materials; cut-2 package K6).</summary>
    public float StoredSmoothness { get; private set; }

    /// <summary>
    ///     The emittance color exactly as stored when the material stores one, before the 0..1 guard and the glow-flag
    ///     gate of <see cref="EmissiveColor" /> (lighting materials; cut-2 package K6).
    /// </summary>
    public Vector3 StoredEmissiveColor { get; private set; }

    /// <summary>
    ///     The emittance multiplier exactly as stored when the material stores one, before the 0..8 guard and the
    ///     glow-flag gate of <see cref="EmissiveScale" /> (lighting materials; cut-2 package K6). Cut-2 package K7: for a
    ///     Fallout 76 file whose emit byte is clear but which names a glow map, the multiplier that follows the emit
    ///     byte (the file stores no emittance color then), which <see cref="EmissiveScale" />'s fallback does not read.
    /// </summary>
    public float StoredEmissiveScale { get; private set; }

    /// <summary>
    ///     True when the file stores an emittance color: its emit byte is set (lighting materials; cut-2 package K7).
    /// </summary>
    public bool StoredEmissiveColorPresent { get; private set; }

    /// <summary>
    ///     The common header's z-write byte (0x2B) is set (cut-2 package K7: a Fallout 76 shader that names a material
    ///     file stores no flags of its own).
    /// </summary>
    public bool ZBufferWrite { get; private set; }

    /// <summary>The common header's z-test byte (0x2C) is set (cut-2 package K7).</summary>
    public bool ZBufferTest { get; private set; }

    /// <summary>The effect base color exactly as stored, before the 0..1 guard (effect materials; cut-2 package K6).</summary>
    public Vector3 StoredBaseColor { get; private set; } = Vector3.One;

    /// <summary>The effect base color scale exactly as stored, before the 0..8 guard (effect materials; cut-2 package K6).</summary>
    public float StoredBaseColorScale { get; private set; } = 1f;

    /// <summary>
    ///     The effect falloff exactly as stored, before the 0..1 guards: start angle, stop angle, start opacity, stop
    ///     opacity (effect materials; cut-2 package K6).
    /// </summary>
    public Vector4 StoredFalloff { get; private set; } = new(1f, 0f, 1f, 0f);

    /// <summary>The effect lighting influence exactly as stored, before the 0..1 guard (cut-2 package K6).</summary>
    public float StoredLightingInfluence { get; private set; } = 1f;

    /// <summary>Static material UV offset from the common BGSM/BGEM header.</summary>
    public Vector2 UvOffset { get; private set; }

    /// <summary>Static material UV scale from the common BGSM/BGEM header.</summary>
    public Vector2 UvScale { get; private set; } = Vector2.One;

    /// <summary>Whether U/V addressing is tiled rather than clamped (common-header flags bits 0/1).</summary>
    public bool TileU { get; private set; }

    public bool TileV { get; private set; }

    /// <summary>Alpha blending enabled.</summary>
    public bool AlphaBlendEnabled { get; private set; }

    /// <summary>Source blend mode (NiAlphaProperty blend-mode enum, 0–10).</summary>
    public byte SourceBlendMode { get; private set; } = 6; // SRC_ALPHA

    /// <summary>Destination blend mode (NiAlphaProperty blend-mode enum, 0–10).</summary>
    public byte DestinationBlendMode { get; private set; } = 7; // INV_SRC_ALPHA

    /// <summary>Alpha testing (cutout) enabled; the engine tests GREATER against the threshold.</summary>
    public bool AlphaTestEnabled { get; private set; }

    /// <summary>Alpha-test reference value (0–255).</summary>
    public byte AlphaTestThreshold { get; private set; } = 128;

    /// <summary>Two-sided (backface culling disabled) — set on most foliage/wire materials.</summary>
    public bool TwoSided { get; private set; }

    /// <summary>
    ///     Decal — coplanar overlay geometry (grime, cracks, posters) the engine draws with a depth
    ///     bias over the surface underneath. Byte 0x2F in the common header (fo76utils loadBGSMFile:
    ///     u32 z-write/z-test/SSR, u8 decal, u8 two-sided), identical in BGSM v2/v20+ and BGEM.
    /// </summary>
    public bool Decal { get; private set; }

    /// <summary>
    ///     The Fallout 4 (version 2) model-space normals byte, which follows the emittance block: after the emit enable
    ///     byte, the emittance color when it is set, and the emittance multiplier (cut-2 package K6; an independent
    ///     walker tiles 9,635 of 9,635 retail material files under that layout and finds the byte set on 3 of 8,911
    ///     BGSM files: TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-material-census.json). Cut-2 package K7: the
    ///     same byte of a Fallout 76 version-22 file, read only when the file's lighting tail tiles exactly (set on 3 of
    ///     25,888 retail files: TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-material-census.json). False for
    ///     the other Fallout 76 versions and for a file too short to hold it.
    /// </summary>
    public bool ModelSpaceNormals { get; private set; }

    /// <summary>
    ///     The Facegen byte of a Fallout 4 (version 2) lighting file, 28 bytes before its end: the tail after Glowmap is
    ///     the environment window and eye bytes, Hair, Hair Tint Color, Tree, Facegen, SkinTint, Tessellate, five
    ///     tessellation floats, the palette scale and SkewSpecularAlpha. False for every other file.
    /// </summary>
    public bool StoredFacegen { get; private set; }

    /// <summary>
    ///     The SkinTint byte of a lighting file: the game colors this surface with the actor's body tint. It stands 27
    ///     bytes before the end of a Fallout 4 file (version 2, see <see cref="StoredFacegen" />) and 8 before the end of
    ///     a Fallout 76 file (20 to 23), whose tail has no tessellation floats but a terrain byte. False for every other
    ///     file, and for a terrain file, whose tail is longer.
    /// </summary>
    public bool StoredSkinTint { get; private set; }

    /// <summary>
    ///     The Hair byte of a lighting file, 42 bytes before the end of a Fallout 4 file and 23 before the end of a
    ///     Fallout 76 file: the game lights this surface as hair. False for every other file and for a terrain file.
    /// </summary>
    public bool StoredHair { get; private set; }

    /// <summary>
    ///     String 8 of a Fallout 76 lighting file, the direction of the strands (<c>_f.dds</c>), or null. A Fallout 4
    ///     file names the same kind of texture in its glow slot.
    /// </summary>
    public string? StrandMap => GetTexturePath(10);

    /// <summary>
    ///     The glowmap byte of a lighting file: for Fallout 4 (version 2) 45 bytes before the end, for a Fallout 76
    ///     version-22 file located by the file's own layout (cut-2 package K7; <see cref="ReadFallout76Tail" />). Null for
    ///     any other file, a file too short to hold it, or a tail that does not tile. The renderer-facing
    ///     gate of <see cref="EmissiveEnabled" /> reads the byte 24 bytes before the end instead, which a terrain file
    ///     (whose three terrain floats follow) does not keep there.
    /// </summary>
    public bool? StoredGlowmap { get; private set; }

    /// <summary>
    ///     True when the file's emission is on by its stored bytes: the glowmap byte (<see cref="StoredGlowmap" />, else
    ///     the renderer-facing EOF-relative read) and an emission payload (an emittance color, or for Fallout 76 a glow
    ///     map), before any guard (cut-2 package K7).
    /// </summary>
    public bool StoredEmissiveEnabled { get; private set; }

    /// <summary>
    ///     The grayscale-to-palette scale of a Fallout 76 version-22 lighting file exactly as stored, located by the
    ///     file's own layout (cut-2 package K7), or null; <see cref="GradientMapV" /> is the renderer's guarded,
    ///     EOF-relative read.
    /// </summary>
    public float? StoredGrayscaleToPaletteScale { get; private set; }

    /// <summary>The terrain byte of a Fallout 76 version-22 lighting file whose tail tiles (cut-2 package K7).</summary>
    public bool Terrain { get; private set; }

    /// <summary>Specular lighting enabled (lighting materials only).</summary>
    public bool SpecularEnabled { get; private set; }

    /// <summary>Specular color, each channel 0–1 (lighting materials only).</summary>
    public Vector3 SpecularColor { get; private set; }

    /// <summary>Specular strength/mult (0–8; FO76 stores 1 when enabled).</summary>
    public float SpecularStrength { get; private set; }

    /// <summary>Specular smoothness (0–8; ≤ 1 in practice — NOT an exponent).</summary>
    public float SpecularSmoothness { get; private set; }

    /// <summary>
    ///     Grayscale-to-palette texture path (slot 3), or null. When set, the engine REPLACES the
    ///     diffuse RGB with a palette lookup:
    ///     <c>
    ///         palette.Sample(u: diffuse.G, v: GradientMapV ×
    ///         vertexColor.R)
    ///     </c>
    ///     (fo76utils getDiffuseColor_sRGB_G) — rendering the raw diffuse instead
    ///     shows the authoring base (e.g. FO4's lavender bricks).
    /// </summary>
    public string? GradientMap => _paths[3];

    /// <summary>Palette row (V coordinate) for the grayscale-to-palette lookup, 0–1.</summary>
    public float GradientMapV { get; private set; } = 0.5f;

    /// <summary>
    ///     Environment/cubemap texture path (slot 4 — e.g. FO4's
    ///     <c>shared\cubemaps\mipblur_defaultoutside1.dds</c>), or null. Nearly every FO4 metal/gloss
    ///     material sets it; without the reflection term those surfaces read as matte diffuse.
    /// </summary>
    public string? EnvironmentMap => _paths[4];

    /// <summary>
    ///     Environment-map reflection strength (lighting materials only): fo76utils loadBGSMFile's
    ///     <c>envMapScale = min(envScale × specular strength, 8)</c>, where envScale is the FO4
    ///     f32 @58 gated on the enable byte @57 (FO76: constant 1.0) and the strength is the RAW
    ///     value read from the specular block — the engine keeps the product even when the specular
    ///     ENABLE flag is clear (fo76utils zeroes specularColor[3] only after computing this). 0 =
    ///     environment mapping off.
    /// </summary>
    public float EnvironmentMapScale { get; private set; }

    /// <summary>
    ///     BGEM "Effect Lighting" (effect materials only): the effect shader IS lit by the scene like
    ///     a lighting shader — set on world-overlay effects (wall stains/streaks, decal grime). When
    ///     clear, the effect is self-lit (glows, beams). Byte 1 of the 6-byte block that follows the
    ///     texture-path table (fo76utils loadBGEMFile: flags at position−5 after the +6 skip).
    /// </summary>
    public bool EffectLightingEnabled { get; private set; }

    /// <summary>
    ///     BGEM lighting influence (0–1, effect materials only): how strongly scene lighting affects
    ///     the effect when <see cref="EffectLightingEnabled" />. Trails the base-color + falloff
    ///     floats (fo76utils loadBGEMFile). 1 when unread.
    /// </summary>
    public float LightingInfluence { get; private set; } = 1f;

    /// <summary>
    ///     BGEM view-angle falloff enabled (effect materials only): opacity ramps between
    ///     <see cref="FalloffStartOpacity" /> and <see cref="FalloffStopOpacity" /> as |N·V| crosses
    ///     the start/stop angles — what fades an effect plane out at grazing view angles. The engine
    ///     term whose absence rendered crossed-plane mist blobs at FULL opacity on every plane
    ///     (blinding white blooms).
    /// </summary>
    public bool FalloffEnabled { get; private set; }

    /// <summary>Effect base color RGB (0–1 each); multiplies the source texture (effect materials only).</summary>
    public Vector3 BaseColor { get; private set; } = Vector3.One;

    /// <summary>Effect base color scale (0–8); multiplies <see cref="BaseColor" />.</summary>
    public float BaseColorScale { get; private set; } = 1f;

    /// <summary>Falloff start angle — cos(angle) where the opacity ramp begins (fo76utils falloffParams[0]).</summary>
    public float FalloffStartAngle { get; private set; } = 1f;

    /// <summary>Falloff stop angle — cos(angle) where the ramp ends (falloffParams[1]).</summary>
    public float FalloffStopAngle { get; private set; }

    /// <summary>Opacity at/inside the start angle (falloffParams[2]).</summary>
    public float FalloffStartOpacity { get; private set; } = 1f;

    /// <summary>Opacity at/beyond the stop angle (falloffParams[3]).</summary>
    public float FalloffStopOpacity { get; private set; }

    /// <summary>
    ///     Effective emissive (glow) enablement (lighting materials only). This requires both the
    ///     EOF-relative BGSM glow flag and a valid explicit or FO76 glow-map fallback payload.
    /// </summary>
    public bool EmissiveEnabled { get; private set; }

    /// <summary>Alias for <see cref="EmissiveEnabled" />.</summary>
    public bool GlowEnabled => EmissiveEnabled;

    /// <summary>Emissive color RGB, each channel 0–1 (lighting materials only).</summary>
    public Vector3 EmissiveColor { get; private set; }

    /// <summary>Emissive scale (0–8).</summary>
    public float EmissiveScale { get; private set; }

    /// <summary>
    ///     The nine texture strings of a Fallout 4 (version 2) lighting file in file order, each exactly as stored
    ///     (trimmed at its first NUL; empty for an empty string), or an empty list for any other file or a table that
    ///     does not fit. Fallout4.exe puts string i in engine slot [0, 1, 7, 3, 4, 2, 6, 5, 8][i] (C13; FO4-MATERIALS).
    /// </summary>
    public IReadOnlyList<string> Fallout4TextureStrings { get; private set; } = [];

    /// <summary>File byte 57, the environment-mapping enable, as stored (Fallout 4 lighting files; FO4-MATERIALS C11).</summary>
    public bool StoredEnvironmentEnabled { get; private set; }

    /// <summary>
    ///     The f32 at file byte 58, the environment scale, read whatever byte 57 says (Fallout 4 lighting files;
    ///     FO4-MATERIALS C11). <see cref="EnvironmentMapScale" /> keeps fo76utils' product for Fallout 76's route.
    /// </summary>
    public float StoredEnvironmentScale { get; private set; }

    /// <summary>The editor alpha-reference byte (strings end + 0): NiAlphaProperty bit 15 (FO4-MATERIALS R3).</summary>
    public bool StoredEditorAlphaReference { get; private set; }

    /// <summary>The rim-lighting byte (strings end + 1), as stored.</summary>
    public bool StoredRimLighting { get; private set; }

    /// <summary>The rim power (strings end + 2), as stored.</summary>
    public float StoredRimPower { get; private set; }

    /// <summary>The backlight power (strings end + 6), as stored: the light pass's back-light weight (FO4-MATERIALS R6).</summary>
    public float StoredBackLightPower { get; private set; }

    /// <summary>The subsurface-lighting byte (strings end + 10), as stored.</summary>
    public bool StoredSubsurfaceLighting { get; private set; }

    /// <summary>The subsurface rolloff (strings end + 11), as stored; Fallout4.exe writes 0 when the byte is clear (K1).</summary>
    public float StoredSubsurfaceRolloff { get; private set; }

    /// <summary>The fresnel power (strings end + 36), as stored. The deferred light pass uses a literal F0 0.2 instead.</summary>
    public float StoredFresnelPower { get; private set; }

    /// <summary>Texture path for an arbitrary slot (0–9), or null.</summary>
    public string? GetTexturePath(int slot)
    {
        return (uint)slot < SlotCount ? _paths[slot] : null;
    }

    /// <summary>
    ///     Parses a BGSM/BGEM material's texture paths. Returns null if the buffer is not a recognized
    ///     Fallout 4 / Fallout 76 material file.
    /// </summary>
    public static BgsmMaterial? Parse(byte[] data)
    {
        if (data is null || data.Length < 64)
        {
            return null;
        }

        // Magic: "BGSM" (lighting) or "BGEM" (effect); the 3rd byte distinguishes them.
        if (data[0] != (byte)'B' || data[1] != (byte)'G' || data[3] != (byte)'M' ||
            (data[2] != (byte)'S' && data[2] != (byte)'E'))
        {
            return null;
        }

        var isEffect = data[2] == (byte)'E';
        var version = data[4];
        var isFallout4 = version == 2;
        var isFallout76 = (version & 0xFC) == 20; // 20..23
        if (!isFallout4 && !isFallout76)
        {
            return null; // v0 (material data embedded in the NIF) and Starfield .mat are out of scope
        }

        // The texture-path section position and the nibble-packed slot map are both version-gated,
        // and the "gradient map enabled" flag byte selects between two maps (per fo76utils bgsmfile.cpp).
        ulong texturePathMap;
        int pos;
        if (isFallout4)
        {
            var gradient = data[62] != 0;
            if (isEffect)
            {
                texturePathMap = gradient ? 0x00051430UL : 0x000514F0UL;
            }
            else
            {
                // FO4-MATERIALS K8: string 3 is the lookup texture (engine slot 3), never the environment cube. The
                // non-gradient map reads it and discards it (nibble F) instead of sending it to slot 4.
                texturePathMap = gradient ? 0x0000000F7F243610UL : 0x0000000F7F24F610UL;
            }

            pos = 63;
        }
        else
        {
            var gradient = data[58] != 0;
            if (isEffect)
            {
                texturePathMap = gradient ? 0xF9851430UL : 0xF98514F0UL;
                if (version >= 21)
                {
                    texturePathMap |= 0x000000FF00000000UL;
                }
            }
            else
            {
                texturePathMap = gradient ? 0x000000FA98723F10UL : 0x000000FA9872FF10UL;
            }

            pos = 60;
        }

        var material = new BgsmMaterial(version, isEffect);
        // fo76utils BGSMFile::loadBGSMFile: flags u32 @8, then (offsetU, offsetV, scaleU, scaleV)
        // @12. Keep authored values losslessly within the engine's own [-256,256] guard range.
        var commonFlags = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));
        material.TileU = (commonFlags & 1u) != 0;
        material.TileV = (commonFlags & 2u) != 0;
        material.UvOffset = new Vector2(
            ReadClamped(data, 12, -256f, 256f), ReadClamped(data, 16, -256f, 256f));
        material.UvScale = new Vector2(
            ReadClamped(data, 20, -256f, 256f), ReadClamped(data, 24, -256f, 256f));
        material.ReadAlphaBlock(data);
        if (isFallout4 && !isEffect)
        {
            material.ReadFallout4TextureStrings(data, pos);
            material.StoredEnvironmentEnabled = data[57] != 0;
            material.StoredEnvironmentScale = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(58));
        }

        var endPos = material.ReadTexturePaths(data, pos, texturePathMap);
        if (isEffect)
        {
            material.ReadEffectParams(data, endPos, isFallout4, version);
        }
        else
        {
            // Environment-map scale prefix (fo76utils loadBGSMFile): FO4 = f32 @58 when the enable
            // byte @57 is set; FO76 = constant 1.0 (its BGSM path map carries no envmap slot, so the
            // scale only matters if a slot-4 path ever appears). Combined with the raw specular
            // strength inside ReadLightingParams.
            var envScale = 0f;
            if (!isFallout4)
            {
                envScale = 1f;
            }
            else if (data.Length >= 62 && data[57] != 0)
            {
                envScale = Math.Clamp(
                    BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(58)), 0f, 8f);
            }

            // The source material's final glow gate is independent from the local emit payload:
            // FO4 v2 stores it at EOF-45, FO76 v20-23 at EOF-24 (fo76utils loadBGSMFile).
            // Keep it bounds-checked so a truncated tail can never enable emissive rendering.
            var glowFlagOffset = data.Length - (isFallout4 ? 45 : 24);
            var glowFlag = glowFlagOffset >= 0 && data[glowFlagOffset] != 0;
            if (isFallout4 && glowFlagOffset >= endPos)
            {
                material.StoredGlowmap = glowFlag;
                material.StoredFacegen = data[^28] != 0;
                material.StoredSkinTint = data[^27] != 0;
                material.StoredHair = data[^42] != 0;
            }
            else if (!isFallout4 && glowFlagOffset >= endPos)
            {
                material.StoredSkinTint = data[^1] == 0 && data[^8] == 1;
                material.StoredHair = data[^1] == 0 && data[^23] == 1;
            }

            material.ReadLightingParams(data, endPos, version, envScale, glowFlag);

            // Grayscale-to-palette row: an EOF-relative float (fo76utils loadBGSMFile), meaningful
            // only when the gradient slot was populated.
            var gradOffset = data.Length - (isFallout4 ? 5 : 6);
            if (material.GradientMap is not null && gradOffset >= 0 && gradOffset + 4 <= data.Length)
            {
                material.GradientMapV = Math.Clamp(
                    BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(gradOffset)), 0f, 1f);
            }
        }

        return material;
    }

    /// <summary>
    ///     Reads the alpha/cull block from the fixed common header (identical layout in BGSM v2, BGSM
    ///     v20+, and BGEM per fo76utils loadBGSMFile): opacity f32 @0x1C, blend enable u8 @0x20, source
    ///     blend u32 @0x21, destination blend u32 @0x25, alpha-test threshold u8 @0x29, alpha-test enable
    ///     u8 @0x2A, then (skipping z-write/z-test/SSR u32 @0x2B) decal u8 @0x2F and two-sided u8 @0x30.
    /// </summary>
    private void ReadAlphaBlock(byte[] data)
    {
        StoredAlpha = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(0x1C));
        Alpha = Math.Clamp(StoredAlpha, 0f, 8f);
        AlphaBlendEnabled = data[0x20] != 0;
        SourceBlendMode = (byte)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x21)) & 15);
        DestinationBlendMode = (byte)(BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(0x25)) & 15);
        AlphaTestThreshold = data[0x29];
        AlphaTestEnabled = data[0x2A] != 0;
        ZBufferWrite = data[0x2B] != 0;
        ZBufferTest = data[0x2C] != 0;
        Decal = data[0x2F] != 0;
        TwoSided = data[0x30] != 0;
    }

    /// <summary>
    ///     Reads the specular + emissive section that follows the texture-path table in lighting (.bgsm)
    ///     materials (fo76utils loadBGSMFile lines 331-361): skip 15 (FO4) / 24 (FO76) enable-flag bytes,
    ///     u8 specular enable, f32×4 specular color RGB + strength, f32 smoothness; then skip 28/30 bytes,
    ///     the root-material string + 1 aniso byte, u8 emit enable → f32×4 emissive color RGB + scale.
    ///     FO76 emits a scalar scale with white RGB when the explicit byte is clear but slot 2 is populated.
    ///     The payload is effective only when the EOF-relative glow flag is also set. Short data fails closed.
    /// </summary>
    private void ReadLightingParams(byte[] data, int pos, byte version, float envScale, bool glowFlag)
    {
        var isFallout4 = version == 2;
        // Emissive fields must not inherit an apparent glow from partial or disabled material data.
        EmissiveEnabled = false;
        EmissiveColor = Vector3.Zero;
        EmissiveScale = 0f;

        if (isFallout4 && pos + 15 <= data.Length)
        {
            // FO4-MATERIALS C11 (Emulated): editor alpha reference +0, rim lighting +1, rim power +2, backlight +6,
            // subsurface lighting +10, subsurface rolloff +11, read before the 15 bytes are skipped.
            StoredEditorAlphaReference = data[pos] != 0;
            StoredRimLighting = data[pos + 1] != 0;
            StoredRimPower = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 2));
            StoredBackLightPower = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 6));
            StoredSubsurfaceLighting = data[pos + 10] != 0;
            StoredSubsurfaceRolloff = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 11));
        }

        pos += isFallout4 ? 15 : 24;
        if (pos + 21 > data.Length)
        {
            return;
        }

        var specularEnabled = data[pos] != 0;
        pos += 1;
        StoredSpecularColor = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos)),
            BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 4)),
            BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 8)));
        var r = ReadClamped01(data, pos);
        var g = ReadClamped01(data, pos + 4);
        var b = ReadClamped01(data, pos + 8);
        StoredSpecularStrength = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 12));
        var strength = Math.Clamp(StoredSpecularStrength, 0f, 8f);
        pos += 16;
        StoredSmoothness = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos));
        var smoothness = Math.Clamp(StoredSmoothness, 0f, 8f);
        pos += 4;
        if (isFallout4 && pos + 4 <= data.Length)
        {
            StoredFresnelPower = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos));
        }

        // The RAW strength as read — fo76utils computes envMapScale before the specular-enable
        // normalization below, so a specular-disabled material can still reflect.
        EnvironmentMapScale = Math.Min(envScale * strength, 8f);
        SpecularEnabled = specularEnabled;
        SpecularColor = new Vector3(r, g, b);
        if (!specularEnabled)
        {
            SpecularStrength = 0f;
        }
        else
        {
            // FO76 stores a scale here but the engine treats enabled specular as strength 1 (fo76utils).
            SpecularStrength = isFallout4 ? strength : 1f;
        }

        SpecularSmoothness = smoothness;

        // Root-material string + anisotropic-lighting byte sit between specular and emissive.
        pos += isFallout4 ? 28 : 30;
        if (pos + 4 > data.Length)
        {
            return;
        }

        var rootLength = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos));
        pos += 4;
        var remaining = data.Length - pos;
        if (remaining < 1 || rootLength > (uint)(remaining - 1))
        {
            return;
        }

        pos += (int)rootLength + 1;
        // This is the reference reader's full explicit-payload guard. It also applies to FO76's
        // scalar fallback, so an incomplete tail never becomes a usable glow map.
        if (pos + 17 > data.Length)
        {
            return;
        }

        if (isFallout4)
        {
            var modelSpace = pos + (data[pos] != 0 ? 17 : 5);
            ModelSpaceNormals = modelSpace < data.Length && data[modelSpace] != 0;
        }
        else if (version == 22)
        {
            ReadFallout76Tail(data, pos);
        }

        var hasPayload = false;
        if (data[pos] != 0)
        {
            StoredEmissiveColorPresent = true;
            StoredEmissiveColor = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 1)),
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 5)),
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 9)));
            StoredEmissiveScale = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 13));
            EmissiveColor = new Vector3(
                ReadClamped01(data, pos + 1), ReadClamped01(data, pos + 5), ReadClamped01(data, pos + 9));
            EmissiveScale = Math.Clamp(
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 13)), 0f, 8f);
            hasPayload = true;
        }
        else if (!isFallout4 && _paths[SlotGlow] is not null)
        {
            // The 17-byte payload guard above holds here too: flag, then RGB (ignored in this
            // arm — the colour is forced white), then the scale at +13. Reading +1 would take
            // the R channel as the scale, which is 0 for every real FO76 glow-only material.
            EmissiveColor = Vector3.One;
            EmissiveScale = Math.Clamp(
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 13)), 0f, 8f);
            // Cut-2 package K7: with the emit byte clear the file stores no emittance color, so the multiplier is the
            // float right after the byte (measured: every retail Fallout 76 BGSM tiles under that layout). The
            // renderer-facing EmissiveScale above keeps its fallback read unchanged.
            StoredEmissiveScale = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 1));
            hasPayload = true;
        }

        StoredEmissiveEnabled = (StoredGlowmap ?? glowFlag) && hasPayload;
        if (!glowFlag || !hasPayload)
        {
            EmissiveColor = Vector3.Zero;
            EmissiveScale = 0f;
            return;
        }

        EmissiveEnabled = true;
    }

    /// <summary>
    ///     Cut-2 package K7: locates the version-22 lighting tail from the emit byte at <paramref name="emit" /> by the
    ///     file's own layout (the emit byte, the emittance color only when it is set, the emittance multiplier, the
    ///     model-space and external-emittance bytes, the luminance float, the adaptive-emissive byte and three floats,
    ///     five flag bytes, the glowmap byte, the hair byte and tint color, four flag bytes, the grayscale-to-palette
    ///     scale, the skew byte and the terrain byte, then three terrain floats only when that byte is set) and, only
    ///     when that layout ends exactly at the end of the file, records <see cref="ModelSpaceNormals" />,
    ///     <see cref="StoredGlowmap" />, <see cref="StoredGrayscaleToPaletteScale" /> and <see cref="Terrain" />. Every
    ///     retail version-22 BGSM tiles under it (25,888 of 25,888, an independent walker:
    ///     TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-material-census.json); the 150 terrain files carry
    ///     their glowmap byte 36 bytes before the end, not the 24 the renderer-facing read assumes, which disagrees on 3.
    /// </summary>
    private void ReadFallout76Tail(byte[] data, int emit)
    {
        var colorBytes = data[emit] != 0 ? 12 : 0;
        var glowmap = emit + 29 + colorBytes;
        var terrain = glowmap + 23;
        if (terrain >= data.Length || terrain + 1 + (data[terrain] != 0 ? 12 : 0) != data.Length)
        {
            return;
        }

        ModelSpaceNormals = data[emit + 5 + colorBytes] != 0;
        StoredGlowmap = data[glowmap] != 0;
        StoredGrayscaleToPaletteScale = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(glowmap + 18));
        Terrain = data[terrain] != 0;
    }

    /// <summary>
    ///     Reads the effect (.bgem) parameter block that follows the texture-path table (fo76utils
    ///     loadBGEMFile). FO76 (v20+) prefixes it with glass-refraction (v21+: enable u8 → 5 floats,
    ///     v22+ one more) and an env-scale pair (enable u8 + f32); FO4 (v2) has neither. Both then
    ///     skip 6 bytes whose byte[1] is <see cref="EffectLightingEnabled" />, followed by base color
    ///     (4 floats), falloff params (4 floats), and <see cref="LightingInfluence" /> (1 float).
    ///     Best-effort: leaves defaults on a short/odd buffer rather than failing the whole parse.
    /// </summary>
    private void ReadEffectParams(byte[] data, int pos, bool isFallout4, byte version)
    {
        if (!isFallout4)
        {
            if (version >= 21 && pos < data.Length && data[pos++] != 0)
            {
                pos += version >= 22 ? 24 : 20; // glass refraction floats
            }

            if (pos >= data.Length)
            {
                return;
            }

            pos += 1 + 4; // env-map enable byte + scale float (or 4 skipped bytes when disabled)
        }

        pos += 6;
        if (pos > data.Length)
        {
            return;
        }

        EffectLightingEnabled = data[pos - 5] != 0;
        FalloffEnabled = (data[pos - 4] | data[pos - 3]) != 0;

        // Base color (RGB + scale) 16 bytes, falloff params 16 bytes, then lighting influence —
        // the terms the engine multiplies into every effect fragment (fo76utils
        // getDiffuseColor_Effect): rgb ×= baseColor × scale; alpha ×= the |N·V| falloff ramp.
        if (pos + 16 <= data.Length)
        {
            StoredBaseColor = new Vector3(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos)),
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 4)),
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 8)));
            StoredBaseColorScale = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 12));
            BaseColor = new Vector3(
                ReadClamped01(data, pos), ReadClamped01(data, pos + 4), ReadClamped01(data, pos + 8));
            BaseColorScale = Math.Clamp(
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 12)), 0f, 8f);
        }

        if (pos + 32 <= data.Length)
        {
            StoredFalloff = new Vector4(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 16)),
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 20)),
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 24)),
                BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos + 28)));
            FalloffStartAngle = ReadClamped01(data, pos + 16);
            FalloffStopAngle = ReadClamped01(data, pos + 20);
            FalloffStartOpacity = ReadClamped01(data, pos + 24);
            FalloffStopOpacity = ReadClamped01(data, pos + 28);
        }

        var influenceOffset = pos + 32;
        if (influenceOffset + 4 <= data.Length)
        {
            StoredLightingInfluence = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(influenceOffset));
            LightingInfluence = ReadClamped01(data, influenceOffset);
        }
    }

    private static float ReadClamped01(byte[] data, int pos)
    {
        return Math.Clamp(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos)), 0f, 1f);
    }

    private static float ReadClamped(byte[] data, int pos, float min, float max)
    {
        return Math.Clamp(BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(pos)), min, max);
    }

    /// <summary>
    ///     Reads the texture-path strings and returns the position just past the table.
    ///     <paramref
    ///         name="texturePathMap" />
    ///     packs the destination slot numbers four bits at a time (low nibble
    ///     first); a nibble ≥ 11 means "present but unused" — its string is read and discarded. Each entry
    ///     is a u32 length followed by the path bytes.
    /// </summary>
    private int ReadTexturePaths(byte[] data, int pos, ulong texturePathMap)
    {
        while (true)
        {
            var slot = (int)(texturePathMap & 0xF);
            if (pos + 4 > data.Length)
            {
                break;
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos));
            pos += 4;
            if (length > (uint)(data.Length - pos))
            {
                break;
            }

            if (slot < SlotCount)
            {
                var path = ReadPath(data, pos, (int)length);
                if (!string.IsNullOrEmpty(path))
                {
                    _paths[slot] = path;
                }
            }

            pos += (int)length;
            texturePathMap >>= 4;
            if (texturePathMap == 0)
            {
                break;
            }
        }

        return pos;
    }

    /// <summary>
    ///     Records the nine Fallout 4 lighting strings in file order (FO4-MATERIALS; C12's layout: u32 length then the
    ///     bytes, nine times from byte 63). Leaves <see cref="Fallout4TextureStrings" /> empty when the table does not
    ///     fit.
    /// </summary>
    private void ReadFallout4TextureStrings(byte[] data, int pos)
    {
        var strings = new string[9];
        for (var i = 0; i < strings.Length; i++)
        {
            if (pos + 4 > data.Length)
            {
                return;
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos));
            pos += 4;
            if (length > (uint)(data.Length - pos))
            {
                return;
            }

            strings[i] = ReadPath(data, pos, (int)length);
            pos += (int)length;
        }

        Fallout4TextureStrings = Array.AsReadOnly(strings);
    }

    private static string ReadPath(byte[] data, int pos, int length)
    {
        var end = pos;
        var limit = pos + length;
        while (end < limit && data[end] != 0)
        {
            end++;
        }

        return Encoding.ASCII.GetString(data, pos, end - pos).Trim();
    }
}
