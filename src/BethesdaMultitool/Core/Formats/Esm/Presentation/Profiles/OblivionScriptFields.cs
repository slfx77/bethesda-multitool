using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;

/// <summary>
///     What `show` and the Records panel read for an Oblivion script (SCPT; RECORDS-POLISH-1). An Oblivion load keeps
///     New Vegas's typed script handler (RecordParser's schema bridge overlays Scripts), and the panel and `show`
///     printed that ScriptRecord with New Vegas's rows: "Is Compiled" from bit 0 of SCHR bytes 18 and 19, where
///     Oblivion stores the high half of its 32-bit Type (0 in all 2,393 SCHR of the Steam Oblivion.esm, so every
///     script read False), "Is Quest Script" and "Is Magic Effect Script" from the low half read as a 16-bit type,
///     and rows Oblivion never stores ("Last Variable ID", the memory-dump provenance rows, "Quest Script Delay").
///     The typed record and its handler are not changed (Fallout 3 and New Vegas keep them): this view reads the
///     record's stored subrecords again, little-endian, as <see cref="OblivionWorldObjectFields" /> does, and names
///     every row as xEdit's Sample/Reference_Code/TES5Edit/Core/wbDefinitionsTES4.pas does (lines 3537 to 3555,
///     wbSCHR lines 1503 to 1523, wbSCROs lines 1661 to 1666), in the panel's capitalization. Nothing here was read
///     from Oblivion.exe:
///     <list type="bullet">
///         <item>
///             SCHR "Basic Script Data", 20 bytes: unused (+0, not shown), RefCount u32 +4, CompiledSize u32 +8,
///             VariableCount u32 +12 and Type u32 +16 (0 Object, 1 Quest, 0x100 Magic Effect; another value its
///             number).
///         </item>
///         <item>
///             SCDA "Compiled Script" as its size, SCTX "Script Source" as a code block (every SCPT of the master
///             stores one), SCHD "Unknown (Script Header?)" as its size when stored (none is).
///         </item>
///         <item>
///             "Local Variables": each SLSD (Index u32 +0, IsLongOrShort u8 +16; 24 bytes in all 7,266 of the master)
///             with the SCVR name after it. "References": each SCRO a link (a stored 0 "(none)"), each SCRV the local
///             variable index it names, in stored order.
///         </item>
///     </list>
///     The Type row carries <see cref="RecordDetailEntry.CodeMeaning" /> and <see cref="RecordDetailEntry.CodeText" />:
///     the panel shows the name and keeps the stored number under Advanced. The app's decompiled text is not stored by
///     the game and is not shown here.
/// </summary>
internal static class OblivionScriptFields
{
    private const string ScriptType = "SCPT";
    internal const int HeaderLength = 20;
    private const int VariableDataLength = 17;

    /// <summary>SCHR Type, the values xEdit names for Oblivion (wbDefinitionsTES4.pas lines 1510 to 1516).</summary>
    internal static readonly IReadOnlyDictionary<long, string> TypeNames = new Dictionary<long, string>
    {
        [0] = "Object",
        [1] = "Quest",
        [0x100] = "Magic Effect"
    };

    /// <summary>
    ///     The `show` lookup: the Oblivion SCPT with the FormID, or else the Editor ID (ignoring case), built from its
    ///     stored subrecords. False for any other game or type, and when the record's subrecords cannot be read: the
    ///     typed script renderer then takes it as before.
    /// </summary>
    internal static bool TryBuildForLookup(
        RecordCollection records,
        FormIdResolver resolver,
        uint? formId,
        string? editorId,
        out RecordDetailModel? model,
        Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? readSubrecords = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(resolver);
        model = records.Game == BethesdaGame.Oblivion && Find(records, formId, editorId) is { } record
            ? Build(record, resolver, readSubrecords)
            : null;
        return model != null;
    }

    /// <summary>
    ///     The Records panel: the view of an Oblivion script the panel lists as its typed record (ScriptRecord),
    ///     through the schema record of the same FormID. False for any other game or record (the Other Records row, a
    ///     schema record, keeps its decoded tree, which is Oblivion's layout already), and when the stored subrecords
    ///     cannot be read.
    /// </summary>
    internal static bool TryBuildForRecord(
        object record,
        RecordCollection? records,
        FormIdResolver resolver,
        out RecordDetailModel? model,
        Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? readSubrecords = null)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(resolver);
        model = record is ScriptRecord script && records is { Game: BethesdaGame.Oblivion } &&
                Find(records, script.FormId, null) is { } generic
            ? Build(generic, resolver, readSubrecords)
            : null;
        return model != null;
    }

    /// <summary>
    ///     The view of one SCPT from its stored subrecords (little-endian). <paramref name="mapFormId" /> maps every
    ///     FormID read from the bytes before it is linked (a rebased clone's mapping); null keeps the stored ids.
    /// </summary>
    internal static RecordDetailModel Build(uint formId, string? editorId, IReadOnlyList<RawSubrecord> subrecords,
        FormIdResolver resolver, Func<uint, uint>? mapFormId = null)
    {
        ArgumentNullException.ThrowIfNull(subrecords);
        ArgumentNullException.ThrowIfNull(resolver);
        Func<uint, uint> map = mapFormId ?? StoredId;
        var header = First(subrecords, "SCHR");
        var source = First(subrecords, "SCTX");
        var sourceEntry = source is null
            ? RecordDetailHelpers.Scalar("Script Source", "(none)")
            : new RecordDetailEntry
            {
                Kind = RecordDetailEntryKind.CodeBlock,
                Label = "Script Source",
                Value = EsmStringUtils.ReadNullTermString(source)
            };

        return RecordDetailHelpers.Model(ScriptType, formId, editorId, null,
        [
            RecordDetailHelpers.Section("Identity",
            [
                RecordDetailHelpers.Scalar("Form ID", $"0x{formId:X8}"),
                RecordDetailHelpers.Scalar("Editor ID", editorId ?? "(none)")
            ]),
            RecordDetailHelpers.Section("Basic Script Data", HeaderEntries(header)),
            RecordDetailHelpers.Section("Script",
            [
                sourceEntry,
                RecordDetailHelpers.Scalar("Compiled Script", SizeText(First(subrecords, "SCDA"))),
                RecordDetailHelpers.Scalar("Unknown (Script Header?)", SizeText(First(subrecords, "SCHD")))
            ]),
            RecordDetailHelpers.ListSection("Local Variables", Variables(subrecords)),
            RecordDetailHelpers.ListSection("References", References(subrecords, resolver, map))
        ]);
    }

    // The Oblivion SCPT with the FormID or Editor ID (the caller checked the game).
    private static GenericEsmRecord? Find(RecordCollection records, uint? formId, string? editorId)
    {
        return records.GenericRecords.Find(record =>
            record.Tes3 is null && string.Equals(record.RecordType, ScriptType, StringComparison.Ordinal) &&
            ((formId.HasValue && record.FormId == formId.Value) ||
             (!string.IsNullOrEmpty(editorId) &&
              string.Equals(record.EditorId, editorId, StringComparison.OrdinalIgnoreCase))));
    }

    // The record's own stored bytes, else a rebased clone's origin with its mapping, as OblivionWorldObjectFields
    // reads them. Null when neither can be read, or for a big-endian record (this view reads little-endian).
    private static RecordDetailModel? Build(
        GenericEsmRecord record, FormIdResolver resolver, Func<GenericEsmRecord, IReadOnlyList<RawSubrecord>?>? read)
    {
        if (record.IsBigEndian)
        {
            return null;
        }

        if ((read is null ? record.ReadSubrecords() : read(record)) is { } own)
        {
            return Build(record.FormId, record.EditorId, own, resolver);
        }

        return record.RebasedOrigin is { } origin && origin.ReadSubrecords() is { } stored
            ? Build(record.FormId, record.EditorId, stored, resolver, origin.MapFormId)
            : null;
    }

    private static uint StoredId(uint formId) => formId;

    // SCHR: Type, Variable Count, Ref Count, Compiled Size; another size its byte count, absent no rows.
    internal static List<RecordDetailEntry> HeaderEntries(byte[]? header)
    {
        if (header is null)
        {
            return [];
        }

        if (header.Length != HeaderLength)
        {
            return [RecordDetailHelpers.Scalar("Basic Script Data", SizeText(header))];
        }

        var type = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(16));
        var code = type.ToString(CultureInfo.InvariantCulture);
        var typeEntry = TypeNames.TryGetValue(type, out var name)
            ? RecordDetailHelpers.Scalar("Type", name) with { CodeMeaning = name, CodeText = code }
            : RecordDetailHelpers.Scalar("Type", code);
        return
        [
            typeEntry,
            RecordDetailHelpers.Scalar("Variable Count", U32Text(header, 12)),
            RecordDetailHelpers.Scalar("Ref Count", U32Text(header, 4)),
            RecordDetailHelpers.Scalar("Compiled Size", U32Text(header, 8))
        ];
    }

    // Each SLSD with the SCVR that follows it: the name, then "Index n, Is Long Or Short: Yes|No".
    private static List<RecordDetailListItem> Variables(IReadOnlyList<RawSubrecord> subrecords)
    {
        var items = new List<RecordDetailListItem>();
        for (var i = 0; i < subrecords.Count; i++)
        {
            if (subrecords[i].Signature != "SLSD")
            {
                continue;
            }

            var data = subrecords[i].Data;
            var name = i + 1 < subrecords.Count && subrecords[i + 1].Signature == "SCVR"
                ? EsmStringUtils.ReadNullTermString(subrecords[i + 1].Data)
                : "";
            var value = data.Length >= VariableDataLength
                ? "Index " + U32Text(data, 0) + ", Is Long Or Short: " + RecordDetailHelpers.BoolText(data[16] != 0)
                : SizeText(data) ?? "";
            items.Add(new RecordDetailListItem { Label = name.Length == 0 ? "(no name)" : name, Value = value });
        }

        return items;
    }

    // SCRO and SCRV in stored order: a SCRO a link (0 "(none)"), a SCRV the local variable index it names.
    private static List<RecordDetailListItem> References(
        IReadOnlyList<RawSubrecord> subrecords, FormIdResolver resolver, Func<uint, uint> map)
    {
        var items = new List<RecordDetailListItem>();
        foreach (var subrecord in subrecords)
        {
            if (subrecord.Signature is not ("SCRO" or "SCRV"))
            {
                continue;
            }

            if (subrecord.Data.Length != 4)
            {
                items.Add(new RecordDetailListItem { Label = subrecord.Signature, Value = SizeText(subrecord.Data)! });
                continue;
            }

            var value = BinaryPrimitives.ReadUInt32LittleEndian(subrecord.Data);
            if (subrecord.Signature == "SCRV")
            {
                items.Add(new RecordDetailListItem
                {
                    Label = "Local Variable",
                    Value = value.ToString(CultureInfo.InvariantCulture)
                });
            }
            else if (value == 0)
            {
                items.Add(new RecordDetailListItem { Label = "0x00000000", Value = "(none)" });
            }
            else
            {
                items.Add(RecordDetailHelpers.ListLinkItem(map(value), resolver));
            }
        }

        return items;
    }

    private static string? U32Text(byte[] data, int offset)
    {
        return data.Length >= offset + 4
            ? BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset)).ToString(CultureInfo.InvariantCulture)
            : null;
    }

    private static string? SizeText(byte[]? data)
    {
        return data is null ? null : data.Length.ToString(CultureInfo.InvariantCulture) + " bytes";
    }

    private static byte[]? First(IReadOnlyList<RawSubrecord> subrecords, string signature)
    {
        foreach (var subrecord in subrecords)
        {
            if (subrecord.Signature == signature)
            {
                return subrecord.Data;
            }
        }

        return null;
    }
}
