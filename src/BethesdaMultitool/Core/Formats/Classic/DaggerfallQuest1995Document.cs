using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Inspection;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>The demo's program and paired messages on the same structured page used for retail quests.</summary>
internal static class DaggerfallQuest1995Document
{
    internal static StructuredDocument Build(DaggerfallQuestFile quest, DaggerfallQbn1995Program program,
        InspectionDomain domain, IReadOnlyList<DocumentReference> links, IReadOnlyList<DocumentReference> incoming,
        DocumentText? listing, DocumentText? note)
    {
        var facts = new List<DocumentProperty>();
        var summary = quest.Text?.Records.SelectMany(record => record.Subrecords)
            .FirstOrDefault(variant => variant.Length > 0);
        if (summary is not null)
            facts.Add(new DocumentProperty(Text("FactSummary"), DocumentText.Raw(ClassicRecordNaming.Summarize(summary))));
        facts.Add(new DocumentProperty(Text("FactRecords"), Text("Demo1995RecordCounts", program.Items.Count,
            program.Npcs.Count, program.Places.Count, program.Topics.Count, program.Clocks.Count, program.Foes.Count,
            program.States.Count, program.Actions.Count)));
        facts.Add(new DocumentProperty(Text("FactOperandCounts"), Text("Demo1995StoredCounts")));
        facts.Add(new DocumentProperty(Text("FactDiagnostics"), Text("Number", quest.Diagnostics.Count)));
        var text = quest.Text is { } qrc
            ? Text("CaptionText", quest.Name, qrc.Records.Count)
            : Text("CaptionNoText", quest.Name);

        return new StructuredDocument(domain, DocumentText.Raw(quest.Name), caption: Text("Demo1995Caption", text),
            facts: facts, links: links, incoming: incoming, text: listing, note: note, sections: Sections(quest, program));
    }

    private static IEnumerable<DocumentSection> Sections(DaggerfallQuestFile quest, DaggerfallQbn1995Program program)
    {
        if (quest.Text is null)
            yield break;

        var references = new List<DocumentProperty>();
        foreach (var (messageId, macro) in quest.Macros1995())
        {
            var name = Text("Demo1995MacroInMessage", macro.Token, messageId);
            var kind = macro.Section switch
            {
                0 => "Demo1995ItemKey",
                3 => "Demo1995NpcKey",
                4 => "Demo1995PlaceKey",
                _ => throw new InvalidDataException("Unknown 1995 macro section.")
            };
            var value = program.FindMacroRecord(macro.Section, macro.Key) is { } index
                ? Text(kind, index, macro.Key)
                : Text("Demo1995UnresolvedKey", macro.Section, macro.Key);
            references.Add(new DocumentProperty(name, value));
        }
        if (references.Count > 0)
            yield return new DocumentSection(DocumentText.Resource("ClassicRecord_References"), references);

        // Keep table order and all variants, including the demos' final directory row when it is a real message.
        foreach (var record in quest.Text.Records)
        {
            var lines = record.Subrecords.Count == 1
                ? record.Subrecords.Select(DocumentText.Raw)
                : record.Subrecords.Select((variant, index) => Text("Variant", index + 1, variant));
            yield return new DocumentSection(Text("MessageTitle", record.Id), [], lines);
        }
    }

    private static DocumentText Text(string name, params object?[] arguments) =>
        DocumentText.Resource("DaggerfallQuest_" + name, arguments);
}
