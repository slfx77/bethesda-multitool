using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

/// <summary>
///     Reads shader property blocks to resolve texture set paths and shader flags.
/// </summary>
internal static class NifShaderTexturePropertyReader
{
    // Skyrim ships this four-byte value in BSShaderTextureSet slot 1 on a small set of meshes
    // (for example LE Potato01 and LE/SE grass). It is an engine placeholder, not an archive path;
    // attempting to normalize it produced a literal "textures\\\bNOR" lookup and an avoidable
    // asynchronous resolve failure. A null slot selects the renderer's flat-normal fallback.
    private const string SkyrimDefaultNormalMapSentinel = "\bNOR";

    internal static NifShaderTextureMetadata? ReadShaderMetadata(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        foreach (var propRef in propertyRefs)
        {
            if (!TryGetPropertyBlock(nif, propRef, out var propBlock))
            {
                continue;
            }

            if (NifFallout76InlineShaderReader.Read(data, nif, propRef) is { } fallout76Inline)
            {
                return fallout76Inline;
            }

            // Skyrim / Skyrim SE use BSLightingShaderProperty (a different layout from FO3/FNV's
            // BSShaderPPLightingProperty). Its texture set is reached after the NiObjectNET base +
            // Skyrim shader flags + UV transform; BSShaderTextureSet itself is identical across games.
            if (propBlock.TypeName == "BSLightingShaderProperty")
            {
                var slots = ReadBsLightingShaderTextureSlots(data, nif, propBlock);
                // FO4-MATERIALS (design review FM-2): the Fallout 4 block facts come from the block's OWN inline set
                // (ReadInlineTextureSet), never from the material-Name slot list above, and they are read before the
                // empty-slot test so a lighting block with an empty set and an empty Name keeps its engine route.
                var fallout4Lighting = ReadFallout4LightingBlock(
                    data, nif, propBlock, ReadFallout4AlphaProperty(data, nif, propertyRefs));
                if (slots.Count == 0 && fallout4Lighting is null)
                {
                    continue;
                }

                // Read the SkyrimShaderPropertyFlags1/2 so callers can act on shader behaviour the texture
                // slots don't convey — e.g. SLSF1_Refraction / SLSF1_Fire_Refraction (heat-haze/vapor planes
                // that must NOT draw as opaque normal-map "gems"). Best-effort; null when the layout is unknown.
                TryReadBsLightingShaderFlags(data, nif, propBlock, out var lsFlags1, out var lsFlags2);
                ReadBsShaderUvTransform(data, nif, propBlock, true,
                    out var uvOffset, out var uvScale);

                return new NifShaderTextureMetadata
                {
                    PropertyType = propBlock.TypeName,
                    ShaderFlags = lsFlags1,
                    ShaderFlags2 = lsFlags2,
                    UsesSkyrimSeModelSpaceNormals = !nif.IsBigEndian && nif.BinaryVersion == 0x14020007 &&
                        nif.UserVersion == 12 && nif.BsVersion == 100 &&
                        (lsFlags1.GetValueOrDefault() & (1u << 12)) != 0,
                    SkyrimEnvironmentMapScale = ReadSkyrimEnvironmentMapScale(data, nif, propBlock),
                    SkyrimEyes = ReadSkyrimEyes(data, nif, propBlock),
                    SkyrimGlow = ReadSkyrimGlow(data, nif, propBlock, slots),
                    SkyrimHighlight = ReadSkyrimHighlight(data, nif, propBlock),
                    SkyrimSideLight = ReadSkyrimSideLight(data, nif, propBlock, slots),
                    OriginalSkyrimLighting = ReadOriginalSkyrimLighting(data, nif, propBlock),
                    OriginalSkyrimHairTint = ReadOriginalSkyrimHairTint(data, nif, propBlock),
                    Fallout4Lighting = fallout4Lighting,
                    UvOffset = uvOffset,
                    UvScale = uvScale,
                    TextureSlots = slots,
                    // The material's render state (alpha, two-sided, specular) overrides the NIF's inline
                    // properties, so surface its path even when the inline texture set supplied a diffuse.
                    // FO4 (130..<155) prefixes a 4-byte "Shader Type" before the Name; FO76 (>= 155) doesn't.
                    MaterialPath = nif.BsVersion switch
                    {
                        >= 155 => ReadMaterialName(data, nif, propBlock.DataOffset),
                        >= 130 => ReadMaterialName(data, nif, propBlock.DataOffset + 4),
                        _ => null
                    }
                };
            }

            // Skyrim / SE / FO4 effect shaders (fire, magic, glow, some glass/ice) use
            // BSEffectShaderProperty, whose texture is the inline "Source Texture" — NOT a
            // BSShaderTextureSet. Without this branch every effect shape resolved no diffuse and rendered
            // untextured (the "fire shows a floating normal map" look). FO76 (bsVer >= 155) instead names
            // a .bgem material file, handled by the same material-slot path as lighting shaders.
            if (propBlock.TypeName == "BSEffectShaderProperty")
            {
                var slots = nif.BsVersion >= 155
                    ? ReadFallout76MaterialSlot(data, nif, propBlock)
                    : ReadBsEffectShaderSourceTexture(data, nif, propBlock);
                var inline = ReadClassicBsEffectShaderData(data, nif, propBlock);
                // Both Skyrim editions use untextured effect materials with authored color and opacity.
                if (slots.Count == 0 && !(nif is { BsVersion: 83 or 100, UserVersion: 12, IsBigEndian: false } &&
                    inline?.BaseColor is not null))
                {
                    continue;
                }

                ReadBsShaderUvTransform(data, nif, propBlock, false,
                    out var uvOffset, out var uvScale);

                return new NifShaderTextureMetadata
                {
                    PropertyType = propBlock.TypeName,
                    ShaderFlags = inline?.ShaderFlags1,
                    ShaderFlags2 = inline?.ShaderFlags2,
                    UvOffset = uvOffset,
                    UvScale = uvScale,
                    EffectBaseColor = inline?.BaseColor,
                    EffectBaseColorScale = inline?.BaseColorScale,
                    EffectLightingInfluence = inline?.LightingInfluence,
                    EffectPalette = inline?.Palette,
                    EffectFalloff = inline?.Falloff,
                    SoftEffectFalloffDepth = inline is
                    {
                        ShaderFlags1: var softFlags,
                        SoftFalloffDepth: > 0f and var softDepth
                    } && (softFlags & (1u << 30)) != 0
                        ? softDepth
                        : HardEdges(inline?.ShaderFlags1, nif.BsVersion),
                    TextureSlots = slots,
                    // BSEffectShaderProperty has no leading "Shader Type" — the Name (a .bgem path on
                    // FO4/FO76) sits at the block data offset.
                    MaterialPath = nif.BsVersion >= 130
                        ? ReadMaterialName(data, nif, propBlock.DataOffset)
                        : null
                };
            }

            if (!IsShaderProperty(propBlock))
            {
                continue;
            }

            if (!TryReadCommonShaderData(
                    data,
                    nif,
                    propBlock,
                    out var shaderType,
                    out var shaderFlags,
                    out var shaderFlags2,
                    out var envMapScale))
            {
                continue;
            }

            // Lighting30ShaderProperty inherits BSShaderPPLightingProperty without adding fields
            // (nif.xml), so it uses the identical classic texture-set layout.
            if (propBlock.TypeName is "BSShaderPPLightingProperty" or "Lighting30ShaderProperty")
            {
                TryReadParallaxOcclusionData(
                    data,
                    nif,
                    propBlock,
                    out var parallaxMaxPasses,
                    out var parallaxScale);
                return new NifShaderTextureMetadata
                {
                    PropertyType = propBlock.TypeName,
                    ShaderType = shaderType,
                    ShaderFlags = shaderFlags,
                    ShaderFlags2 = shaderFlags2,
                    EnvMapScale = envMapScale,
                    ParallaxMaxPasses = parallaxMaxPasses,
                    ParallaxScale = parallaxScale,
                    TextureSlots = ReadTextureSetSlots(data, nif, propBlock)
                };
            }

            // FO3/FNV grass cards use TallGrassShaderProperty. Unlike
            // BSShaderNoLightingProperty, it inherits BSShaderProperty directly, so its inline
            // File Name follows the 16-byte common shader payload immediately; there is no
            // BSShaderLightingProperty Texture Clamp Mode field to skip. Treating this as the
            // no-lighting layout advances four bytes into the sized string and leaves every GRAS
            // mesh without a diffuse texture.
            if (propBlock.TypeName == "TallGrassShaderProperty")
            {
                return new NifShaderTextureMetadata
                {
                    PropertyType = propBlock.TypeName,
                    ShaderType = shaderType,
                    ShaderFlags = shaderFlags,
                    ShaderFlags2 = shaderFlags2,
                    EnvMapScale = envMapScale,
                    TextureSlots = CreateFixedTextureSlots(
                        ResolveTallGrassTexture(data, nif, propBlock))
                };
            }

            return new NifShaderTextureMetadata
            {
                PropertyType = propBlock.TypeName,
                ShaderType = shaderType,
                ShaderFlags = shaderFlags,
                ShaderFlags2 = shaderFlags2,
                EnvMapScale = envMapScale,
                TextureSlots = CreateFixedTextureSlots(
                    ResolveNoLightingTexture(data, nif, propBlock)),
                NoLightingFalloff = ReadNoLightingFalloff(data, nif, propBlock)
            };
        }

        return null;
    }

    internal static string? ResolveDiffusePath(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        return ReadShaderMetadata(data, nif, propertyRefs)?.DiffusePath;
    }

    internal static string? ResolveNormalMapPath(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        return ReadShaderMetadata(data, nif, propertyRefs)?.NormalMapPath;
    }

    internal static uint? ReadShaderFlags2(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        return ReadShaderMetadata(data, nif, propertyRefs)?.ShaderFlags2;
    }

    internal static (uint ShaderFlags, uint ShaderFlags2)? ReadShaderFlagsBoth(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        var metadata = ReadShaderMetadata(data, nif, propertyRefs);
        if (metadata?.ShaderFlags == null || metadata.ShaderFlags2 == null)
        {
            return null;
        }

        return (metadata.ShaderFlags.Value, metadata.ShaderFlags2.Value);
    }

    internal static (uint ShaderFlags, float EnvMapScale)? ReadEnvMapInfo(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        var metadata = ReadShaderMetadata(data, nif, propertyRefs);
        if (metadata?.PropertyType is not ("BSShaderPPLightingProperty" or "Lighting30ShaderProperty") ||
            metadata.ShaderFlags == null ||
            metadata.EnvMapScale == null)
        {
            return null;
        }

        return (metadata.ShaderFlags.Value, metadata.EnvMapScale.Value);
    }

    private static bool TryGetPropertyBlock(
        NifInfo nif,
        int propRef,
        out BlockInfo propBlock)
    {
        propBlock = null!;
        if (propRef < 0 || propRef >= nif.Blocks.Count)
        {
            return false;
        }

        propBlock = nif.Blocks[propRef];
        return true;
    }

    private static bool IsShaderProperty(BlockInfo propBlock)
    {
        return propBlock.TypeName is
            "BSShaderPPLightingProperty" or
            "Lighting30ShaderProperty" or
            "BSShaderNoLightingProperty" or
            "TallGrassShaderProperty";
    }

    private static bool TryReadCommonShaderData(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock,
        out uint shaderType,
        out uint shaderFlags,
        out uint shaderFlags2,
        out float envMapScale)
    {
        shaderType = 0;
        shaderFlags = 0;
        shaderFlags2 = 0;
        envMapScale = 0f;

        if (!TryReadShaderPropertyStart(data, propBlock, nif.IsBigEndian, out var pos, out var end) ||
            pos + 16 > end)
        {
            return false;
        }

        shaderType = BinaryUtils.ReadUInt32(data, pos, nif.IsBigEndian);
        pos += 4;
        shaderFlags = BinaryUtils.ReadUInt32(data, pos, nif.IsBigEndian);
        pos += 4;
        shaderFlags2 = BinaryUtils.ReadUInt32(data, pos, nif.IsBigEndian);
        pos += 4;
        envMapScale = BinaryUtils.ReadFloat(data, pos, nif.IsBigEndian);
        return true;
    }

    private static bool TryReadTextureSetRef(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock,
        out int textureSetRef)
    {
        textureSetRef = -1;
        if (!TryReadShaderPropertyStart(data, propBlock, nif.IsBigEndian, out var pos, out var end))
        {
            return false;
        }

        if (pos + 16 + 4 + 4 > end)
        {
            return false;
        }

        pos += 16;
        pos += 4;
        textureSetRef = BinaryUtils.ReadInt32(data, pos, nif.IsBigEndian);
        return true;
    }

    /// <summary>
    ///     The BSShaderNoLightingProperty falloff quad (start/stop |N·V| cosines + start/stop
    ///     opacity) — the 4 floats that follow the FileName sized string (nif.xml: present when
    ///     BS version &gt; 26; FO3/FNV ship 34). Null when absent/truncated.
    /// </summary>
    private static (float, float, float, float)? ReadNoLightingFalloff(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock)
    {
        if (nif.BsVersion <= 26 ||
            !TryReadShaderPropertyStart(data, propBlock, nif.IsBigEndian, out var pos, out var end) ||
            pos + 16 + 4 > end)
        {
            return null;
        }

        pos += 16; // shader type + flags + flags2 + env-map scale
        pos += 4;
        _ = NifBinaryCursor.ReadSizedString(data, ref pos, end, nif.IsBigEndian); // FileName
        if (pos + 16 > end)
        {
            return null;
        }

        var startAngle = BinaryUtils.ReadFloat(data, pos, nif.IsBigEndian);
        var stopAngle = BinaryUtils.ReadFloat(data, pos + 4, nif.IsBigEndian);
        var startOpacity = BinaryUtils.ReadFloat(data, pos + 8, nif.IsBigEndian);
        var stopOpacity = BinaryUtils.ReadFloat(data, pos + 12, nif.IsBigEndian);

        // All-zero quad = unauthored (the shader would multiply opacity to 0 and hide the shape);
        // NaN/garbage guards the same way. Authored fades always carry a non-zero opacity or angle.
#pragma warning disable S1244 // an all-zero quad is the serialized "unauthored" sentinel; exact comparison intended
        var authored = (startAngle != 0f || stopAngle != 0f || startOpacity != 0f || stopOpacity != 0f)
#pragma warning restore S1244
                       && float.IsFinite(startAngle) && float.IsFinite(stopAngle)
                       && float.IsFinite(startOpacity) && float.IsFinite(stopOpacity);
        return authored ? (startAngle, stopAngle, startOpacity, stopOpacity) : null;
    }

    private static string? ResolveNoLightingTexture(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock)
    {
        if (!TryReadShaderPropertyStart(data, propBlock, nif.IsBigEndian, out var pos, out var end))
        {
            return null;
        }

        if (pos + 16 + 4 > end)
        {
            return null;
        }

        pos += 16;
        pos += 4;
        return NifBinaryCursor.ReadSizedString(data, ref pos, end, nif.IsBigEndian);
    }

    private static string? ResolveTallGrassTexture(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock)
    {
        if (!TryReadShaderPropertyStart(data, propBlock, nif.IsBigEndian, out var pos, out var end) ||
            pos + 16 + 4 > end)
        {
            return null;
        }

        pos += 16; // shader type + flags + flags2 + env-map scale
        return NifBinaryCursor.ReadSizedString(data, ref pos, end, nif.IsBigEndian);
    }

    /// <summary>
    ///     Read the texture-set slots of a Skyrim/Skyrim SE/Fallout 4 BSLightingShaderProperty.
    ///     Two layout subtleties vs the FO3/FNV BSShaderPPLightingProperty path:
    ///     <list type="number">
    ///         <item>
    ///             NiObjectNET prepends a 4-byte "Shader Type" field that exists ONLY for
    ///             BSLightingShaderProperty in Skyrim..FO4 (nif.xml <c>onlyT="BSLightingShaderProperty"</c>,
    ///             <c>#BS_GTE_SKY# #AND# #NI_BS_LTE_FO4#</c>) — skip it before walking NiObjectNET.
    ///         </item>
    ///         <item>
    ///             The NiShadeProperty "Flags" and FO3/FNV BSShaderProperty fields are absent here, so
    ///             after the NiObjectNET base come Shader Flags 1(4) + Shader Flags 2(4) + UV Offset(8)
    ///             + UV Scale(8) = +24, then the Texture Set ref.
    ///         </item>
    ///     </list>
    ///     (FO4/Starfield store materials in external BGSM/.mat files when "Name" is a path — not
    ///     handled here; the embedded texture set is still read when present.)
    /// </summary>
    /// <summary>
    ///     Best-effort read of a Skyrim/SE/FO4 BSLightingShaderProperty's Shader Flags 1 + 2
    ///     (SkyrimShaderPropertyFlags1/2). They sit right after the optional leading "Shader Type" (4 bytes,
    ///     bsVer 83..130) + the NiObjectNET base. Sets both to null when the layout isn't this known form
    ///     (e.g. FO76 bsVer >= 155, which the texture-slot path handles via the material name).
    /// </summary>
    private static void TryReadBsLightingShaderFlags(
        byte[] data, NifInfo nif, BlockInfo propBlock, out uint? flags1, out uint? flags2)
    {
        flags1 = null;
        flags2 = null;
        if (nif.BsVersion is < 83 or > 130)
        {
            return;
        }

        var pos = propBlock.DataOffset + 4; // leading "Shader Type"
        var end = propBlock.DataOffset + propBlock.Size;
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian) || pos + 8 > end)
        {
            return;
        }

        (flags1, flags2) = ReadSkyrimShaderFlags(data, pos, nif.IsBigEndian);
    }

    /// <summary>
    ///     Reads Skyrim's Shader Flags 1 and 2. The game stores the pair as one 64-bit value, so an Xbox 360 file that
    ///     was not converted holds the second word first; the converter writes the PC order.
    /// </summary>
    private static (uint Flags1, uint Flags2) ReadSkyrimShaderFlags(byte[] data, int pos, bool bigEndian)
    {
        var first = BinaryUtils.ReadUInt32(data, pos, bigEndian);
        var second = BinaryUtils.ReadUInt32(data, pos + 4, bigEndian);
        return bigEndian ? (second, first) : (first, second);
    }

    /// <summary>
    ///     Reads the block-side facts of a Fallout 4 (BS 130, little-endian) BSLightingShaderProperty in Fallout4.exe's
    ///     field order (FO4-MATERIALS C7: BSLightingShaderProperty::LoadBinary 0x1427cc380, BSShaderProperty::LoadBinary
    ///     0x1427bb850, BSLightingShaderMaterialBase::LoadBinary 0x142826a10): the Shader Type, NiObjectNET (its Name kept
    ///     raw, with no extension filter: design review FM-11), Shader Flags 1 and 2, UV Offset and Scale, the Texture Set
    ///     link (its own inline set), Emissive Color and Multiple, Root Material, Texture Clamp Mode, Alpha, Refraction
    ///     Strength, Smoothness, Specular Color and Strength, Subsurface Rolloff, Rimlight Power, Backlight Power only when
    ///     Rimlight Power is float32 max, Grayscale to Palette Scale, Fresnel Power, the six wetness floats, then the
    ///     type tail, of which only the Environment Map type's scale is kept (that tail is exactly 6 bytes: the scale and
    ///     two SSR bytes, Measured on 2,960 type-1 blocks of a one-in-seven sample of Fallout4 - Meshes.ba2). Returns null
    ///     for every other file and on any layout mismatch, so the shape keeps BMT's earlier route.
    /// </summary>
    internal static Fallout4LightingBlockFacts? ReadFallout4LightingBlock(
        byte[] data, NifInfo nif, BlockInfo propBlock, Fallout4AlphaPropertyState? alphaProperty)
    {
        if (nif.BsVersion != 130 || nif.IsBigEndian || propBlock.TypeName != "BSLightingShaderProperty")
        {
            return null;
        }

        var start = propBlock.DataOffset;
        var end = start + propBlock.Size;
        if (start < 0 || end > data.Length || start + 8 > end)
        {
            return null;
        }

        var shaderType = BinaryUtils.ReadUInt32(data, start, false);
        var nameIndex = BinaryUtils.ReadInt32(data, start + 4, false);
        var name = nameIndex >= 0 && nameIndex < nif.Strings.Count ? nif.Strings[nameIndex] : null;
        var pos = start + 4;
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, false) || pos + 88 > end)
        {
            return null;
        }

        var flags1 = BinaryUtils.ReadUInt32(data, pos, false);
        var flags2 = BinaryUtils.ReadUInt32(data, pos + 4, false);
        var uvOffset = new Vector2(
            BinaryUtils.ReadFloat(data, pos + 8, false), BinaryUtils.ReadFloat(data, pos + 12, false));
        var uvScale = new Vector2(
            BinaryUtils.ReadFloat(data, pos + 16, false), BinaryUtils.ReadFloat(data, pos + 20, false));
        var textureSet = ReadInlineTextureSet(data, nif, pos + 24, end);
        // Texture Set (4), Emissive Color (12), Emissive Multiple (4), Root Material (4).
        pos += 48;
        var clamp = BinaryUtils.ReadUInt32(data, pos, false);
        var alpha = BinaryUtils.ReadFloat(data, pos + 4, false);
        var smoothness = BinaryUtils.ReadFloat(data, pos + 12, false);
        var specularStrength = BinaryUtils.ReadFloat(data, pos + 28, false);
        var rolloff = BinaryUtils.ReadFloat(data, pos + 32, false);
        var rimlight = BinaryUtils.ReadFloat(data, pos + 36, false);
        pos += 40;
        float? backlight = null;
        if (rimlight == float.MaxValue)
        {
            if (pos + 4 > end)
            {
                return null;
            }

            backlight = BinaryUtils.ReadFloat(data, pos, false);
            pos += 4;
        }

        // Grayscale to Palette Scale, Fresnel Power, and the six BS 130 wetness floats.
        pos += 32;
        if (pos > end)
        {
            return null;
        }

        float? environmentScale = null;
        if (shaderType == 1)
        {
            if (pos + 6 != end)
            {
                return null;
            }

            environmentScale = BinaryUtils.ReadFloat(data, pos, false);
        }

        return new Fallout4LightingBlockFacts
        {
            MaterialName = name,
            ShaderType = shaderType,
            Flags1 = flags1,
            Flags2 = flags2,
            TextureSet = textureSet,
            AlphaProperty = alphaProperty,
            Alpha = alpha,
            Smoothness = smoothness,
            SpecularStrength = specularStrength,
            BacklightPower = backlight,
            SubsurfaceRolloff = rolloff,
            UvOffset = uvOffset,
            UvScale = uvScale,
            TextureClampMode = clamp,
            EnvironmentMapScale = environmentScale
        };
    }

    /// <summary>
    ///     The first NiAlphaProperty of a Fallout 4 (BS 130) shape's property list as Fallout4.exe holds it (its u16
    ///     Flags and threshold byte after NiObjectNET), or null when the shape has none (FO4-MATERIALS R3).
    /// </summary>
    internal static Fallout4AlphaPropertyState? ReadFallout4AlphaProperty(
        byte[] data, NifInfo nif, IReadOnlyList<int> propertyRefs)
    {
        if (nif.BsVersion != 130 || nif.IsBigEndian)
        {
            return null;
        }

        foreach (var propRef in propertyRefs)
        {
            if (propRef < 0 || propRef >= nif.Blocks.Count || nif.Blocks[propRef].TypeName != "NiAlphaProperty")
            {
                continue;
            }

            return ReadFallout4AlphaProperty(data, nif.Blocks[propRef]);
        }

        return null;
    }

    /// <summary>One NiAlphaProperty block's Flags and threshold at BS 130, or null when the block is too short.</summary>
    internal static Fallout4AlphaPropertyState? ReadFallout4AlphaProperty(byte[] data, BlockInfo block)
    {
        var pos = block.DataOffset;
        var end = Math.Min(data.Length, block.DataOffset + block.Size);
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, false) || pos + 3 > end)
        {
            return null;
        }

        return new Fallout4AlphaPropertyState(BinaryUtils.ReadUInt16(data, pos, false), data[pos + 2]);
    }

    /// <summary>
    ///     Reads the scale that shader type 1 stores behind the common fields of both Skyrim editions (84 bytes after
    ///     NiObjectNET; nif.xml BSLightingShaderProperty).
    /// </summary>
    private static float? ReadSkyrimEnvironmentMapScale(byte[] data, NifInfo nif, BlockInfo propBlock)
    {
        var pos = propBlock.DataOffset + 4;
        var end = propBlock.DataOffset + propBlock.Size;
        return nif is { UserVersion: 12, BsVersion: 83 or 100 } && propBlock.Size >= 4 &&
               BinaryUtils.ReadUInt32(data, propBlock.DataOffset, nif.IsBigEndian) == 1 &&
               NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian) && pos <= end - 88
            ? BinaryUtils.ReadFloat(data, pos + 84, nif.IsBigEndian)
            : null;
    }

    /// <summary>Reads what shader type 16 stores in the same place: the strength of the reflection and both eyeballs.</summary>
    private static SkyrimEyes? ReadSkyrimEyes(byte[] data, NifInfo nif, BlockInfo propBlock)
    {
        var pos = propBlock.DataOffset + 4;
        var end = propBlock.DataOffset + propBlock.Size;
        if (nif is not { UserVersion: 12, BsVersion: 83 or 100 } || propBlock.Size < 4 ||
            BinaryUtils.ReadUInt32(data, propBlock.DataOffset, nif.IsBigEndian) != 16 ||
            !NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian) || pos > end - 112)
        {
            return null;
        }

        var eyes = new SkyrimEyes(Number(84), Place(88), Place(100));
        return float.IsFinite(eyes.Reflection + eyes.Left.LengthSquared() + eyes.Right.LengthSquared()) ? eyes : null;

        float Number(int offset) => BinaryUtils.ReadFloat(data, pos + offset, nif.IsBigEndian);

        System.Numerics.Vector3 Place(int offset) => new(Number(offset), Number(offset + 4), Number(offset + 8));
    }

    /// <summary>
    ///     Reads the glow that both Skyrim editions store behind the texture set (color, then multiple). Own_Emit makes the
    ///     game take them (BSLightingShaderProperty::LoadBinary; else the color comes from the place, and is black on an
    ///     actor), and Glow_Map of shader type 2 adds the texture in slot 2.
    /// </summary>
    private static SkyrimSurfaceGlow? ReadSkyrimGlow(byte[] data, NifInfo nif, BlockInfo propBlock,
        List<string?> slots)
    {
        const uint ownGlow = 1u << 22;
        const uint glowMap = 1u << 6;
        var pos = propBlock.DataOffset + 4;
        var end = propBlock.DataOffset + propBlock.Size;
        if (nif is not { UserVersion: 12, BsVersion: 83 or 100 } ||
            !NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian) || pos > end - 44 ||
            (BinaryUtils.ReadUInt32(data, pos, nif.IsBigEndian) & ownGlow) == 0)
        {
            return null;
        }

        var color = new System.Numerics.Vector3(
            BinaryUtils.ReadFloat(data, pos + 28, nif.IsBigEndian),
            BinaryUtils.ReadFloat(data, pos + 32, nif.IsBigEndian),
            BinaryUtils.ReadFloat(data, pos + 36, nif.IsBigEndian)) * BinaryUtils.ReadFloat(data, pos + 40, nif.IsBigEndian);
        if (!float.IsFinite(color.X + color.Y + color.Z) || color.X < 0f || color.Y < 0f || color.Z < 0f ||
            color == System.Numerics.Vector3.Zero)
        {
            return null;
        }

        var isMapped = BinaryUtils.ReadUInt32(data, propBlock.DataOffset, nif.IsBigEndian) == 2 &&
                       (BinaryUtils.ReadUInt32(data, pos + 4, nif.IsBigEndian) & glowMap) != 0;
        return new SkyrimSurfaceGlow(color, isMapped && slots.Count > 2 && !string.IsNullOrWhiteSpace(slots[2]) ? slots[2] : null);
    }

    /// <summary>
    ///     Reads the highlight that SLSF1_Specular asks for in both Skyrim editions. With model-space normals the mask is a
    ///     texture of its own, which only skin binds.
    /// </summary>
    private static SkyrimSurfaceHighlight? ReadSkyrimHighlight(byte[] data, NifInfo nif, BlockInfo propBlock)
    {
        const uint specular = 1u;
        const uint modelSpaceNormals = 1u << 12;
        var pos = propBlock.DataOffset + 4;
        var end = propBlock.DataOffset + propBlock.Size;
        if (nif is not { UserVersion: 12, BsVersion: 83 or 100 } ||
            !NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian) || pos > end - 76 ||
            (BinaryUtils.ReadUInt32(data, pos, nif.IsBigEndian) & (specular | modelSpaceNormals)) != specular)
        {
            return null;
        }

        var power = BinaryUtils.ReadFloat(data, pos + 56, nif.IsBigEndian);
        var color = new System.Numerics.Vector3(
            BinaryUtils.ReadFloat(data, pos + 60, nif.IsBigEndian),
            BinaryUtils.ReadFloat(data, pos + 64, nif.IsBigEndian),
            BinaryUtils.ReadFloat(data, pos + 68, nif.IsBigEndian)) * BinaryUtils.ReadFloat(data, pos + 72, nif.IsBigEndian);
        return float.IsFinite(power) && power > 0f && float.IsFinite(color.X + color.Y + color.Z) &&
               color.X >= 0f && color.Y >= 0f && color.Z >= 0f && color != System.Numerics.Vector3.Zero
            ? new SkyrimSurfaceHighlight(color, power)
            : null;
    }

    /// <summary>
    ///     Reads the light that Soft_Lighting, Rim_Lighting and Back_Lighting ask for in both Skyrim editions. A light whose
    ///     texture has no name is left out, and with model-space normals slot 7 holds another texture.
    /// </summary>
    private static SkyrimSideLight? ReadSkyrimSideLight(byte[] data, NifInfo nif, BlockInfo propBlock, List<string?> slots)
    {
        const uint softLight = 1u << 25;
        const uint rimLight = 1u << 26;
        const uint backLight = 1u << 27;
        const uint modelSpaceNormals = 1u << 12;
        var pos = propBlock.DataOffset + 4;
        var end = propBlock.DataOffset + propBlock.Size;
        if (nif is not { UserVersion: 12, BsVersion: 83 or 100 } ||
            !NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian) || pos > end - 84)
        {
            return null;
        }

        var flags = BinaryUtils.ReadUInt32(data, pos + 4, nif.IsBigEndian);
        var mask = Slot(2);
        var rolloff = mask is not null && (flags & softLight) != 0 ? BinaryUtils.ReadFloat(data, pos + 76, nif.IsBigEndian) : 0f;
        float? rimPower = mask is not null && (flags & rimLight) != 0
            ? BinaryUtils.ReadFloat(data, pos + 80, nif.IsBigEndian)
            : null;
        rolloff = float.IsFinite(rolloff) && rolloff > 0f ? rolloff : 0f;
        rimPower = rimPower is { } power && float.IsFinite(power) && power >= 0f ? power : null;
        var back = (flags & backLight) != 0 &&
                   (BinaryUtils.ReadUInt32(data, pos, nif.IsBigEndian) & modelSpaceNormals) == 0
            ? Slot(7)
            : null;
        var isMasked = rolloff > 0f || rimPower is not null;
        return isMasked || back is not null ? new SkyrimSideLight(rolloff, rimPower, isMasked ? mask : null, back) : null;

        string? Slot(int index) => slots.Count > index && !string.IsNullOrWhiteSpace(slots[index]) ? slots[index] : null;
    }

    private static Materials.OriginalSkyrimLightingParameters? ReadOriginalSkyrimLighting(
        byte[] data, NifInfo nif, BlockInfo propBlock)
    {
        if (nif.BsVersion != 83 || nif.IsBigEndian)
        {
            return null;
        }
        var pos = propBlock.DataOffset + 4; // BS83 Shader Type, then NiObjectNET.
        var end = propBlock.DataOffset + propBlock.Size;
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, false) || pos > end - 80)
        {
            return null;
        }
        // nif.xml BSLightingShaderProperty: flags/UV(24), texture(4), emission(16),
        // clamp/alpha/refraction(12), gloss(4), specular RGB/strength(16), LE1(4).
        var gloss = BinaryUtils.ReadFloat(data, pos + 56, false);
        var color = new System.Numerics.Vector3(
            BinaryUtils.ReadFloat(data, pos + 60, false),
            BinaryUtils.ReadFloat(data, pos + 64, false),
            BinaryUtils.ReadFloat(data, pos + 68, false));
        var strength = BinaryUtils.ReadFloat(data, pos + 72, false);
        var rolloff = BinaryUtils.ReadFloat(data, pos + 76, false);
        if (!float.IsFinite(gloss) ||
            !float.IsFinite(color.X) || !float.IsFinite(color.Y) || !float.IsFinite(color.Z) ||
            !float.IsFinite(strength) || strength < 0f || !float.IsFinite(rolloff) || rolloff < 0f)
        {
            return null;
        }
        return new Materials.OriginalSkyrimLightingParameters(gloss, color, strength, rolloff);
    }

    /// <summary>Reads the complete original type-6 tail without interpreting another shader's fields as a tint.</summary>
    private static Vector3? ReadOriginalSkyrimHairTint(byte[] data, NifInfo nif, BlockInfo propBlock)
    {
        if (nif.BinaryVersion != 0x14020007 || nif.BsVersion != 83 || nif.IsBigEndian ||
            propBlock.Size < 4 || BinaryUtils.ReadUInt32(data, propBlock.DataOffset, false) != 6)
        {
            return null;
        }

        var pos = propBlock.DataOffset + 4;
        var end = propBlock.DataOffset + propBlock.Size;
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, false) || pos > end - 96)
        {
            return null;
        }

        // BS83 common lighting fields include both Lighting Effect floats (84 bytes after
        // NiObjectNET); type 6 then stores exactly three Hair Tint Color floats.
        var tint = new Vector3(
            BinaryUtils.ReadFloat(data, pos + 84, false),
            BinaryUtils.ReadFloat(data, pos + 88, false),
            BinaryUtils.ReadFloat(data, pos + 92, false));
        return float.IsFinite(tint.X) && float.IsFinite(tint.Y) && float.IsFinite(tint.Z)
            ? tint
            : null;
    }

    private static List<string?> ReadBsLightingShaderTextureSlots(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock)
    {
        var pos = propBlock.DataOffset;
        var end = propBlock.DataOffset + propBlock.Size;

        // Named Fallout 76 shaders have no inline data and no leading "Shader Type" field. Empty-Name
        // BS155 inline data is handled by NifFallout76InlineShaderReader before this legacy slot path.
        // The shader's Name points at a .bgsm/.bgem material file
        // under materials\; hand that to the resolver as the diffuse slot — it parses the material and
        // resolves the real texture. (See NifTextureResolver.LoadFromMaterial.)
        if (nif.BsVersion >= 155)
        {
            return ReadFallout76MaterialSlot(data, nif, propBlock);
        }

        // Leading "Shader Type" field, present for BSLightingShaderProperty in Skyrim (bsVer 83)
        // through Fallout 4 (bsVer 130).
        if (nif.BsVersion is >= 83 and <= 130)
        {
            pos += 4;
        }

        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian))
        {
            return [];
        }

        pos += 24; // Shader Flags 1 + Shader Flags 2 + UV Offset + UV Scale

        var inlineSlots = ReadInlineTextureSet(data, nif, pos, end);

        // Fallout 4 (bsVer 130..<155) usually stores its material in an external .bgsm/.bgem referenced by
        // the shader's Name, leaving the inline texture set empty — which renders the shape white. When the
        // inline set yields no diffuse, fall back to the material Name. Unlike FO76 (no leading field), FO4
        // BSLightingShaderProperty prefixes a 4-byte "Shader Type", so the Name sits at DataOffset + 4.
        if (!HasDiffuse(inlineSlots) && nif.BsVersion is >= 130 and < 155)
        {
            var material = ReadMaterialNameSlot(data, nif, propBlock.DataOffset + 4);
            if (material.Count > 0)
            {
                return material;
            }
        }

        return inlineSlots;
    }

    /// <summary>
    ///     Fallout 76 BSLightingShaderProperty texture resolution: the NiObjectNET <c>Name</c> (a String
    ///     table index, when the property stores no inline data) is a <c>.bgsm</c>/<c>.bgem</c> material
    ///     path. Returned as the diffuse slot so the resolver can parse the material and load its
    ///     textures. Returns empty when the Name isn't a material path.
    /// </summary>
    private static List<string?> ReadFallout76MaterialSlot(byte[] data, NifInfo nif, BlockInfo propBlock)
    {
        return ReadMaterialNameSlot(data, nif, propBlock.DataOffset);
    }

    /// <summary>
    ///     Resolve a shader's material from its NiObjectNET <c>Name</c> (a String-table index) at
    ///     <paramref name="nameFieldOffset" />. The Name is a <c>.bgsm</c>/<c>.bgem</c> material path,
    ///     returned as the diffuse slot so the resolver can parse the material and load its real textures
    ///     (see NifTextureResolver.LoadFromMaterial). FO76 has no leading "Shader Type", so its Name sits at
    ///     the block data offset; FO4 BSLightingShaderProperty prefixes a 4-byte "Shader Type", so its Name
    ///     sits at offset + 4. Returns empty when the Name isn't a material path.
    /// </summary>
    private static List<string?> ReadMaterialNameSlot(byte[] data, NifInfo nif, int nameFieldOffset)
    {
        var name = ReadMaterialName(data, nif, nameFieldOffset);
        return name is null ? [] : CreateFixedTextureSlots(name);
    }

    /// <summary>
    ///     Reads the shader's NiObjectNET <c>Name</c> string at <paramref name="nameFieldOffset" /> and
    ///     returns it when it is a material path (<c>.bgsm</c>/<c>.bgem</c> for FO4/FO76, <c>.mat</c>
    ///     for Starfield), else null.
    /// </summary>
    private static float? HardEdges(uint? flags, uint bsVersion) =>
        flags is { } stored && bsVersion is > 34 and <= 100 && (stored & (1u << 30)) == 0 ? NifSoftParticlePolicy.NeverSoft : null;

    private static string? ReadMaterialName(byte[] data, NifInfo nif, int nameFieldOffset)
    {
        if (nameFieldOffset < 0 || nameFieldOffset + 4 > data.Length)
        {
            return null;
        }

        var nameIndex = BinaryUtils.ReadInt32(data, nameFieldOffset, nif.IsBigEndian);
        if (nameIndex < 0 || nameIndex >= nif.Strings.Count)
        {
            return null;
        }

        var name = nif.Strings[nameIndex];
        if (string.IsNullOrEmpty(name) ||
            (!name.EndsWith(".bgsm", StringComparison.OrdinalIgnoreCase) &&
             !name.EndsWith(".bgem", StringComparison.OrdinalIgnoreCase) &&
             // Starfield names a .mat, which exists only as a record inside materialsbeta.cdb.
             // Rejecting it here strands every Starfield shape on the white-pixel fallback no matter
             // how well the material database resolves.
             !name.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return name;
    }

    /// <summary>
    ///     Read the inline Texture Set ref (Skyrim..FO4) at <paramref name="pos" /> and return its slots, or
    ///     an empty list when the ref is absent/invalid or doesn't point at a BSShaderTextureSet.
    /// </summary>
    private static List<string?> ReadInlineTextureSet(byte[] data, NifInfo nif, int pos, int end)
    {
        if (pos + 4 > end)
        {
            return [];
        }

        var textureSetRef = BinaryUtils.ReadInt32(data, pos, nif.IsBigEndian);
        if (textureSetRef < 0 || textureSetRef >= nif.Blocks.Count)
        {
            return [];
        }

        var textureSetBlock = nif.Blocks[textureSetRef];
        return textureSetBlock.TypeName == "BSShaderTextureSet"
            ? ReadTextureSetSlots(data, textureSetBlock, nif.IsBigEndian)
            : [];
    }

    /// <summary>True when the diffuse (slot 0) of a texture-slot list is populated.</summary>
    private static bool HasDiffuse(List<string?> slots)
    {
        return slots.Count > 0 && !string.IsNullOrEmpty(slots[0]);
    }

    /// <summary>
    ///     Reads the pre-FO4 inline <c>BSEffectShaderProperty</c> material payload. Skyrim's shipped
    ///     BSEffect pixel shader consumes these fields directly: BaseColor.rgb × BaseColorScale,
    ///     plus the packed LightingInfluence byte / 255. The function is deliberately progressive:
    ///     a truncated property can still surface its flags while optional tail fields remain null.
    /// </summary>
    private static ClassicBsEffectShaderData? ReadClassicBsEffectShaderData(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock)
    {
        // BSEffectShaderProperty begins with Skyrim. FO4 starts a different flag/material family at
        // BS version 130; the classic layout below is Skyrim/Skyrim SE only (BS versions 83/100).
        if (nif.BsVersion is < 83 or >= 130)
        {
            return null;
        }

        var pos = propBlock.DataOffset;
        var end = Math.Min(data.Length, propBlock.DataOffset + propBlock.Size);
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian) || pos + 24 > end)
        {
            return null;
        }

        var (flags1, flags2) = ReadSkyrimShaderFlags(data, pos, nif.IsBigEndian);
        pos += 24; // flags1 + flags2 + UV offset + UV scale
        _ = NifBinaryCursor.ReadSizedString(data, ref pos, end, nif.IsBigEndian); // Source Texture

        if (pos + 4 > end)
        {
            return new ClassicBsEffectShaderData(flags1, flags2, null, null, null, null, null, null);
        }

        var misc = BinaryUtils.ReadUInt32(data, pos, nif.IsBigEndian);
        pos += 4;
        var lightingInfluence = ((misc >> 8) & 0xFFu) / 255f;

        // Four falloff floats + Color4 + BaseColorScale. The immediately-following
        // SoftFalloffDepth now feeds the scene-depth feather when SLSF1_Soft_Effect is set; the
        // sized Greyscale Texture after it holds the colors of a surface whose own texture is gray.
        if (pos + 36 > end)
        {
            return new ClassicBsEffectShaderData(
                flags1, flags2, lightingInfluence, null, null, null, null, null);
        }

        var startAngle = BinaryUtils.ReadFloat(data, pos, nif.IsBigEndian);
        var stopAngle = BinaryUtils.ReadFloat(data, pos + 4, nif.IsBigEndian);
        var startOpacity = BinaryUtils.ReadFloat(data, pos + 8, nif.IsBigEndian);
        var stopOpacity = BinaryUtils.ReadFloat(data, pos + 12, nif.IsBigEndian);
        pos += 16;

        var baseR = BinaryUtils.ReadFloat(data, pos, nif.IsBigEndian);
        var baseG = BinaryUtils.ReadFloat(data, pos + 4, nif.IsBigEndian);
        var baseB = BinaryUtils.ReadFloat(data, pos + 8, nif.IsBigEndian);
        var baseA = BinaryUtils.ReadFloat(data, pos + 12, nif.IsBigEndian);
        var baseScale = BinaryUtils.ReadFloat(data, pos + 16, nif.IsBigEndian);
        var softFalloffDepth = pos + 24 <= end
            ? BinaryUtils.ReadFloat(data, pos + 20, nif.IsBigEndian)
            : float.NaN;
        pos += 24;
        var paletteUse = (EffectPaletteUse)((flags1 >> 4) & 3u);
        var palette = paletteUse != EffectPaletteUse.None && pos + 4 <= end &&
                      NifBinaryCursor.ReadSizedString(data, ref pos, end, nif.IsBigEndian) is { Length: > 0 } path
            ? new EffectPalette(path, paletteUse)
            : null;

        var falloffFinite = float.IsFinite(startAngle) && float.IsFinite(stopAngle)
                                                       && float.IsFinite(startOpacity) && float.IsFinite(stopOpacity);
        var baseFinite = float.IsFinite(baseR) && float.IsFinite(baseG)
                                               && float.IsFinite(baseB) && float.IsFinite(baseA);

        return new ClassicBsEffectShaderData(
            flags1,
            flags2,
            lightingInfluence,
            baseFinite ? (baseR, baseG, baseB, baseA) : null,
            float.IsFinite(baseScale) ? baseScale : null,
            falloffFinite ? (startAngle, stopAngle, startOpacity, stopOpacity) : null,
            float.IsFinite(softFalloffDepth) && softFalloffDepth > 0f ? softFalloffDepth : null,
            palette);
    }

    private static void ReadBsShaderUvTransform(
        byte[] data,
        NifInfo nif,
        BlockInfo block,
        bool hasLeadingShaderType,
        out Vector2 offset,
        out Vector2 scale)
    {
        offset = Vector2.Zero;
        scale = Vector2.One;
        if (nif.BsVersion < 83 || nif.BsVersion >= 155)
        {
            return;
        }

        var pos = block.DataOffset + (hasLeadingShaderType ? 4 : 0);
        var end = Math.Min(data.Length, block.DataOffset + block.Size);
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian) || pos + 24 > end)
        {
            return;
        }

        pos += 8; // Shader Flags 1/2
        offset = new Vector2(
            BinaryUtils.ReadFloat(data, pos, nif.IsBigEndian),
            BinaryUtils.ReadFloat(data, pos + 4, nif.IsBigEndian));
        scale = new Vector2(
            BinaryUtils.ReadFloat(data, pos + 8, nif.IsBigEndian),
            BinaryUtils.ReadFloat(data, pos + 12, nif.IsBigEndian));
        if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y) ||
            !float.IsFinite(scale.X) || !float.IsFinite(scale.Y))
        {
            offset = Vector2.Zero;
            scale = Vector2.One;
        }
    }

    /// <summary>
    ///     Reads the two BS-version-25+ floats after refraction strength/fire period. PDB member
    ///     names identify these as parallax-OCCLUSION data; simple SM3004 parallax ignores them.
    /// </summary>
    private static void TryReadParallaxOcclusionData(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock,
        out float? maxPasses,
        out float? scale)
    {
        maxPasses = null;
        scale = null;
        if (nif.BsVersion <= 24 ||
            !TryReadShaderPropertyStart(data, propBlock, nif.IsBigEndian, out var pos, out var end) ||
            pos + 40 > end)
        {
            return;
        }

        // Common shader payload (16), texture clamp (4), texture-set ref (4), refraction
        // strength (4), and refraction fire period (4).
        pos += 32;
        var parsedMaxPasses = BinaryUtils.ReadFloat(data, pos, nif.IsBigEndian);
        var parsedScale = BinaryUtils.ReadFloat(data, pos + 4, nif.IsBigEndian);
        maxPasses = float.IsFinite(parsedMaxPasses) ? parsedMaxPasses : null;
        scale = float.IsFinite(parsedScale) ? parsedScale : null;
    }

    /// <summary>
    ///     Reads the inline "Source Texture" of a Skyrim / SE / Fallout 4 BSEffectShaderProperty (the
    ///     effect's main texture — fire, magic, glow). After the NiObjectNET base come Shader Flags 1(4) +
    ///     Shader Flags 2(4) + UV Offset(8) + UV Scale(8) = +24, then the Source Texture SizedString.
    ///     Returned as the diffuse slot. Unlike BSLightingShaderProperty there is NO leading "Shader Type"
    ///     field (that's BSLightingShaderProperty-only per nif.xml), so the walk starts at NiObjectNET.
    /// </summary>
    private static List<string?> ReadBsEffectShaderSourceTexture(byte[] data, NifInfo nif, BlockInfo propBlock)
    {
        var pos = propBlock.DataOffset;
        var end = propBlock.DataOffset + propBlock.Size;

        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian))
        {
            return [];
        }

        pos += 24; // Shader Flags 1 + Shader Flags 2 + UV Offset + UV Scale
        if (pos + 4 > end)
        {
            return [];
        }

        var source = NifBinaryCursor.ReadSizedString(data, ref pos, end, nif.IsBigEndian);
        if (!string.IsNullOrEmpty(source))
        {
            return CreateFixedTextureSlots(source);
        }

        // FO4 (bsVer 130..<155) effect shaders can carry their texture via an external .bgem material in the
        // Name. BSEffectShaderProperty has no leading "Shader Type", so the Name is at the block data offset.
        return nif.BsVersion is >= 130 and < 155
            ? ReadMaterialNameSlot(data, nif, propBlock.DataOffset)
            : [];
    }

    private static List<string?> ReadTextureSetSlots(
        byte[] data,
        NifInfo nif,
        BlockInfo propBlock)
    {
        if (!TryReadTextureSetRef(data, nif, propBlock, out var textureSetRef) ||
            textureSetRef < 0 ||
            textureSetRef >= nif.Blocks.Count)
        {
            return [];
        }

        var textureSetBlock = nif.Blocks[textureSetRef];
        if (textureSetBlock.TypeName != "BSShaderTextureSet")
        {
            return CreateFixedTextureSlots();
        }

        return ReadTextureSetSlots(data, textureSetBlock, nif.IsBigEndian);
    }

    private static List<string?> ReadTextureSetSlots(
        byte[] data,
        BlockInfo block,
        bool be)
    {
        var pos = block.DataOffset;
        var end = block.DataOffset + block.Size;

        if (pos + 4 > end)
        {
            return CreateFixedTextureSlots();
        }

        var numTextures = BinaryUtils.ReadUInt32(data, pos, be);
        pos += 4;

        if (numTextures > 20)
        {
            return CreateFixedTextureSlots();
        }

        var slots = new List<string?>();
        for (var i = 0; i < numTextures; i++)
        {
            var texturePath = NifBinaryCursor.ReadSizedString(data, ref pos, end, be);
            slots.Add(i == 1 && string.Equals(
                texturePath,
                SkyrimDefaultNormalMapSentinel,
                StringComparison.OrdinalIgnoreCase)
                ? null
                : texturePath);
            if (pos > end)
            {
                return CreateFixedTextureSlots();
            }
        }

        return CreateFixedTextureSlots(slots);
    }

    private static bool TryReadShaderPropertyStart(
        byte[] data,
        BlockInfo propBlock,
        bool be,
        out int pos,
        out int end)
    {
        pos = propBlock.DataOffset;
        end = propBlock.DataOffset + propBlock.Size;

        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, be))
        {
            return false;
        }

        if (pos + 2 > end)
        {
            return false;
        }

        pos += 2;
        return true;
    }

    private static List<string?> CreateFixedTextureSlots(
        params string?[] slots)
    {
        return CreateFixedTextureSlots((IEnumerable<string?>)slots);
    }

    private static List<string?> CreateFixedTextureSlots(
        IEnumerable<string?> slots)
    {
        var fixedSlots = slots.Take(8).ToList();
        while (fixedSlots.Count < 8)
        {
            fixedSlots.Add(null);
        }

        return fixedSlots;
    }

    private sealed record ClassicBsEffectShaderData(
        uint ShaderFlags1,
        uint ShaderFlags2,
        float? LightingInfluence,
        (float R, float G, float B, float A)? BaseColor,
        float? BaseColorScale,
        (float StartAngle, float StopAngle, float StartOpacity, float StopOpacity)? Falloff,
        float? SoftFalloffDepth,
        EffectPalette? Palette);
}
