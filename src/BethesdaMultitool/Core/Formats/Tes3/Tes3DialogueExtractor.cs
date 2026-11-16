using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Builds the typed dialogue models (<see cref="DialogTopicRecord" /> / <see cref="DialogueRecord" />)
///     from Morrowind (TES3) DIAL and INFO records, so the Dialogue tab works for Morrowind.
///     <para>
///         TES3 dialogue is unlike the TES4 family in three ways handled here: (1) there is no GRUP — an
///         INFO belongs to the most recent DIAL in <b>file order</b>, so the caller threads the current
///         topic FormID positionally; (2) the response text is the INFO's <c>NAME</c> subrecord; (3) every
///         reference is a case-insensitive <b>editor-id string</b>, not a FormID — the speaker is
///         <c>ONAM</c> (an NPC_), with <c>FNAM</c> (faction) / <c>RNAM</c> (race) as the generic-dialogue
///         fallback. Those strings are resolved to the synthetic FormIDs the <see cref="Tes3RecordParser" />
///         assigns each record once the whole-file editor-id index is built (see
///         <see cref="ToRecord" />). TES3 plugins are little-endian and uncompressed.
///     </para>
/// </summary>
internal static class Tes3DialogueExtractor
{
    /// <summary>Builds the topic model from a DIAL. The editor id (NAME) <i>is</i> the topic text.</summary>
    public static DialogTopicRecord BuildTopic(uint formId, string? editorId, IReadOnlyList<RawSubrecord> subs)
    {
        byte dialogType = 0;
        foreach (var sub in subs)
        {
            if (sub.Signature == "DATA" && sub.Data.Length >= 1)
            {
                dialogType = sub.Data[0];
            }
        }

        return new DialogTopicRecord
        {
            FormId = formId,
            EditorId = editorId,
            FullName = editorId,
            TopicType = MapTopicType(dialogType),
            Tes3DialogType = dialogType <= (byte)Tes3DialogType.Journal ? (Tes3DialogType)dialogType : null
        };
    }

    /// <summary>
    ///     Maps a TES3 dialog type (0 Topic, 1 Voice, 2 Greeting, 3 Persuasion, 4 Journal) onto the
    ///     model's <see cref="DialogTopicRecord.TopicTypeName" /> byte. Only Topic and Persuasion have a
    ///     model equivalent; Voice/Greeting/Journal are folded onto "Topic" so the FNV-era names never
    ///     render them as the actively-wrong "Conversation"/"Combat"/"Detection". The topic editor id
    ///     (e.g. "Greeting 5", journal quest ids) already conveys the finer kind.
    /// </summary>
    private static byte MapTopicType(byte dialogType)
    {
        return dialogType == 3 ? (byte)3 : (byte)0;
    }

    /// <summary>
    ///     Captures an INFO's stored fields (<see cref="Tes3InfoDetailReader" />: the response, the speaker filters,
    ///     the SCVR conditions and the result text with its commands), linked to the current topic by file order.
    /// </summary>
    public static Tes3InfoDraft BuildInfoDraft(
        uint formId, uint? topicFormId, ushort infoIndex, IReadOnlyList<RawSubrecord> subs)
    {
        var detail = Tes3InfoDetailReader.Read(subs);

        // An empty stored string reads as no value, as the draft's strings always did.
        return new Tes3InfoDraft(formId, NullIfEmpty(detail.Id), topicFormId, infoIndex,
            (byte)(detail.DialogType ?? 0), NullIfEmpty(detail.Response), NullIfEmpty(detail.Speaker),
            NullIfEmpty(detail.Faction), NullIfEmpty(detail.Race), detail);
    }

    /// <summary>
    ///     Finalizes an INFO draft into a <see cref="DialogueRecord" />, resolving the editor-id speaker
    ///     strings to the synthetic FormIDs in <paramref name="idsByType" /> (record type, then editor id; built
    ///     across the whole file). A speaker resolves in NPC_ then CREA, a faction in FACT and a race in RACE: an id
    ///     can also name a topic (198 NPC_ ids are DIAL names in Morrowind.esm), so it never resolves by id alone.
    /// </summary>
    public static DialogueRecord ToRecord(
        Tes3InfoDraft draft, IReadOnlyDictionary<string, Dictionary<string, uint>> idsByType)
    {
        uint? Resolve(string? id, params string[] types)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            foreach (var type in types)
            {
                if (idsByType.TryGetValue(type, out var byId) && byId.TryGetValue(id, out var formId))
                {
                    return formId;
                }
            }

            return null;
        }

        var responses = new List<DialogueResponse>();
        if (!string.IsNullOrEmpty(draft.ResponseText))
        {
            responses.Add(new DialogueResponse { Text = draft.ResponseText });
        }

        return new DialogueRecord
        {
            FormId = draft.FormId,
            EditorId = draft.EditorId,
            TopicFormId = draft.TopicFormId,
            InfoIndex = draft.InfoIndex,
            Responses = responses,
            SpeakerFormId = Resolve(draft.Speaker, "NPC_", "CREA"),
            SpeakerFactionFormId = Resolve(draft.Faction, "FACT"),
            SpeakerRaceFormId = Resolve(draft.Race, "RACE"),
            // A Goodbye command ends the conversation (ours: the command's name; Morrowind.exe not read). The
            // Fallout result-script flag stays false: a Journal line must not read as "scripted end".
            InfoFlags = draft.Detail.HasGoodbye ? DialogueRecord.GoodbyeFlag : (byte)0,
            Tes3 = draft.Detail
        };
    }

    private static string? NullIfEmpty(string? text)
    {
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>An INFO captured during the file-order pass, before editor-id → FormID resolution.</summary>
    public readonly record struct Tes3InfoDraft(
        uint FormId,
        string? EditorId,
        uint? TopicFormId,
        ushort InfoIndex,
        byte DialogType,
        string? ResponseText,
        string? Speaker,
        string? Faction,
        string? Race,
        Tes3InfoDetail Detail);
}
