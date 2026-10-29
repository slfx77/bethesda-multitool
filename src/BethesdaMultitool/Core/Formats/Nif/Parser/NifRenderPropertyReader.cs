using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Parser;

/// <summary>
///     Reads render-state properties attached to geometry blocks.
/// </summary>
internal static class NifRenderPropertyReader
{
    private const uint LegacyMaterialPropertyFlagsMaxVersion = 0x0A000102;
    private const float DefaultMaterialGlossiness = 10f;

    /// <summary>
    ///     Check if any NiStencilProperty in the property refs has DrawMode = DRAW_BOTH (3).
    ///     <para>
    ///         Through 20.0.0.5 (nif.xml:12291-12325) the block stores a Flags u16 only through 10.0.1.2, then
    ///         Stencil Enabled (u8) and six u32 fields (function, ref, mask, fail, z-fail, pass) before Draw Mode,
    ///         the block's last u32: 31 bytes after NiObjectNET at 10.0.1.x, 29 above. Oblivion.exe's
    ///         NiStencilProperty::LoadBinary (0x00719110) reads that layout, and its apply (0x0077FC50) sets
    ///         D3DCULL_NONE for DRAW_BOTH. Every retail TES4 stencil (1,459 visible shapes) stores Draw Mode 3; the
    ///         old u16 read saw 1 or 0 there (design FIRE-1 part B, D-8 and D-11, verified).
    ///     </para>
    /// </summary>
    internal static bool ReadIsDoubleSided(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        foreach (var propRef in propertyRefs)
        {
            if (propRef < 0 || propRef >= nif.Blocks.Count)
            {
                continue;
            }

            var propBlock = nif.Blocks[propRef];
            if (propBlock.TypeName != "NiStencilProperty")
            {
                continue;
            }

            var pos = propBlock.DataOffset;
            var end = propBlock.DataOffset + propBlock.Size;
            if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian, nif.HasInlineStrings,
                    nif.BinaryVersion))
            {
                return false;
            }

            if (nif.BinaryVersion <= NifVersions.Gamebryo20005)
            {
                var drawModeOffset = pos + (nif.BinaryVersion <= NifVersions.Gamebryo10012 ? sizeof(ushort) : 0) +
                                     sizeof(byte) + 6 * sizeof(uint);
                return drawModeOffset + sizeof(uint) <= end &&
                       BinaryUtils.ReadUInt32(data, drawModeOffset, nif.IsBigEndian) == 3;
            }

            // 20.1.0.3 and later: the StencilFlags bitfield, Draw Mode in bits 10-11 (nif.xml:5482-5496).
            if (pos + 2 > end)
            {
                return false;
            }

            var flags = BinaryUtils.ReadUInt16(data, pos, nif.IsBigEndian);
            var drawMode = (flags >> 10) & 0x3;
            return drawMode == 3;
        }

        return false;
    }

    /// <summary>
    ///     Read NiAlphaProperty to extract blend/test flags, threshold, and blend modes.
    /// </summary>
    internal static AlphaPropertyInfo ReadAlphaProperty(
        byte[] data,
        NifInfo nif,
        List<int> propertyRefs)
    {
        const byte defaultThreshold = 128;
        const byte defaultTestFunction = 4;
        const byte defaultSrcBlend = 6;
        const byte defaultDstBlend = 7;

        var defaultInfo = new AlphaPropertyInfo(
            false,
            false,
            defaultThreshold,
            defaultTestFunction,
            defaultSrcBlend,
            defaultDstBlend);

        foreach (var propRef in propertyRefs)
        {
            if (propRef < 0 || propRef >= nif.Blocks.Count)
            {
                continue;
            }

            var propBlock = nif.Blocks[propRef];
            if (propBlock.TypeName != "NiAlphaProperty")
            {
                continue;
            }

            var pos = propBlock.DataOffset;
            var end = propBlock.DataOffset + propBlock.Size;
            if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian, nif.HasInlineStrings,
                    nif.BinaryVersion))
            {
                return defaultInfo;
            }

            if (pos + 2 > end)
            {
                return defaultInfo;
            }

            var alphaFlags = BinaryUtils.ReadUInt16(data, pos, nif.IsBigEndian);
            pos += 2;

            if (pos + 1 > end)
            {
                return defaultInfo;
            }

            var threshold = data[pos];
            return new AlphaPropertyInfo(
                (alphaFlags & 1) != 0,
                (alphaFlags & (1 << 9)) != 0,
                threshold,
                (byte)((alphaFlags >> 10) & 0x7),
                (byte)((alphaFlags >> 1) & 0xF),
                (byte)((alphaFlags >> 5) & 0xF));
        }

        return defaultInfo;
    }

    /// <summary>
    ///     Reads the first NiVertexColorProperty in the property refs (first wins, like every reader here), or null
    ///     when the list holds none or the block is truncated. Through 20.0.0.5 (nif.xml:12743-12755) the block
    ///     stores Flags (u16) then Vertex Mode and Lighting Mode as u32 fields; from 20.1.0.3 both live in the Flags
    ///     bits (Source Vertex Mode bits 4-5, Lighting Mode bit 3; nif.xml:5519-5527), which this returns in the same
    ///     two fields. Oblivion.exe's NiVertexColorProperty::LoadBinary (0x00706690) ORs the stored u32 fields,
    ///     unmasked, into those flags bits (0x0070670C..0x0070675B; design FIRE-1 D-1, verified), so a Flags-only
    ///     read of a TES4 stream is wrong: 19,448 retail shapes store Flags 0 against u32 (2, 1).
    /// </summary>
    internal static VertexColorPropertyInfo? ReadVertexColorProperty(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        foreach (var propRef in propertyRefs)
        {
            if (propRef < 0 || propRef >= nif.Blocks.Count)
            {
                continue;
            }

            var propBlock = nif.Blocks[propRef];
            if (propBlock.TypeName != "NiVertexColorProperty")
            {
                continue;
            }

            var pos = propBlock.DataOffset;
            var end = propBlock.DataOffset + propBlock.Size;
            if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian, nif.HasInlineStrings,
                    nif.BinaryVersion) || pos + sizeof(ushort) > end)
            {
                return null;
            }

            var flags = BinaryUtils.ReadUInt16(data, pos, nif.IsBigEndian);
            if (nif.BinaryVersion <= NifVersions.Gamebryo20005)
            {
                return pos + sizeof(ushort) + 2 * sizeof(uint) <= end
                    ? new VertexColorPropertyInfo(
                        propRef,
                        flags,
                        BinaryUtils.ReadUInt32(data, pos + sizeof(ushort), nif.IsBigEndian),
                        BinaryUtils.ReadUInt32(data, pos + sizeof(ushort) + sizeof(uint), nif.IsBigEndian))
                    : null;
            }

            return new VertexColorPropertyInfo(propRef, flags, (uint)((flags >> 4) & 0x3), (uint)((flags >> 3) & 0x1));
        }

        return null;
    }

    /// <summary>
    ///     The Flags of the first NiZBufferProperty in the (inheritance-merged, nearest first) property refs of a
    ///     NetImmerse 4.0.0.2 shape (Morrowind), or null: for another version, without the property, or when the block
    ///     is truncated. At 4.0.0.2 the block is NiObjectNET then a u16 Flags and nothing else (nif.xml; Morrowind.exe's
    ///     LoadBinary 0x6e9610 reads the flags only, MW-K8).
    /// </summary>
    internal static ushort? ReadTes3ZBufferFlags(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        if (nif.BinaryVersion != NifVersions.NetImmerse4002)
        {
            return null;
        }

        foreach (var propRef in propertyRefs)
        {
            if (propRef < 0 || propRef >= nif.Blocks.Count)
            {
                continue;
            }

            var propBlock = nif.Blocks[propRef];
            if (propBlock.TypeName != "NiZBufferProperty")
            {
                continue;
            }

            var pos = propBlock.DataOffset;
            var end = propBlock.DataOffset + propBlock.Size;
            if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian, nif.HasInlineStrings,
                    nif.BinaryVersion) || pos + sizeof(ushort) > end)
            {
                return null;
            }

            return BinaryUtils.ReadUInt16(data, pos, nif.IsBigEndian);
        }

        return null;
    }

    /// <summary>
    ///     Read material alpha from NiMaterialProperty.
    /// </summary>
    internal static float ReadMaterialAlpha(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        return ReadMaterialProperty(data, nif, propertyRefs).Alpha;
    }

    /// <summary>
    ///     Read material specular color from NiMaterialProperty (3 floats: R, G, B).
    /// </summary>
    internal static (float R, float G, float B) ReadMaterialSpecularColor(byte[] data, NifInfo nif,
        List<int> propertyRefs)
    {
        var info = ReadMaterialProperty(data, nif, propertyRefs);
        return (info.SpecularR, info.SpecularG, info.SpecularB);
    }

    /// <summary>
    ///     Read material glossiness from NiMaterialProperty.
    /// </summary>
    internal static float ReadMaterialGlossiness(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        return ReadMaterialProperty(data, nif, propertyRefs).Glossiness;
    }

    internal static MaterialPropertyInfo ReadMaterialProperty(byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        var defaultInfo = new MaterialPropertyInfo(1f, DefaultMaterialGlossiness, 0f, 0f, 0f);

        foreach (var propRef in propertyRefs)
        {
            if (propRef < 0 || propRef >= nif.Blocks.Count)
            {
                continue;
            }

            var propBlock = nif.Blocks[propRef];
            if (propBlock.TypeName != "NiMaterialProperty")
            {
                continue;
            }

            var pos = propBlock.DataOffset;
            var end = pos + propBlock.Size;
            if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, nif.IsBigEndian, nif.HasInlineStrings,
                    nif.BinaryVersion))
            {
                return defaultInfo;
            }

            var specularColorOffset = pos + GetMaterialSpecularColorOffset(nif);
            var glossinessOffset = pos + GetMaterialGlossinessOffset(nif);
            var alphaOffset = pos + GetMaterialAlphaOffset(nif);
            if (glossinessOffset + 4 > end || alphaOffset + 4 > end)
            {
                return defaultInfo;
            }

            var specR = 0f;
            var specG = 0f;
            var specB = 0f;
            if (specularColorOffset + 12 <= end)
            {
                specR = BinaryUtils.ReadFloat(data, specularColorOffset, nif.IsBigEndian);
                specG = BinaryUtils.ReadFloat(data, specularColorOffset + 4, nif.IsBigEndian);
                specB = BinaryUtils.ReadFloat(data, specularColorOffset + 8, nif.IsBigEndian);
            }

            // Legacy streams (BsVersion < 26 — TES3/TES4-era Gamebryo) lay Ambient(12) + Diffuse(12)
            // immediately before the specular color: the same 24 bytes GetMaterialSpecularColorOffset
            // skips under this exact guard. Bethesda streams (FO3+) removed both lanes, so they stay
            // null there — consumers must treat null as "no authored color", never as black.
            (float R, float G, float B)? ambientColor = null;
            (float R, float G, float B)? diffuseColor = null;
            if (nif.BsVersion < 26 &&
                specularColorOffset - 24 >= pos &&
                specularColorOffset <= end)
            {
                var ambientOffset = specularColorOffset - 24;
                var diffuseOffset = specularColorOffset - 12;
                ambientColor = (
                    BinaryUtils.ReadFloat(data, ambientOffset, nif.IsBigEndian),
                    BinaryUtils.ReadFloat(data, ambientOffset + 4, nif.IsBigEndian),
                    BinaryUtils.ReadFloat(data, ambientOffset + 8, nif.IsBigEndian));
                diffuseColor = (
                    BinaryUtils.ReadFloat(data, diffuseOffset, nif.IsBigEndian),
                    BinaryUtils.ReadFloat(data, diffuseOffset + 4, nif.IsBigEndian),
                    BinaryUtils.ReadFloat(data, diffuseOffset + 8, nif.IsBigEndian));
            }

            // Emissive color sits between the specular color and glossiness in every layout the
            // spec/glossiness offsets already handle. FO3+ (BS > 26) appends an Emissive Mult float
            // after Alpha; older streams have none (mult stays 1).
            var emissiveOffset = specularColorOffset + 12;
            var emR = 1f;
            var emG = 1f;
            var emB = 1f;
            if (emissiveOffset + 12 <= end)
            {
                emR = BinaryUtils.ReadFloat(data, emissiveOffset, nif.IsBigEndian);
                emG = BinaryUtils.ReadFloat(data, emissiveOffset + 4, nif.IsBigEndian);
                emB = BinaryUtils.ReadFloat(data, emissiveOffset + 8, nif.IsBigEndian);
            }

            var emissiveMult = 1f;
            if (nif.BsVersion > 26 && alphaOffset + 8 <= end)
            {
                emissiveMult = BinaryUtils.ReadFloat(data, alphaOffset + 4, nif.IsBigEndian);
            }

            return new MaterialPropertyInfo(
                BinaryUtils.ReadFloat(data, alphaOffset, nif.IsBigEndian),
                BinaryUtils.ReadFloat(data, glossinessOffset, nif.IsBigEndian),
                specR, specG, specB,
                emR, emG, emB, emissiveMult, true,
                ambientColor, diffuseColor,
                NifObjectBlockReader.ReadBlockName(data, propBlock, nif));
        }

        return defaultInfo;
    }

    /// <summary>
    ///     The material's emissive glow color × Emissive Mult, or null when the property list has no
    ///     NiMaterialProperty. For FO3/FNV SHADER_NOLIGHTING shapes this IS the rendered glow color —
    ///     the diffuse is typically a white gradient sheet (e.g. shared\shadefade01.dds) that the
    ///     emissive tints (NV_BarrelPile03's goo: white gradient × green (0.05, 1, 0) × 2).
    /// </summary>
    internal static (float R, float G, float B)? ReadMaterialEmissive(byte[] data, NifInfo nif,
        List<int> propertyRefs)
    {
        var info = ReadMaterialProperty(data, nif, propertyRefs);
        if (!info.HasMaterial)
        {
            return null;
        }

        return (info.EmissiveR * info.EmissiveMult,
            info.EmissiveG * info.EmissiveMult,
            info.EmissiveB * info.EmissiveMult);
    }

    /// <summary>
    ///     The material's authored diffuse color, or null when the property list has no
    ///     NiMaterialProperty at all or the stream is Bethesda-era (BsVersion >= 26 materials carry
    ///     no ambient/diffuse lanes). Mirrors <see cref="ReadMaterialEmissive" />'s null-guarded
    ///     shape deliberately: a material-less shape MUST resolve null (not a black default), or
    ///     every untextured shape in every game would tint black.
    /// </summary>
    internal static (float R, float G, float B)? ReadMaterialDiffuse(byte[] data, NifInfo nif,
        List<int> propertyRefs)
    {
        var info = ReadMaterialProperty(data, nif, propertyRefs);
        if (!info.HasMaterial)
        {
            return null;
        }

        return info.Diffuse;
    }

    private static int GetMaterialGlossinessOffset(NifInfo nif)
    {
        return GetMaterialSpecularColorOffset(nif) + 12 + 12;
    }

    private static int GetMaterialAlphaOffset(NifInfo nif)
    {
        return GetMaterialGlossinessOffset(nif) + 4;
    }

    private static int GetMaterialSpecularColorOffset(NifInfo nif)
    {
        var offset = 0;

        // Legacy NIF versions stored a NiMaterialProperty flags field before the color data.
        if (nif.BinaryVersion != 0 &&
            nif.BinaryVersion <= LegacyMaterialPropertyFlagsMaxVersion)
        {
            offset += 2;
        }

        // Older BS versions include ambient + diffuse colors; Fallout 3 / New Vegas do not.
        if (nif.BsVersion < 26)
        {
            offset += 24;
        }

        return offset;
    }

    /// <summary>
    ///     Read animated emissive color from NiMaterialColorController → NiPoint3Interpolator → NiPosData.
    ///     Returns the first keyframe's RGB color, or null if no emissive controller exists.
    /// </summary>
    internal static (float R, float G, float B)? ReadAnimatedEmissiveColor(
        byte[] data, NifInfo nif, List<int> propertyRefs)
    {
        foreach (var propRef in propertyRefs)
        {
            if (propRef < 0 || propRef >= nif.Blocks.Count)
                continue;

            var propBlock = nif.Blocks[propRef];
            if (propBlock.TypeName != "NiMaterialProperty")
                continue;

            // Read controller ref from NiObjectNET header
            var controllerRef = NifBinaryCursor.ReadNiObjectNETControllerRef(
                data, propBlock.DataOffset, propBlock.DataOffset + propBlock.Size, nif.IsBigEndian,
                nif.HasInlineStrings);
            if (controllerRef < 0 || controllerRef >= nif.Blocks.Count)
                continue;

            var ctrlBlock = nif.Blocks[controllerRef];
            if (ctrlBlock.TypeName != "NiMaterialColorController")
                continue;

            // NiMaterialColorController inherits NiTimeController (NOT NiObjectNET).
            // Layout from block data start:
            //   NiTimeController: nextCtrl(4) + flags(2) + freq(4) + phase(4) +
            //                     startTime(4) + stopTime(4) + target(4) = 26 bytes
            //   NiSingleInterpController: interpolator ref (4)
            //   NiMaterialColorController: targetColor (2)
            var ctrlPos = ctrlBlock.DataOffset;
            var ctrlEnd = ctrlPos + ctrlBlock.Size;

            // Skip NiTimeController fields (26 bytes) to reach interpolator ref
            ctrlPos += 26;
            if (ctrlPos + 6 > ctrlEnd)
                continue;

            var interpolatorRef = BinaryUtils.ReadInt32(data, ctrlPos, nif.IsBigEndian);
            var targetColor = BinaryUtils.ReadUInt16(data, ctrlPos + 4, nif.IsBigEndian);

            // targetColor: 3 = TC_SELF_ILLUM (emissive). Also accept 1 = TC_DIFFUSE
            // as it can serve a similar glow purpose.
            if (targetColor != 3 && targetColor != 1)
                continue;

            if (interpolatorRef < 0 || interpolatorRef >= nif.Blocks.Count)
                continue;

            var interpBlock = nif.Blocks[interpolatorRef];
            if (interpBlock.TypeName != "NiPoint3Interpolator")
                continue;

            // NiPoint3Interpolator: NiObjectNET header skipped,
            // then: value (Vector3 = 12 bytes) + data ref (4 bytes)
            var interpPos = interpBlock.DataOffset;
            var interpEnd = interpPos + interpBlock.Size;

            // NiPoint3Interpolator is a NiKeyBasedInterpolator (no NiObjectNET header).
            // Layout: value.x(4) + value.y(4) + value.z(4) + dataRef(4) = 16 bytes
            if (interpPos + 16 > interpEnd)
                continue;

            // Read the static value from the interpolator (fallback if no keyframes)
            var staticR = BinaryUtils.ReadFloat(data, interpPos, nif.IsBigEndian);
            var staticG = BinaryUtils.ReadFloat(data, interpPos + 4, nif.IsBigEndian);
            var staticB = BinaryUtils.ReadFloat(data, interpPos + 8, nif.IsBigEndian);
            var dataRef = BinaryUtils.ReadInt32(data, interpPos + 12, nif.IsBigEndian);

            // Try to read first keyframe from NiPosData for a more accurate value
            if (dataRef >= 0 && dataRef < nif.Blocks.Count)
            {
                var dataBlock = nif.Blocks[dataRef];
                if (dataBlock.TypeName == "NiPosData")
                {
                    var dataPos = dataBlock.DataOffset;
                    var dataEnd = dataPos + dataBlock.Size;
                    if (dataPos + 8 <= dataEnd)
                    {
                        var numKeys = BinaryUtils.ReadInt32(data, dataPos, nif.IsBigEndian);
                        if (numKeys > 0)
                        {
                            dataPos += 8; // skip numKeys + interpolation type
                            dataPos += 4; // skip first key's time value
                            if (dataPos + 12 <= dataEnd)
                            {
                                return (
                                    BinaryUtils.ReadFloat(data, dataPos, nif.IsBigEndian),
                                    BinaryUtils.ReadFloat(data, dataPos + 4, nif.IsBigEndian),
                                    BinaryUtils.ReadFloat(data, dataPos + 8, nif.IsBigEndian));
                            }
                        }
                    }
                }
            }

            // Fall back to interpolator's static value
            if (staticR > 0f || staticG > 0f || staticB > 0f)
                return (staticR, staticG, staticB);
        }

        return null;
    }

    /// <summary>
    ///     Parsed NiAlphaProperty fields: blend/test enables, test threshold/function, and source/destination blend
    ///     modes.
    /// </summary>
    internal readonly record struct AlphaPropertyInfo(
        bool HasAlphaBlend,
        bool HasAlphaTest,
        byte AlphaTestThreshold,
        byte AlphaTestFunction,
        byte SrcBlendMode,
        byte DstBlendMode);

    /// <summary>
    ///     Parsed NiMaterialProperty fields: overall alpha, glossiness, specular color, and the
    ///     emissive color (× the FO3+ Emissive Mult when present). <see cref="HasMaterial" /> is false when
    ///     the property list carried no NiMaterialProperty at all (defaults returned).
    /// </summary>
    internal readonly record struct MaterialPropertyInfo(
        float Alpha,
        float Glossiness,
        float SpecularR,
        float SpecularG,
        float SpecularB,
        float EmissiveR = 1f,
        float EmissiveG = 1f,
        float EmissiveB = 1f,
        float EmissiveMult = 1f,
        bool HasMaterial = false,
        // Legacy (BsVersion < 26) NiMaterialProperty ambient/diffuse lanes. Null on Bethesda
        // streams (FO3+ removed the fields) and when the shape has no material.
        (float R, float G, float B)? Ambient = null,
        (float R, float G, float B)? Diffuse = null,
        string? Name = null);

    /// <summary>
    ///     Parsed NiVertexColorProperty: its block index, the stored Flags word, and the Vertex Mode and Lighting
    ///     Mode as the stream stores them (the u32 fields through 20.0.0.5, the Flags bits from 20.1.0.3). Out-of-range
    ///     stored values are kept as stored; NifLegacyEmissiveLightingPolicy composes them the way Oblivion.exe does.
    /// </summary>
    internal readonly record struct VertexColorPropertyInfo(
        int BlockIndex,
        ushort Flags,
        uint SourceVertexMode,
        uint LightingMode);
}
