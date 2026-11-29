using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Minidump;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     One memory dump's "Where this came from in the dump" (DUMP-PROVENANCE-GUI), made once per dump from what the
///     session keeps (its bytes, its regions, its own records and names): no rescan and no parser context. It looks a
///     FormID up in the DUMP'S OWN records only, the first record per FormID as <c>dialogue provenance</c> takes it,
///     since offsets mean something only for this dump's records. Made off the UI thread; it reads no dump bytes until
///     <see cref="Inspect" />.
/// </summary>
internal sealed class DumpDialogueProvenanceSource
{
    private readonly Dictionary<uint, DialogueRecord> _dialogues;
    private readonly Dictionary<uint, DialogTopicRecord> _topics;
    private readonly DialogueProvenanceInspector _inspector;

    private DumpDialogueProvenanceSource(Dictionary<uint, DialogueRecord> dialogues,
        Dictionary<uint, DialogTopicRecord> topics, DialogueProvenanceInspector inspector)
    {
        _dialogues = dialogues;
        _topics = topics;
        _inspector = inspector;
    }

    /// <summary>
    ///     The source of a memory dump, or null for anything else: a source that is not a dump, no mapped bytes, an
    ///     empty file, regions that are not valid, or no records. Calibrates the dump's plugin file segments from its
    ///     records (DialogueProvenanceInspector).
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="token" /> was cancelled.</exception>
    internal static DumpDialogueProvenanceSource? TryCreate(AnalysisFileType fileType, IMemoryAccessor? accessor,
        long fileSize, MinidumpInfo? minidump, RecordCollection? records, Func<uint, string?> resolveFormName,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(resolveFormName);
        if (fileType != AnalysisFileType.Minidump || accessor is null || fileSize <= 0 ||
            minidump is not { IsValid: true } || records is null)
        {
            return null;
        }

        token.ThrowIfCancellationRequested();
        var dialogues = new Dictionary<uint, DialogueRecord>(records.Dialogues.Count);
        foreach (var info in records.Dialogues)
        {
            dialogues.TryAdd(info.FormId, info);
        }

        var topics = new Dictionary<uint, DialogTopicRecord>(records.DialogTopics.Count);
        foreach (var topic in records.DialogTopics)
        {
            topics.TryAdd(topic.FormId, topic);
        }

        token.ThrowIfCancellationRequested();
        var view = new DumpMemoryView(accessor, fileSize, minidump, resolveFormName);
        return new DumpDialogueProvenanceSource(dialogues, topics,
            new DialogueProvenanceInspector(view, records.Dialogues));
    }

    /// <summary>
    ///     The plan for a response and its topic (either may be null or 0: not asked): "This response (INFO ...)" with
    ///     the INFO's rows, then "Its topic (DIAL ...)" with the DIAL's; a FormID the dump's records do not hold gives
    ///     its section with the note "Not among the records read from this dump". The status line says what the first
    ///     record asked for was read from. The token is checked before each part.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="token" /> was cancelled.</exception>
    internal DialogueProvenancePlan Inspect(uint? infoFormId, uint? topicFormId, IStringCatalog strings,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var notRead = strings.GetString("Dialogue_Provenance_NotRead");
        var sections = new List<DialogueProvenanceSection>();
        string? readFrom = null;
        if (infoFormId is > 0)
        {
            token.ThrowIfCancellationRequested();
            var id = infoFormId.Value;
            var title = strings.Format("Dialogue_Provenance_Response", DialogueProvenanceRows.Hex8(id));
            if (_dialogues.TryGetValue(id, out var info))
            {
                sections.Add(new DialogueProvenanceSection(title,
                    DialogueProvenanceRows.Info(_inspector.InspectInfo(info), strings)));
                readFrom = DialogueProvenanceRows.ReadFrom(info.RawRecordOffset, info.RuntimeStructOffset, strings);
            }
            else
            {
                sections.Add(new DialogueProvenanceSection(title, [], notRead));
                readFrom = notRead;
            }
        }

        if (topicFormId is > 0)
        {
            token.ThrowIfCancellationRequested();
            var id = topicFormId.Value;
            var title = strings.Format("Dialogue_Provenance_Topic", DialogueProvenanceRows.Hex8(id));
            if (_topics.TryGetValue(id, out var topic))
            {
                sections.Add(new DialogueProvenanceSection(title,
                    DialogueProvenanceRows.Topic(_inspector.InspectTopic(topic), strings)));
                readFrom ??= DialogueProvenanceRows.ReadFrom(topic.RawRecordOffset, topic.RuntimeStructOffset,
                    strings);
            }
            else
            {
                sections.Add(new DialogueProvenanceSection(title, [], notRead));
                readFrom ??= notRead;
            }
        }

        token.ThrowIfCancellationRequested();
        return new DialogueProvenancePlan(readFrom ?? notRead, sections);
    }
}
