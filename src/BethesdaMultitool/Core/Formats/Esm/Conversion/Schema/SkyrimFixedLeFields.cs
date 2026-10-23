using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Esm.Conversion.Schema;

/// <summary>
///     The subrecord fields the Skyrim Xbox 360 master (2011-9-27) stores little-endian inside an otherwise big-endian
///     record: the Skyrim side of <see cref="SubrecordSchemaRegistry.GetFixedLeLayout" />, which never applies the
///     Fallout 3 and New Vegas conversion schema to Skyrim.
///     <para>
///         Measured 2026-10-22, field by field, on the four subrecords that schema used to reach on Skyrim, against
///         the PC twin (the 2011-10-6 Steam Disc master), counting only fields whose PC bytes are not a palindrome
///         (a zero reads the same either way and decides nothing):
///     </para>
///     <list type="bullet">
///         <item>
///             ADDN DNAM (4 bytes): +2, the Flags u16, little-endian on 89 of 89. +0, the Master Particle System
///             Cap, is zero on all 89 and stays in the record's byte order.
///         </item>
///         <item>
///             BPTD BPND (84 bytes): +68 and +72, the Severable and Explodable Impact DataSet FormIDs,
///             little-endian on 12 of 12 each. Its floats are big-endian (+0, +24, +40 and +80 on 76 of 76); the
///             debris and explosion fields from +10 to +36 are zero on all 76 and stay in the record's byte order.
///         </item>
///         <item>
///             WEAP DNAM (100 bytes): +12, the Flags u16, little-endian on 1,377 of 1,377 (1,107 undecided).
///             Its On Hit u32 at +36 is zero on all 2,484 retail weapons and stays in the record's byte order, like
///             its big-endian neighbors (Flags2 at +40 on 1,354 of 1,354, Skill at +76 on 2,478 of 2,478; Inferred).
///         </item>
///         <item>
///             WEAP CRDT (16 bytes) has none: Damage (+0) is big-endian on 2,221 of 2,221 and % Mult (+4) on 2,395
///             of 2,395, and the Effect FormID at +12 is zero on all 2,484.
///         </item>
///     </list>
///     <para>
///         Any other Skyrim subrecord is unmeasured here and reads in the record's byte order (Open: the console
///         record census lists further little-endian candidates for the Skyrim converter).
///     </para>
/// </summary>
internal static class SkyrimFixedLeFields
{
    /// <summary>Every measured field, by signature and offset.</summary>
    internal static readonly ImmutableArray<SubrecordSchemaRegistry.FixedLeFieldInfo> Fields =
    [
        new("BPND", "BPTD", 84, 68, 4, LeFieldKind.LittleEndian, SubrecordFieldType.FormIdLittleEndian,
            "Severable - Impact DataSet"),
        new("BPND", "BPTD", 84, 72, 4, LeFieldKind.LittleEndian, SubrecordFieldType.FormIdLittleEndian,
            "Explodable - Impact DataSet"),
        new("DNAM", "ADDN", 4, 2, 2, LeFieldKind.LittleEndian, SubrecordFieldType.UInt16LittleEndian, "Flags"),
        new("DNAM", "WEAP", 100, 12, 2, LeFieldKind.LittleEndian, SubrecordFieldType.UInt16LittleEndian, "Flags")
    ];

    private static readonly Dictionary<(string Signature, string? RecordType, int? DataLength),
        IReadOnlyDictionary<int, LeFieldKind>> Layouts = BuildLayouts();

    /// <summary>
    ///     The measured little-endian offsets of one Skyrim subrecord, keyed exactly by signature, record and length,
    ///     or null when none is measured.
    /// </summary>
    /// <param name="signature">Subrecord signature.</param>
    /// <param name="recordType">Parent record signature.</param>
    /// <param name="dataLength">The subrecord's byte length.</param>
    internal static IReadOnlyDictionary<int, LeFieldKind>? GetLayout(
        string signature, string recordType, int dataLength)
    {
        return Layouts.TryGetValue((signature, recordType, dataLength), out var layout) ? layout : null;
    }

    private static Dictionary<(string Signature, string? RecordType, int? DataLength),
        IReadOnlyDictionary<int, LeFieldKind>> BuildLayouts()
    {
        var layouts = new Dictionary<(string Signature, string? RecordType, int? DataLength),
            IReadOnlyDictionary<int, LeFieldKind>>();
        foreach (var group in Fields.GroupBy(field => (field.Signature, field.RecordType, field.DataLength)))
        {
            layouts[group.Key] = group.ToDictionary(field => field.Offset, field => field.Kind);
        }

        return layouts;
    }
}
