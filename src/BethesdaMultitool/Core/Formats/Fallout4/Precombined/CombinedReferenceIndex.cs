using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>The three arrays of one parsed XCRI subrecord, in stored order.</summary>
/// <param name="MeshKeys">The cell's m precombined mesh keys, flag bits 31 and 30 as stored.</param>
/// <param name="ReferenceFormIds">The listed references' FormIDs (file-local, as stored).</param>
/// <param name="ReferenceMeshKeys">The mesh key paired with each reference; 0 for every reference below form version 0x72.</param>
internal sealed record CombinedReferenceArrays(uint[] MeshKeys, uint[] ReferenceFormIds, uint[] ReferenceMeshKeys);

/// <summary>
///     A Fallout 4 CELL's XCRI, the list ExtraCombinedRefs is built from (FO4-PRECOMBINE rule R5; H7, Read in
///     Fallout4.exe 1.10.155, Measured: 4,600 of 4,600 retail subrecords tile as 8 + 4m + 4n): u32 m, u32 n, then m u32
///     mesh keys, then n DWORDS. From form version 0x72 the dwords are n/2 pairs (reference FormID, mesh key); below it
///     each dword is a reference with key 0 (K1: the count is of dwords, not pairs). Little-endian only.
/// </summary>
internal static class CombinedReferenceIndex
{
    /// <summary>The first form version whose XCRI dwords are (reference, key) pairs.</summary>
    internal const int PairedFormVersion = 0x72;

    /// <summary>Parses one XCRI subrecord.</summary>
    /// <param name="data">The subrecord's data, little-endian.</param>
    /// <param name="formVersion">
    ///     The CELL record header's form version. That this is the word the engine tests is Inferred (X9); every retail
    ///     XCRI record is version 131.
    /// </param>
    /// <param name="arrays">The three arrays, when the subrecord is accepted.</param>
    /// <param name="refusal">Why the subrecord was refused, otherwise null.</param>
    /// <returns>True when the subrecord tiles exactly and, from 0x72, holds whole pairs.</returns>
    internal static bool TryParse(
        ReadOnlySpan<byte> data,
        int formVersion,
        [NotNullWhen(true)] out CombinedReferenceArrays? arrays,
        [NotNullWhen(false)] out string? refusal)
    {
        arrays = null;
        if (data.Length < 8)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"{data.Length} bytes, shorter than the two counts");
            return false;
        }

        var meshKeyCount = BinaryPrimitives.ReadUInt32LittleEndian(data);
        var dwordCount = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        var expected = 8 + (4L * meshKeyCount) + (4L * dwordCount);
        if (expected != data.Length)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"{meshKeyCount} mesh keys and {dwordCount} dwords need {expected} bytes; the subrecord holds {data.Length}");
            return false;
        }

        var paired = formVersion >= PairedFormVersion;
        if (paired && dwordCount % 2 != 0)
        {
            refusal = string.Create(CultureInfo.InvariantCulture,
                $"{dwordCount} dwords at form version {formVersion} do not form whole (reference, mesh key) pairs");
            return false;
        }

        var meshKeys = new uint[meshKeyCount];
        for (var i = 0; i < meshKeys.Length; i++)
        {
            meshKeys[i] = BinaryPrimitives.ReadUInt32LittleEndian(data[(8 + (4 * i))..]);
        }

        var dwords = data[(8 + (4 * meshKeys.Length))..];
        var referenceCount = paired ? (int)(dwordCount / 2) : (int)dwordCount;
        var referenceFormIds = new uint[referenceCount];
        var referenceMeshKeys = new uint[referenceCount];
        for (var i = 0; i < referenceCount; i++)
        {
            if (paired)
            {
                referenceFormIds[i] = BinaryPrimitives.ReadUInt32LittleEndian(dwords[(8 * i)..]);
                referenceMeshKeys[i] = BinaryPrimitives.ReadUInt32LittleEndian(dwords[((8 * i) + 4)..]);
            }
            else
            {
                referenceFormIds[i] = BinaryPrimitives.ReadUInt32LittleEndian(dwords[(4 * i)..]);
            }
        }

        arrays = new CombinedReferenceArrays(meshKeys, referenceFormIds, referenceMeshKeys);
        refusal = null;
        return true;
    }

    /// <summary>
    ///     Maps each listed reference of <paramref name="cell" /> to its mesh key. A reference listed twice keeps its
    ///     last pair, as a map insert would (Inferred; no retail cell repeats a reference, Measured in D24 and D26).
    /// </summary>
    /// <param name="cell">The cell; its FormIDs as the caller holds them (rebased in a Load Order).</param>
    /// <returns>The map; empty when the cell carries no XCRI.</returns>
    /// <exception cref="ArgumentException">The cell's two reference arrays differ in length.</exception>
    internal static IReadOnlyDictionary<uint, uint> BuildLookup(CellRecord cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        if (cell.CombinedReferenceFormIds is not { } references || cell.CombinedReferenceMeshKeys is not { } keys)
        {
            return new Dictionary<uint, uint>();
        }

        if (references.Length != keys.Length)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"CELL 0x{cell.FormId:X8} lists {references.Length} combined references but {keys.Length} mesh keys."),
                nameof(cell));
        }

        var lookup = new Dictionary<uint, uint>(references.Length);
        for (var i = 0; i < references.Length; i++)
        {
            lookup[references[i]] = keys[i];
        }

        return lookup;
    }
}
