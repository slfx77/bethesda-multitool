// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Strict equipment evidence using the appearance pipeline's existing record and subrecord readers.</summary>
internal static class OriginalSkyrimEquipmentSourceScanner
{
    /// <summary>Reads one armor's ETYP while retaining field framing and duplicate-value failures.</summary>
    /// <param name="data">Borrowed uncompressed ARMO subrecord bytes; they are not modified or retained.</param>
    /// <param name="fields">Subrecords already parsed from <paramref name="data" />, in stored order.</param>
    /// <param name="bigEndian">Whether numeric field values and lengths use big-endian storage.</param>
    /// <returns>Detached ETYP evidence in the source file's FormID namespace, with all detected issues.</returns>
    /// <remarks>An absent field and an explicit zero are valid native null slots; malformed evidence remains distinguishable through issues.</remarks>
    internal static OriginalSkyrimEquipmentType ReadArmor(byte[] data,
        IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian)
    {
        var issues = FramingIssues(data, fields, bigEndian);
        var values = fields.Where(field => field.Signature == "ETYP").ToArray();
        uint? id = null;
        if (values.Length > 1 || values.Any(field => field.Data.Length != 4))
            issues.Add("ARMO ETYP is duplicated or does not contain exactly one FormID.");
        else if (values.Length == 1)
            id = BinaryUtils.ReadUInt32(values[0].Data, 0, bigEndian);
        return new(id, issues.ToImmutable());
    }

    /// <summary>Reads the authored EQUP parent list and DATA word without resolving their identities.</summary>
    /// <param name="bytes">Borrowed source-file bytes containing the record; they are not modified or retained.</param>
    /// <param name="bigEndian">Whether record compression lengths and numeric subrecord values are big-endian.</param>
    /// <param name="record">The record extent and compression metadata within <paramref name="bytes" />.</param>
    /// <returns>Detached file-local parent identities, the available DATA word and any framing or value issues.</returns>
    /// <remarks>Unavailable or undecompressible record data yields an issue. Null or repeated parents remain recorded as malformed evidence.</remarks>
    internal static OriginalSkyrimEquipSlot ReadSlot(byte[] bytes, bool bigEndian, AnalyzerRecordInfo record)
    {
        var data = NpcRecordDataReader.ReadRecordData(bytes, bigEndian, record);
        if (data is null) return new([], null, ["EQUP record data is unavailable."]);
        var fields = EsmRecordParser.ParseSubrecords(data, bigEndian);
        var issues = FramingIssues(data, fields, bigEndian);
        var parents = ImmutableArray.CreateBuilder<uint>();
        var parentFields = fields.Where(field => field.Signature == "PNAM").ToArray();
        if (parentFields.Length > 1 || parentFields.Any(field => field.Data.Length % 4 != 0))
            issues.Add("EQUP PNAM is duplicated or has an incomplete parent FormID.");
        else if (parentFields.Length == 1)
            for (var offset = 0; offset < parentFields[0].Data.Length; offset += 4)
                parents.Add(BinaryUtils.ReadUInt32(parentFields[0].Data, offset, bigEndian));
        if (parents.Any(id => id == 0) || parents.Distinct().Count() != parents.Count)
            issues.Add("EQUP has null or repeated parent identities.");
        var flagsFields = fields.Where(field => field.Signature == "DATA").ToArray();
        uint? flags = null;
        if (flagsFields.Length != 1 || flagsFields[0].Data.Length != 4)
            issues.Add("EQUP requires one complete DATA field.");
        else flags = BinaryUtils.ReadUInt32(flagsFields[0].Data, 0, bigEndian);
        return new(parents.ToImmutable(), flags, issues.ToImmutable());
    }

    /// <summary>Reads the selected DOBJ's LHEQ entry from its authored DNAM key/FormID array.</summary>
    /// <param name="bytes">Borrowed source-file bytes containing the record; they are not modified or retained.</param>
    /// <param name="bigEndian">Whether record compression lengths, DNAM keys and FormIDs are big-endian.</param>
    /// <param name="record">The record extent and compression metadata within <paramref name="bytes" />.</param>
    /// <returns>Detached file-local LHEQ evidence and issues for missing, null, duplicate or malformed storage.</returns>
    /// <remarks>A retained candidate value is usable only when the issue list is empty; duplicate LHEQ entries are never silently accepted.</remarks>
    internal static OriginalSkyrimDefaultObjects ReadDefaults(byte[] bytes, bool bigEndian, AnalyzerRecordInfo record)
    {
        var data = NpcRecordDataReader.ReadRecordData(bytes, bigEndian, record);
        if (data is null) return new(null, ["DOBJ record data is unavailable."]);
        var fields = EsmRecordParser.ParseSubrecords(data, bigEndian);
        var issues = FramingIssues(data, fields, bigEndian);
        var entries = fields.Where(field => field.Signature == "DNAM").ToArray();
        uint? left = null;
        var count = 0;
        if (entries.Length != 1 || entries[0].Data.Length % 8 != 0)
            issues.Add("DOBJ requires one complete DNAM key/FormID array.");
        else
            for (var offset = 0; offset < entries[0].Data.Length; offset += 8)
                if (BinaryUtils.ReadUInt32(entries[0].Data, offset, bigEndian) == 0x5145484C) // LHEQ
                {
                    count++;
                    left = BinaryUtils.ReadUInt32(entries[0].Data, offset + 4, bigEndian);
                }
        if (count != 1 || left is not > 0)
            issues.Add("DOBJ LHEQ is absent, null or duplicated.");
        return new(left, issues.ToImmutable());
    }

    private static ImmutableArray<string>.Builder FramingIssues(byte[] data,
        IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian)
    {
        var issues = ImmutableArray.CreateBuilder<string>();
        var expected = 0;
        foreach (var field in fields)
        {
            if (field.Offset < expected || field.Offset > data.Length - 6 || field.Signature == "XXXX" ||
                field.Signature.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            { issues.Add("Equipment subrecord framing is incomplete or malformed."); return issues; }
            if (field.Offset != expected)
            {
                if (field.Offset - expected != 10 || expected > data.Length - 10 ||
                    BinaryUtils.ReadUInt32(data, expected, bigEndian) != 0x58585858 ||
                    BinaryUtils.ReadUInt16(data, expected + 4, bigEndian) != 4 ||
                    BinaryUtils.ReadUInt32(data, expected + 6, bigEndian) != field.Data.Length)
                { issues.Add("Equipment extended subrecord framing is incomplete or malformed."); return issues; }
            }
            else if (BinaryUtils.ReadUInt16(data, field.Offset + 4, bigEndian) != field.Data.Length)
            { issues.Add("Equipment subrecord extent is incomplete or malformed."); return issues; }
            if (field.Data.Length > data.Length - field.Offset - 6)
            { issues.Add("Equipment subrecord data is incomplete."); return issues; }
            expected = field.Offset + 6 + field.Data.Length;
        }
        if (expected != data.Length) issues.Add("Equipment subrecord framing has an incomplete tail.");
        return issues;
    }
}
