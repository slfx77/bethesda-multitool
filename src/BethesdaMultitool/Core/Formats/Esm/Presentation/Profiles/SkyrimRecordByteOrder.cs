using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     The byte order of the Skyrim record a profile builds (SK-VIEWS-2). The decoder reads every field the schema
///     models in the record's own byte order (the Xbox 360 master is big-endian, with the game-scoped little-endian
///     overlay of SkyrimFixedLeFields applied), but a subrecord it leaves raw keeps its bytes as stored: a weapon's or
///     armor's EITM and EAMT, an armor's BODT or BOD2, the tail of a weapon's CRDT and an actor's CNTO. A profile is
///     handed the tree alone, so it asks the record set which of its weapons, armors and actors are big-endian. Without
///     a record set a record reads little-endian, as every PC plugin is.
///     <para>
///         Measured on the Xbox 360 master against the original PC master, paired by FormID (SK-VIEWS-2
///         measure/analyze.txt, tools/analyze.py): EITM 2,293 of 2,293 weapons and 2,167 of 2,167 armors, EAMT 2,273 of
///         2,273, the BODT slots 2,762 of 2,762 and armor type 2,753 of 2,753, and 3,474 of 3,474 inventories of equal
///         length equal the PC values read big-endian; read little-endian, none of the EITM, EAMT, slots or
///         inventories does. The records are indexed once per record set (it is not changed after its load).
///     </para>
/// </summary>
internal static class SkyrimRecordByteOrder
{
    private static readonly ConditionalWeakTable<RecordCollection, HashSet<uint>> BigEndianForms = new();

    /// <summary>Whether the weapon, armor or actor <paramref name="formId" /> of the set is big-endian.</summary>
    internal static bool IsBigEndian(RecordCollection? records, uint formId)
    {
        return records is not null && BigEndianForms.GetValue(records, Collect).Contains(formId);
    }

    /// <summary>The u32 at <paramref name="offset" /> in the given byte order, or null past the end.</summary>
    internal static uint? U32(byte[]? data, int offset, bool bigEndian)
    {
        if (data is null || offset < 0 || offset + 4 > data.Length)
        {
            return null;
        }

        return bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset, 4))
            : BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
    }

    /// <summary>The u16 at <paramref name="offset" /> in the given byte order, or null past the end.</summary>
    internal static ushort? U16(byte[]? data, int offset, bool bigEndian)
    {
        if (data is null || offset < 0 || offset + 2 > data.Length)
        {
            return null;
        }

        return bigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset, 2))
            : BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset, 2));
    }

    // The big-endian WEAP, ARMO and NPC_ records of the set: the only types whose Skyrim view reads a raw subrecord.
    private static HashSet<uint> Collect(RecordCollection records)
    {
        var forms = new HashSet<uint>();
        foreach (var record in records.GenericRecords)
        {
            if (record.IsBigEndian && record.RecordType is "WEAP" or "ARMO" or "NPC_")
            {
                forms.Add(record.FormId);
            }
        }

        return forms;
    }
}
