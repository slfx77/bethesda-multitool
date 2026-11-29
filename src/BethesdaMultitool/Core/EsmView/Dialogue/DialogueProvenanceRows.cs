using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;
using RecoveryStatus = BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers.DialogueTesFileScriptRecoveryStatus;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The labelled rows of "Where this came from in the dump" (DUMP-PROVENANCE-GUI): what <c>dialogue provenance</c>
///     prints for an INFO and for a DIAL, in plain words, a row only where it has a value (Details' L5 rule). Offsets
///     are written as the CLI writes them: "0x" and eight hex digits for a virtual address or a plugin file offset,
///     "0x" and the hex digits for a dump offset; counts in the display culture. What Details already says (EditorID,
///     prompt, quest, topic, links, follow-ups) is left out: each fact once (look 27's L4).
/// </summary>
internal static class DialogueProvenanceRows
{
    /// <summary>
    ///     An INFO's rows: its record bytes and runtime struct in the dump, its TESConversationData pointer, its offset
    ///     in the plugin file, what the result script recovery from the plugin's bytes found (with "the same text as
    ///     its stored result script" when every recovered script is one the INFO already holds), where those bytes are
    ///     mapped, the mapped record header (linked to the other FormID on a FormID mismatch), each recovered script
    ///     that is not the stored text (a code block, or "Compiled only"), and how many plugin file segments the dump
    ///     calibrated.
    /// </summary>
    internal static List<DetailRow> Info(DialogueInfoProvenanceReport report, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(strings);
        var info = report.Dialogue;
        var recovery = report.ResultScriptRecovery;
        var rows = new List<DetailRow>();
        AddOffset(rows, "Dialogue_Provenance_RecordBytes", info.RawRecordOffset, strings);
        AddOffset(rows, "Dialogue_Provenance_RuntimeStruct", info.RuntimeStructOffset, strings);
        if (report.ConversationDataPointer is { } pointer)
        {
            var value = report.ConversationDataOffset is { } offset
                ? strings.Format("Dialogue_Provenance_ConversationDataValue", Hex8(pointer), Hex(offset))
                : strings.Format("Dialogue_Provenance_ConversationDataMissing", Hex8(pointer));
            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_ConversationData"), value));
        }

        if (info.TesFileOffset != 0)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_PluginOffset"), Hex8(info.TesFileOffset)));
        }

        var same = SameAsStored(recovery.Scripts, info.ResultScripts);
        var status = StatusText(recovery.Status, strings);
        rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_ScriptSource"),
            same ? strings.Format("Dialogue_Provenance_ScriptSame", status) : status));
        if (recovery.TargetVirtualAddress is { } mappedAddress)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_MappedAddress"), Hex8(mappedAddress)));
        }

        if (recovery.MappedDumpOffset is { } mappedOffset)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_MappedOffset"), Hex(mappedOffset)));
        }

        if (recovery.Signature is { } signature)
        {
            var recordFormId = recovery.RecordFormId ?? 0;
            uint? link = null;
            if (recovery.Status == RecoveryStatus.FormIdMismatch && recordFormId != 0)
            {
                // The only link: the record the mapped bytes hold instead of this response.
                link = recordFormId;
            }

            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_MappedHeader"),
                strings.Format("Dialogue_Provenance_MappedHeaderValue", Printable(signature), Hex8(recordFormId)),
                link));
        }

        if (!same)
        {
            for (var i = 0; i < recovery.Scripts.Count; i++)
            {
                var label = strings.Format("Dialogue_Provenance_RecoveredScript",
                    (i + 1).ToString(strings.Culture));
                var text = ScriptText(recovery.Scripts[i]);
                rows.Add(string.IsNullOrWhiteSpace(text)
                    ? new DetailRow(label, strings.GetString("Dialogue_Provenance_CompiledOnly"))
                    : new DetailRow(label, text) { Code = CodeRole.Block });
            }
        }

        rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_Segments"),
            report.TesFileSegments.Count.ToString(strings.Culture)));
        return rows;
    }

    /// <summary>
    ///     A DIAL's rows: its record bytes and runtime struct in the dump, the name its runtime string holds (only when
    ///     those bytes were read and decode as text), and that string's pointer, length and place in the dump.
    /// </summary>
    internal static List<DetailRow> Topic(DialogTopicProvenanceReport report, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(strings);
        var topic = report.Topic;
        var rows = new List<DetailRow>();
        AddOffset(rows, "Dialogue_Provenance_RecordBytes", topic.RawRecordOffset, strings);
        AddOffset(rows, "Dialogue_Provenance_RuntimeStruct", topic.RuntimeStructOffset, strings);
        if (report.StringBytes is { Length: > 0 } bytes &&
            EsmStringUtils.ValidateAndDecodeAscii(bytes, bytes.Length) is { } name)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_RuntimeName"), name));
        }

        if (report.StringPointer is { } pointer)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_NamePointer"), Hex8(pointer)));
        }

        if (report.StringLength is { } length)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_NameLength"),
                length.ToString(strings.Culture)));
        }

        if (report.StringOffset is { } offset)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Provenance_NameOffset"), Hex(offset)));
        }

        return rows;
    }

    /// <summary>
    ///     The status line for a record: read from its record bytes and its runtime struct, from one of them, or from
    ///     neither (an offset above zero is one found, as the CLI prints it).
    /// </summary>
    internal static string ReadFrom(long rawOffset, long runtimeOffset, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var key = (rawOffset > 0, runtimeOffset > 0) switch
        {
            (true, true) => "Dialogue_Provenance_From_Both",
            (true, false) => "Dialogue_Provenance_From_Record",
            (false, true) => "Dialogue_Provenance_From_Runtime",
            _ => "Dialogue_Provenance_From_Neither"
        };
        return strings.GetString(key);
    }

    /// <summary>
    ///     What the result script recovery found, in plain words: one sentence per status; a status without words
    ///     throws, so a new status cannot be shown as its enum name.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="status" /> has no words here.</exception>
    internal static string StatusText(RecoveryStatus status, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(status switch
        {
            RecoveryStatus.NoTesFileOffset => "Dialogue_Provenance_Status_NoTesFileOffset",
            RecoveryStatus.UncalibratedBase => "Dialogue_Provenance_Status_UncalibratedBase",
            RecoveryStatus.MappedPageMissing => "Dialogue_Provenance_Status_MappedPageMissing",
            RecoveryStatus.HeaderReadFailed => "Dialogue_Provenance_Status_HeaderReadFailed",
            RecoveryStatus.PayloadReadFailed => "Dialogue_Provenance_Status_PayloadReadFailed",
            RecoveryStatus.RecordTooLarge => "Dialogue_Provenance_Status_RecordTooLarge",
            RecoveryStatus.SignatureMismatch => "Dialogue_Provenance_Status_SignatureMismatch",
            RecoveryStatus.FormIdMismatch => "Dialogue_Provenance_Status_FormIdMismatch",
            RecoveryStatus.CompressedRecord => "Dialogue_Provenance_Status_CompressedRecord",
            RecoveryStatus.NoScriptSubrecords => "Dialogue_Provenance_Status_NoScriptSubrecords",
            RecoveryStatus.Recovered => "Dialogue_Provenance_Status_Recovered",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "A recovery status without words.")
        });
    }

    /// <summary>A virtual address, a plugin file offset or a FormID: "0x" and eight uppercase hex digits.</summary>
    internal static string Hex8(long value) => "0x" + value.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>A dump offset: "0x" and its uppercase hex digits.</summary>
    private static string Hex(long value) => "0x" + value.ToString("X", CultureInfo.InvariantCulture);

    private static void AddOffset(List<DetailRow> rows, string labelKey, long offset, IStringCatalog strings)
    {
        if (offset > 0)
        {
            rows.Add(new DetailRow(strings.GetString(labelKey), Hex(offset)));
        }
    }

    /// <summary>A result script's text as Details shows it: its source, else its decompiled text.</summary>
    private static string? ScriptText(DialogueResultScript script) => script.SourceText ?? script.DecompiledText;

    /// <summary>
    ///     True when there is a recovered script and each one's text is a script the INFO already holds (the parse
    ///     fills a dump INFO's result scripts from this same recovery): its text is then said once, in Details.
    /// </summary>
    private static bool SameAsStored(List<DialogueResultScript> recovered, List<DialogueResultScript> stored)
    {
        var storedTexts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var script in stored)
        {
            if (ScriptText(script) is { } text && !string.IsNullOrWhiteSpace(text))
            {
                storedTexts.Add(text);
            }
        }

        return recovered.Count > 0 &&
               recovered.TrueForAll(script => ScriptText(script) is { } text && storedTexts.Contains(text));
    }

    /// <summary>A record signature read from the dump, its control characters shown as '.'.</summary>
    private static string Printable(string signature) =>
        new(signature.Select(static character => char.IsControl(character) ? '.' : character).ToArray());
}
