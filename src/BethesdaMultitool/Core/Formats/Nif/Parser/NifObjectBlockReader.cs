using System.Numerics;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Parser;

/// <summary>
///     Reads common NiObjectNET and NiAVObject data used by the renderer.
/// </summary>
internal static class NifObjectBlockReader
{
    /// <summary>
    ///     Reads the mode appended by <c>NiBillboardNode</c>. NIF 10.1+ serializes a dedicated
    ///     ushort after the inherited <c>NiNode</c> payload; older files pack the four supported
    ///     modes into NiAVObject flag bits 5-6.
    ///     <para>
    ///         TES4-era streams (Oblivion) face by the stored value &amp; 7: NiBillboardNode::RotateToCamera tests the
    ///         in-memory mode &amp; 7 (0x00721BCF), and LoadBinary (0x00722510) ORs bit 3 into the loaded word on every
    ///         load (0x007225A1), so the stored bit 3 is ignored and Oblivion's stored 9, 13, 12 and 10 face as 1, 5,
    ///         4 and 2 (design FIRE-1 D-5, verified). Modes 6 and 7 leave the node unfaced in the engine and keep the
    ///         RotateAboutUp fallback here (no retail node stores them). Fallout 3, New Vegas and Skyrim keep the
    ///         unmasked value. Unverified for TES4: below 10.1.0.0 the engine takes the mode from another stashed
    ///         word (verdict C-5), not flags bits 5-6; no retail TES4 billboard is that old.
    ///     </para>
    /// </summary>
    internal static NifBillboardMode ReadBillboardMode(
        byte[] data,
        BlockInfo block,
        uint binaryVersion,
        bool be,
        bool hasInlineStrings = false)
    {
        if (binaryVersion >= NifVersions.Gamebryo10100)
        {
            if (block.Size < sizeof(ushort) || block.DataOffset < 0 ||
                block.DataOffset + block.Size > data.Length)
            {
                return NifBillboardMode.RotateAboutUp;
            }

            var raw = BinaryUtils.ReadUInt16(data, block.DataOffset + block.Size - sizeof(ushort), be);
            if (NifVersions.IsTes4Era(binaryVersion))
            {
                raw &= 0x7;
            }

            return Enum.IsDefined(typeof(NifBillboardMode), raw)
                ? (NifBillboardMode)raw
                : NifBillboardMode.RotateAboutUp;
        }

        var pos = block.DataOffset;
        var end = Math.Min(data.Length, block.DataOffset + block.Size);
        if (!NifBinaryCursor.SkipNiObjectNET(
                data, ref pos, end, be, hasInlineStrings, binaryVersion) || pos + sizeof(ushort) > end)
        {
            return NifBillboardMode.RotateAboutUp;
        }

        var flags = BinaryUtils.ReadUInt16(data, pos, be);
        return (NifBillboardMode)((flags >> 5) & 0x3);
    }

    /// <summary>
    ///     True when an NiAVObject-derived block (a node or geometry shape) has its <c>Hidden</c> flag set
    ///     (NiAVObject Flags bit 0 = APP_CULLED) — the engine does not render it. The Flags field sits right
    ///     after the NiObjectNET header: 4 bytes for <c>bsVersion &gt; 26</c> (FO3+), 2 bytes otherwise
    ///     (same split as <see cref="ParseNiAVObjectTransform" />). Returns false when the header can't be
    ///     read so a malformed block is treated as visible rather than silently dropped.
    /// </summary>
    internal static bool IsHidden(
        byte[] data,
        BlockInfo block,
        uint bsVersion,
        uint binaryVersion,
        bool be,
        bool hasInlineStrings = false)
    {
        var pos = block.DataOffset;
        var end = block.DataOffset + block.Size;
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, be, hasInlineStrings, binaryVersion))
        {
            return false;
        }

        if (bsVersion > 26)
        {
            return pos + 4 <= end && (BinaryUtils.ReadUInt32(data, pos, be) & 1u) != 0;
        }

        return pos + 2 <= end && (BinaryUtils.ReadUInt16(data, pos, be) & 1) != 0;
    }

    internal static Matrix4x4 ParseNiAVObjectTransform(
        byte[] data,
        BlockInfo block,
        uint bsVersion,
        uint binaryVersion,
        bool be,
        bool hasInlineStrings = false)
    {
        var pos = block.DataOffset;
        var end = block.DataOffset + block.Size;
        // Legacy NetImmerse (Morrowind) uses the single Extra Data ref form of the NiObjectNET header.
        // The transform itself (Flags + Translation/Rotation/Scale) is identical; Velocity follows it and
        // does not affect the matrix, so no further legacy branching is needed here.
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref pos, end, be, hasInlineStrings, binaryVersion))
        {
            return Matrix4x4.Identity;
        }

        if (bsVersion > 26)
        {
            if (pos + 4 > end)
            {
                return Matrix4x4.Identity;
            }

            pos += 4;
        }
        else
        {
            if (pos + 2 > end)
            {
                return Matrix4x4.Identity;
            }

            pos += 2;
        }

        if (pos + 12 + 36 + 4 > end)
        {
            return Matrix4x4.Identity;
        }

        var tx = BinaryUtils.ReadFloat(data, pos, be);
        var ty = BinaryUtils.ReadFloat(data, pos + 4, be);
        var tz = BinaryUtils.ReadFloat(data, pos + 8, be);
        pos += 12;

        var rotation = new float[9];
        for (var i = 0; i < rotation.Length; i++)
        {
            rotation[i] = BinaryUtils.ReadFloat(data, pos + i * 4, be);
        }

        pos += 36;
        var scale = BinaryUtils.ReadFloat(data, pos, be);
        return new Matrix4x4(
            rotation[0] * scale,
            rotation[3] * scale,
            rotation[6] * scale,
            0,
            rotation[1] * scale,
            rotation[4] * scale,
            rotation[7] * scale,
            0,
            rotation[2] * scale,
            rotation[5] * scale,
            rotation[8] * scale,
            0,
            tx,
            ty,
            tz,
            1);
    }

    internal static string? ReadBlockName(byte[] data, BlockInfo block, NifInfo nif)
    {
        if (block.Size < 4)
        {
            return null;
        }

        // Older NIFs (Oblivion/Morrowind) have no string table; the measure pass captured each
        // block's inline NiObjectNET.Name into BlockNames.
        if (nif.HasInlineStrings)
        {
            return nif.BlockNames.GetValueOrDefault(block.Index);
        }

        var nameIndex = BinaryUtils.ReadInt32(
            data,
            block.DataOffset,
            nif.IsBigEndian);
        return nameIndex < 0 || nameIndex >= nif.Strings.Count
            ? null
            : nif.Strings[nameIndex];
    }

    /// <summary>
    ///     Read the "Prn" (parent node) extra data from a NiNode/NiAVObject block.
    ///     Returns the bone name string (e.g., "Bip01 Spine2") if found, null otherwise.
    /// </summary>
    internal static string? ReadParentNodeExtraData(byte[] data, BlockInfo block, NifInfo nif)
    {
        return ReadStringExtraData(data, block, nif, "Prn");
    }

    /// <summary>
    ///     Read the "UPB" user property buffer string from a NiNode/NiAVObject block.
    /// </summary>
    internal static string? ReadUserPropertyBufferExtraData(byte[] data, BlockInfo block, NifInfo nif)
    {
        return ReadStringExtraData(data, block, nif, "UPB");
    }

    /// <summary>
    ///     Read attachment-bone metadata from a node. Most NIFs use "Prn"; some weapon
    ///     subtrees store the equivalent parent bone in the "UPB" string instead.
    /// </summary>
    internal static string? ReadAttachmentBoneExtraData(byte[] data, BlockInfo block, NifInfo nif)
    {
        var prn = ReadParentNodeExtraData(data, block, nif);
        if (!string.IsNullOrWhiteSpace(prn))
        {
            return prn;
        }

        var upb = ReadUserPropertyBufferExtraData(data, block, nif);
        return TryParseAttachmentBoneFromUserPropertyBuffer(upb);
    }

    private static string? ReadStringExtraData(
        byte[] data,
        BlockInfo block,
        NifInfo nif,
        string extraDataName)
    {
        var be = nif.IsBigEndian;
        var pos = block.DataOffset;
        var end = block.DataOffset + block.Size;

        // TES4 uses inline SizedStrings; later games use string-table indices.
        // The older single-reference extra-data chain is not this list layout.
        if (!NifVersions.HasExtraDataList(nif.BinaryVersion) ||
            !NifBinaryCursor.SkipName(data, ref pos, end, be, nif.HasInlineStrings))
        {
            return null;
        }

        if (pos + 4 > end)
        {
            return null;
        }

        var numExtraData = (int)BinaryUtils.ReadUInt32(data, pos, be);
        pos += 4;

        if (numExtraData <= 0 || numExtraData > 100 || pos + numExtraData * 4 > end)
        {
            return null;
        }

        string? inlineValue = null;
        var foundInlineName = false;
        for (var i = 0; i < numExtraData; i++)
        {
            var edRef = BinaryUtils.ReadInt32(data, pos, be);
            pos += 4;

            if (edRef < 0 || edRef >= nif.Blocks.Count)
            {
                continue;
            }

            var edBlock = nif.Blocks[edRef];
            if (nif.HasInlineStrings)
            {
                var extraPos = edBlock.DataOffset;
                var extraEnd = edBlock.DataOffset + edBlock.Size;
                var name = NifBinaryCursor.ReadSizedString(data, ref extraPos, extraEnd, be);
                if (!string.Equals(name, extraDataName, StringComparison.Ordinal))
                {
                    continue;
                }

                // TES4 looks up the exact name before checking NiStringExtraData (006FF9C0/00479176).
                // Duplicate names are ambiguous; never bypass a wrong-type Prn for a later string.
                if (foundInlineName || edBlock.TypeName != "NiStringExtraData")
                {
                    return null;
                }

                foundInlineName = true;
                inlineValue = NifBinaryCursor.ReadSizedString(data, ref extraPos, extraEnd, be);
                if (inlineValue == null)
                {
                    return null;
                }

                continue;
            }

            if (edBlock.TypeName != "NiStringExtraData" || edBlock.Size < 8)
            {
                continue;
            }

            var edNameIdx = BinaryUtils.ReadInt32(data, edBlock.DataOffset, be);
            if (edNameIdx < 0 || edNameIdx >= nif.Strings.Count)
            {
                continue;
            }

            if (!string.Equals(nif.Strings[edNameIdx], extraDataName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var valueIdx = BinaryUtils.ReadInt32(data, edBlock.DataOffset + 4, be);
            if (valueIdx >= 0 && valueIdx < nif.Strings.Count)
            {
                return nif.Strings[valueIdx];
            }
        }

        return inlineValue;
    }

    private static string? TryParseAttachmentBoneFromUserPropertyBuffer(string? userPropertyBuffer)
    {
        if (string.IsNullOrWhiteSpace(userPropertyBuffer))
        {
            return null;
        }

        var trimmed = userPropertyBuffer.Trim();
        if (trimmed.Length == 0 || trimmed.Contains('='))
        {
            return null;
        }

        return trimmed.StartsWith("Bip01", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "Weapon", StringComparison.OrdinalIgnoreCase)
            ? trimmed
            : null;
    }
}
