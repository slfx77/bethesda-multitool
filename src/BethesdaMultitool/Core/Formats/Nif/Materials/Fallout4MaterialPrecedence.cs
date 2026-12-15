using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Materials;

/// <summary>The engine default a Fallout 4 texture slot takes when its path is empty (FO4-MATERIALS rule R2).</summary>
internal enum Fallout4EngineTextureDefault
{
    /// <summary>The slot holds a path, or no default is loaded for it.</summary>
    None = 0,

    /// <summary>The linear RGBA8 0xffff0080 texture at BSShaderManager state+0x110 (slots 0 and 3).</summary>
    Diffuse = 1,

    /// <summary>The NormalMap default 0xffff8080 at state+0x108 (slots 1 and 2). BMT draws the geometric normal.</summary>
    Normal = 2,

    /// <summary>White 0xffffffff, which replaces the NormalMap default in the smooth/spec slot 7.</summary>
    White = 3,

    /// <summary><c>Textures\Shared\Cubemaps\EyeCubeMap.dds</c> (state+0xd8) for an empty slot 4 under environment mapping.</summary>
    EyeCube = 4
}

/// <summary>A shape's NiAlphaProperty as Fallout4.exe holds it: the u16 flags and the threshold byte.</summary>
/// <param name="Flags">Bit 0 blend, bits 1 to 4 source factor, 5 to 8 destination factor, 9 test, 10 to 12 function, 15 editor reference.</param>
/// <param name="Threshold">The test reference byte.</param>
internal readonly record struct Fallout4AlphaPropertyState(ushort Flags, byte Threshold)
{
    /// <summary>The NiAlphaProperty constructor's flags (0x1401d11b0): test function ALWAYS, no blend, no test.</summary>
    public const ushort ConstructorFlags = 0x00EC;

    public bool BlendEnabled => (Flags & 1) != 0;

    public bool TestEnabled => (Flags & 0x200) != 0;

    public byte SourceFactor => (byte)((Flags >> 1) & 15);

    public byte DestinationFactor => (byte)((Flags >> 5) & 15);

    public byte TestFunction => (byte)((Flags >> 10) & 7);
}

/// <summary>The NiAlphaProperty after ApplyMaterialData (rule R3): null when the shape has none.</summary>
/// <param name="State">The property, or null.</param>
/// <param name="Created">True when the material file created it.</param>
/// <param name="Removed">True when the material file removed the block's.</param>
internal sealed record Fallout4AlphaResolution(Fallout4AlphaPropertyState? State, bool Created, bool Removed);

/// <summary>
///     The block-side inputs of a Fallout 4 BSLightingShaderProperty (BS 130) and its shape's NiAlphaProperty, read by
///     NifShaderTexturePropertyReader in Fallout4.exe's field order (BSLightingShaderProperty::LoadBinary 0x1427cc380).
/// </summary>
internal sealed record Fallout4LightingBlockFacts
{
    /// <summary>The NiObjectNET Name exactly as stored (no extension filter), or null.</summary>
    public string? MaterialName { get; init; }

    public uint ShaderType { get; init; }

    public uint Flags1 { get; init; }

    public uint Flags2 { get; init; }

    /// <summary>The inline BSShaderTextureSet's paths in its own (engine) slot order; empty without one.</summary>
    public IReadOnlyList<string?> TextureSet { get; init; } = [];

    /// <summary>The shape's NiAlphaProperty, or null when it has none.</summary>
    public Fallout4AlphaPropertyState? AlphaProperty { get; init; }

    public float Alpha { get; init; } = 1f;

    public float Smoothness { get; init; }

    public float SpecularStrength { get; init; }

    /// <summary>Backlight Power, stored only when Rimlight Power is float32 max (C7); null otherwise.</summary>
    public float? BacklightPower { get; init; }

    public float SubsurfaceRolloff { get; init; }

    public Vector2 UvOffset { get; init; }

    public Vector2 UvScale { get; init; } = Vector2.One;

    public uint TextureClampMode { get; init; }

    /// <summary>The Environment Map shader type's Environment Map Scale; null for every other type.</summary>
    public float? EnvironmentMapScale { get; init; }
}

/// <summary>The resolved Fallout 4 lighting surface (rules R2 to R6, R10, R11) both BMT routes take.</summary>
internal sealed record Fallout4ResolvedLightingMaterial
{
    /// <summary>The prepared material path (R1), or null.</summary>
    public string? MaterialPath { get; init; }

    /// <summary>True when a Fallout 4 lighting material file was applied.</summary>
    public bool HasMaterial { get; init; }

    /// <summary>The ten engine texture slots: a path, or null where the engine loads a default.</summary>
    public required IReadOnlyList<string?> EngineSlots { get; init; }

    /// <summary>Per engine slot, the default an empty slot takes.</summary>
    public required IReadOnlyList<Fallout4EngineTextureDefault> EngineDefaults { get; init; }

    public required Fallout4AlphaResolution Alpha { get; init; }

    /// <summary>The discard threshold t of R3, float32 (the shader discards a &lt; t).</summary>
    public float AlphaTestThreshold { get; init; }

    public float Opacity { get; init; } = 1f;

    public uint Flags1 { get; init; }

    public uint Flags2 { get; init; }

    /// <summary>Constant 1.x: the material smoothness, as stored (the UNORM target saturates s later).</summary>
    public float Smoothness { get; init; }

    /// <summary>Constant 1.y: the specular switch ? the strength : 0.</summary>
    public float SpecularScale { get; init; }

    public float Backlight { get; init; }

    public float Rolloff { get; init; }

    public bool EnvironmentEnabled { get; init; }

    public float EnvironmentScale { get; init; }

    /// <summary>The cube path (slot 4, else EyeCubeMap) under environment mapping; null otherwise.</summary>
    public string? EnvironmentCubePath { get; init; }

    /// <summary>
    ///     True when the environment term can differ from zero (R10, C28). The composite weighs the cube sample by
    ///     3 x mask x min(1, sqrt(sat(s - 0.3))) x envScale, where the mask is <see cref="SpecularScale" /> times a map
    ///     sample and s is <see cref="Smoothness" /> times a map sample, each sample in 0 to 1. With the specular
    ///     switch off, an environment scale of zero or a smoothness of 0.3 or less the weight is zero on every pixel,
    ///     so the cube is not bound, which draws the same pixels.
    /// </summary>
    public bool EnvironmentContributes => EnvironmentEnabled && EnvironmentCubePath is not null &&
                                          SpecularScale > 0f && EnvironmentScale > 0f && Smoothness > 0.3f;

    public Vector2 UvOffset { get; init; }

    public Vector2 UvScale { get; init; } = Vector2.One;

    /// <summary>The material file's tile bits (file byte 8, bit 0 read as U: O-4), or null to keep the block's route.</summary>
    public bool? WrapU { get; init; }

    public bool? WrapV { get; init; }

    public bool IsDoubleSided => (Flags2 & Fallout4MaterialPrecedence.DoubleSidedFlag2) != 0;

    public bool IsDecal => (Flags1 & (Fallout4MaterialPrecedence.DecalFlag1 | Fallout4MaterialPrecedence.DynamicDecalFlag1)) != 0;

    public bool SpecularEnabled => (Flags1 & Fallout4MaterialPrecedence.SpecularFlag1) != 0;

    /// <summary>
    ///     True when the game gives this surface its SkinTint material, whose color every actor sets for its own body
    ///     (R19). A shape without a material file takes the kind its block stores.
    /// </summary>
    public bool IsSkinTinted { get; init; }

    /// <summary>True only for the empty slot-zero binding; an authored but missing image is not this default.</summary>
    public bool UsesDefaultDiffuse => string.IsNullOrEmpty(Slot(0)) && EngineDefaults.Count > 0 &&
                                      EngineDefaults[0] == Fallout4EngineTextureDefault.Diffuse;

    /// <summary>The path of one engine slot, or null.</summary>
    public string? Slot(int slot) => (uint)slot < (uint)EngineSlots.Count ? EngineSlots[slot] : null;
}

/// <summary>
///     The one implementation of Fallout4.exe's material precedence for a BSLightingShaderProperty of a BS 130 file
///     (FO4-MATERIALS rules R2 to R6, R10 and R11; docs/formats/fallout4-bslighting-materials-20261029.md). The renderer
///     (NifGeometryExtractor) resolves through it; the model reader (NifFallout4ShaderMaterial) shares its helpers
///     (the binding, the alpha thresholds and the EyeCubeMap default). No I/O.
/// </summary>
/// <remarks>
///     <para>
///         Read in Fallout4.exe 1.10.155 with its PDB, the material path confirmed in the 1.11.240 Steam exe by RTTI
///         slot and call graph (C8). ApplyMaterialData installs a FRESH default-constructed material of the type the
///         flags select and copies the .bgsm's fields into it (C3, SetMaterial 0x1427bc550): its texture set IS the
///         material file's whole set (C4, mat+0x78 = bsd+0x1d0), the nine strings landing in engine slots 0, 1, 7, 3,
///         4, 2, 6, 5, 8 (C13, emulated on 6,616 of 6,616 files); no block slot survives. An empty slot takes the engine
///         default (C14, C15): slots 1, 2 and 7 the NormalMap texture, 0 and 3 the 0xffff0080 texture, and slot 7's
///         NormalMap default is then replaced by White (LoadBaseTextures 0x14282c067); an empty slot 4 under
///         environment mapping takes <c>Textures\Shared\Cubemaps\EyeCubeMap.dds</c> (Initialize 0x1427d5a54).
///         Without a material file the block's own set takes the same defaults: that the block path reaches
///         LoadBaseTextures is Inferred (SA-18).
///     </para>
///     <para>
///         Alpha (C6, SetupAlphaProperty 0x1427c43b0, ApplyMaterialData 0x1427c4682..0x1427c4706): with the
///         material's blend or test on, the NiAlphaProperty is created when absent (constructor 0x1401d11b0: flags
///         0xEC, threshold 0) and takes source x 2 into bits 1 to 4 (and 0xffe1), destination &lt;&lt; 5 into 5 to 8
///         (and 0xfe1f), the blend bit, the test bit 9, the threshold and the editor bit 15; bits 10 to 12 are never
///         written. With neither on, a non-blending property is removed and a blending one kept (0 retail shapes).
///         The engine shifts the u32 factors unmasked; BgsmMaterial masks them with 15, which agrees on retail (the
///         largest stored factor is 7, Measured). The shaders discard a &lt; t, t = f32(f32(ref x 0x3B808081) +
///         0x3B80802C), plus f32(0x3B808081) when ref == 4 (C24, 0x142865d15..0x142865d35), whatever the function.
///     </para>
///     <para>
///         Flags (R5, the verifier-corrected part of the PARTIAL claim C5; SetupShaderFlags 0x1427be070, the same in
///         1.11.240 0x14216af90): bit 0 Specular from the spec enable (bsd+8, 0x1427be3c4), bit 7
///         Environment_Mapping from file byte 57 (bsd+0x17a, 0x1427be15f) AND bsd+0x14a == 0 (0x1427be168; no file
///         byte writes bsd+0x14a, its constructor value 0 is Inferred), bits 26 and 27 Decal and Dynamic_Decal from
///         file byte 47 (bsd+0x91), flags2 bit 4 Double_Sided from file byte 48 (bsd+0x99, 0x1427be3af); each
///         replaces the block's bit. Every other bit stays the block's (SA-1). Measured: 28,152 shapes gain the
///         specular switch, 84 lose two-sided that an OR keeps.
///     </para>
///     <para>
///         Scalars (the verifier-confirmed part of the PARTIAL claim C3, whose correction 1 is the rolloff's 0.0; C22,
///         SetupDataLightingShader 0x1427bea11..0x1427bea50): the material's Alpha REPLACES the
///         block's (vtable +0x190 stores mat+0x80); smoothness and strength are copied as stored; rim power and
///         backlight unconditionally; the rolloff only when the subsurface byte is set (bsd+0xa8), else 0.0 (K1).
///         Constant 1 = (smoothness, Specular ? strength : 0, backlight, rolloff); under the block's LOD_Landscape
///         (flags2 bit 1) x and y are 0.22 and 0.06 (K4). A non-finite stored scalar is taken as 0 (BMT's guard).
///     </para>
/// </remarks>
internal static class Fallout4MaterialPrecedence
{
    public const uint SpecularFlag1 = 1u << 0;
    public const uint EnvironmentMappingFlag1 = 1u << 7;
    public const uint FacegenFlag1 = 1u << 10;
    public const uint EyeEnvironmentFlag1 = 1u << 17;
    public const uint HairFlag1 = 1u << 18;
    public const uint SkinTintFlag1 = 1u << 21;
    public const uint DecalFlag1 = 1u << 26;
    public const uint DynamicDecalFlag1 = 1u << 27;
    public const uint LodLandscapeFlag2 = 1u << 1;
    public const uint DoubleSidedFlag2 = 1u << 4;
    public const uint GlowmapFlag2 = 1u << 6;

    /// <summary>The BSLightingShaderProperty shader type of the SkinTint material.</summary>
    public const uint SkinTintShaderType = 5;

    /// <summary>The default environment cube, as a textures-relative path (C14 correction K3).</summary>
    public const string EyeCubeMapPath = @"shared\cubemaps\eyecubemap.dds";

    /// <summary>The engine slot each of the nine Fallout 4 .bgsm strings lands in (C13).</summary>
    public static IReadOnlyList<int> EngineSlotOfString { get; } = [0, 1, 7, 3, 4, 2, 6, 5, 8];

    private const int EngineSlotCount = 10;

    /// <summary>
    ///     DefaultTexture_DiffuseMap in linear shader space: RGBA8 UNORM memory 80 00 FF FF, not BGRA and not sRGB
    ///     (FO4-MATERIALS R12-R15). The original default's alpha is one; material opacity remains independent.
    /// </summary>
    public static Vector3 DefaultDiffuseLinear => new(128f / 255f, 0f, 1f);

    /// <summary>
    ///     The same color in BMT's current encoded-byte native/CPU preview pipeline, which uploads sRGB images as
    ///     UNORM without decoding. R15's sRGB transfer maps linear 128/255 to byte 188; GLB factors use the linear value.
    /// </summary>
    /// <returns>A fresh caller-owned four-byte RGBA array for the encoded-byte preview pipeline.</returns>
    public static byte[] DefaultDiffusePreviewPixel() => [188, 0, 255, 255];

    /// <summary>The stable native texture-cache identity of that opaque preview pixel.</summary>
    public const string DefaultDiffusePreviewKey = "synthetic:fallout4-default-diffuse-srgb:v1";

    /// <summary>Resolves a Fallout 4 lighting shape's surface.</summary>
    /// <param name="block">The block-side facts.</param>
    /// <param name="material">The parsed material file the prepared Name resolved to, or null.</param>
    /// <param name="materialPath">The prepared path (R1), recorded on the result.</param>
    /// <returns>The resolved surface.</returns>
    public static Fallout4ResolvedLightingMaterial Resolve(Fallout4LightingBlockFacts block, BgsmMaterial? material,
        string? materialPath = null)
    {
        ArgumentNullException.ThrowIfNull(block);
        var file = material is { IsEffect: false, Version: 2 } ? material : null;
        var slots = new string?[EngineSlotCount];
        if (file is not null)
        {
            var strings = file.Fallout4TextureStrings;
            for (var i = 0; i < EngineSlotOfString.Count && i < strings.Count; i++)
            {
                slots[EngineSlotOfString[i]] = NullIfEmpty(strings[i]);
            }
        }
        else
        {
            for (var k = 0; k < EngineSlotCount && k < block.TextureSet.Count; k++)
            {
                slots[k] = NullIfEmpty(block.TextureSet[k]);
            }
        }

        var flags1 = block.Flags1;
        var flags2 = block.Flags2;
        if (file is not null)
        {
            flags1 = Set(flags1, SpecularFlag1, file.SpecularEnabled);
            flags1 = Set(flags1, EnvironmentMappingFlag1, file.StoredEnvironmentEnabled);
            flags1 = Set(flags1, DecalFlag1, file.Decal);
            flags1 = Set(flags1, DynamicDecalFlag1, file.Decal);
            flags1 = Set(flags1, FacegenFlag1, file.StoredFacegen);
            flags1 = Set(flags1, SkinTintFlag1, file.StoredSkinTint);
            flags1 = Set(flags1, HairFlag1, file.StoredHair);
            flags2 = Set(flags2, DoubleSidedFlag2, file.TwoSided);
            flags2 = Set(flags2, GlowmapFlag2, file.StoredGlowmap == true);
        }

        var specularOn = (flags1 & SpecularFlag1) != 0;
        var smoothness = Finite(file?.StoredSmoothness ?? block.Smoothness);
        var scale = specularOn ? Finite(file?.StoredSpecularStrength ?? block.SpecularStrength) : 0f;
        if ((block.Flags2 & LodLandscapeFlag2) != 0)
        {
            smoothness = 0.22f;
            scale = 0.06f;
        }

        var backlight = Finite(file is not null ? file.StoredBackLightPower : block.BacklightPower ?? 0f);
        float rolloff;
        if (file is null)
        {
            rolloff = Finite(block.SubsurfaceRolloff);
        }
        else
        {
            rolloff = Finite(file.StoredSubsurfaceLighting ? file.StoredSubsurfaceRolloff : 0f);
        }

        var environment = (flags1 & EnvironmentMappingFlag1) != 0;
        var defaults = new Fallout4EngineTextureDefault[EngineSlotCount];
        for (var k = 0; k < EngineSlotCount; k++)
        {
            if (slots[k] is not null)
            {
                continue;
            }

            defaults[k] = k switch
            {
                0 or 3 => Fallout4EngineTextureDefault.Diffuse,
                1 or 2 => Fallout4EngineTextureDefault.Normal,
                7 => Fallout4EngineTextureDefault.White,
                4 when environment => Fallout4EngineTextureDefault.EyeCube,
                _ => Fallout4EngineTextureDefault.None
            };
        }

        var alpha = ResolveAlpha(block.AlphaProperty, file);
        return new Fallout4ResolvedLightingMaterial
        {
            MaterialPath = materialPath,
            HasMaterial = file is not null,
            EngineSlots = Array.AsReadOnly(slots),
            EngineDefaults = Array.AsReadOnly(defaults),
            Alpha = alpha,
            AlphaTestThreshold = AlphaTestThreshold(alpha.State?.Threshold ?? 0),
            Opacity = Finite(file?.StoredAlpha ?? block.Alpha),
            Flags1 = flags1,
            Flags2 = flags2,
            IsSkinTinted = file is null
                ? block.ShaderType == SkinTintShaderType
                : (flags1 & (EyeEnvironmentFlag1 | EnvironmentMappingFlag1 | FacegenFlag1 | SkinTintFlag1)) == SkinTintFlag1 &&
                  (flags2 & GlowmapFlag2) == 0,
            Smoothness = smoothness,
            SpecularScale = scale,
            Backlight = backlight,
            Rolloff = rolloff,
            EnvironmentEnabled = environment,
            EnvironmentScale = environment ? Finite(file?.StoredEnvironmentScale ?? block.EnvironmentMapScale ?? 0f) : 0f,
            EnvironmentCubePath = environment ? slots[4] ?? EyeCubeMapPath : null,
            UvOffset = file?.UvOffset ?? block.UvOffset,
            UvScale = file?.UvScale ?? block.UvScale,
            WrapU = file?.TileU,
            WrapV = file?.TileV
        };
    }

    /// <summary>The NiAlphaProperty after ApplyMaterialData (R3; C6).</summary>
    /// <param name="property">The shape's property, or null.</param>
    /// <param name="material">The applied Fallout 4 lighting material file, or null (the property is kept as is).</param>
    public static Fallout4AlphaResolution ResolveAlpha(Fallout4AlphaPropertyState? property, BgsmMaterial? material)
    {
        if (material is null)
        {
            return new Fallout4AlphaResolution(property, false, false);
        }

        if (material.AlphaBlendEnabled || material.AlphaTestEnabled)
        {
            int flags = property?.Flags ?? Fallout4AlphaPropertyState.ConstructorFlags;
            flags = (flags & 0xFFE1) | ((material.SourceBlendMode << 1) & 0xFFFF);
            flags = (flags & 0xFE1F) | ((material.DestinationBlendMode << 5) & 0xFFFF);
            flags = material.AlphaBlendEnabled ? flags | 0x0001 : flags & ~0x0001;
            flags = material.AlphaTestEnabled ? flags | 0x0200 : flags & ~0x0200;
            flags = material.StoredEditorAlphaReference ? flags | 0x8000 : flags & ~0x8000;
            return new Fallout4AlphaResolution(
                new Fallout4AlphaPropertyState((ushort)(flags & 0xFFFF), material.AlphaTestThreshold),
                property is null, false);
        }

        return property is { BlendEnabled: false }
            ? new Fallout4AlphaResolution(null, false, true)
            : new Fallout4AlphaResolution(property, false, false);
    }

    /// <summary>
    ///     The discard threshold of C24 in float32, step by step: t = f32(f32(ref x k1) + k2), plus k1 when ref == 4,
    ///     with k1 = 0x3B808081 (f32 1/255) and k2 = 0x3B80802C (0.0039215292). The shader discards a &lt; t, so ref 4
    ///     first passes byte 6 and ref 128 byte 129.
    /// </summary>
    public static float AlphaTestThreshold(byte reference)
    {
        var k1 = BitConverter.Int32BitsToSingle(0x3B808081);
        var k2 = BitConverter.Int32BitsToSingle(0x3B80802C);
        var product = (float)reference * k1;
        var threshold = product + k2;
        if (reference == 4)
        {
            threshold += k1;
        }

        return threshold;
    }

    /// <summary>
    ///     The 8-bit form of the C24 test for consumers that compare stored alpha bytes (the CPU rasterizer, the alpha
    ///     classifier, the GLB packer; review PB-2): the largest byte b the shaders discard (f32(b / 255) &lt; t), so
    ///     GREATER against it keeps exactly the bytes the engine keeps. Ref 4 gives 5, ref 128 gives 128 and ref 255
    ///     gives 255 (no byte passes). Byte 0 is always discarded (t is at least 0x3B80802C).
    /// </summary>
    public static byte AlphaTestGreaterThreshold(byte reference)
    {
        var threshold = AlphaTestThreshold(reference);
        var discarded = 0;
        while (discarded < 255 && (discarded + 1) / 255f < threshold)
        {
            discarded++;
        }

        return (byte)discarded;
    }

    private static uint Set(uint flags, uint bit, bool on) => on ? flags | bit : flags & ~bit;

    private static float Finite(float value) => float.IsFinite(value) ? value : 0f;

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
