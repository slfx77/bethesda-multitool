using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>The 1995 demo's directory, records and actions, using the handlers and stored counts of that layout.</summary>
internal static class DaggerfallQbn1995Listing
{
    private static readonly string[] SectionNames =
        ["items", "section 1", "section 2", "NPCs", "places", "topics", "clocks", "foes", "actions", "states"];

    internal static string Write(DaggerfallQuestFile quest, DaggerfallQbn1995Program program)
    {
        var output = new StringBuilder();
        void Line(FormattableString line) => output.Append(line.ToString(CultureInfo.InvariantCulture)).Append('\n');

        Line($"QBN {quest.Name} (1995 demo), {program.Bytes.Length} bytes");
        Line($"Header {program.Header.Length} bytes, runtime id {program.RuntimeQuestId}, name field {Convert.ToHexString(program.RuntimeName.Span)}");
        output.Append("Operand counts stored in each action; five physical slots.\n");
        if (quest.Text is { } text)
            Line($"Text {quest.Name}.QRC ({text.Records.Count} messages)");
        else
            Line($"Missing text file {quest.Name}.QRC");

        for (var section = 0; section < program.Counts.Count; section++)
            Line($"  [{section}] {SectionNames[section]}: {program.Counts[section]} at {program.Offsets[section]}, {DaggerfallQbn1995Program.RecordSize(section)} bytes each");

        if (!program.TrailingBytes.IsEmpty)
            Line($"Trailing bytes outside counted sections: {program.TrailingBytes.Length}");
        foreach (var item in program.Items)
        {
            var value = item.IsGold
                ? FormattableString.Invariant($"gold {item.SubgroupOrGoldLow}..{item.GroupOrGoldHigh}")
                : FormattableString.Invariant($"group {item.GroupOrGoldHigh}, subgroup {item.SubgroupOrGoldLow}");
            Line($"Item {item.Index}: stored index {item.StoredIndex}, key {item.Key}, flags 0x{item.Flags:X4}, {value}, runtime object 0x{item.RuntimeObject:X8}");
        }
        WriteRaw(1, program.Section1);
        WriteRaw(2, program.Section2);
        foreach (var npc in program.Npcs)
            Line($"NPC {npc.Index}: stored index {npc.StoredIndex}, key {npc.Key}, flags 0x{npc.Flags:X4}, scope byte {npc.ScopeByte}, words +4/+6 {npc.Word4}/{npc.Word6}, runtime object 0x{npc.RuntimeObject:X8}");
        foreach (var place in program.Places)
            Line($"Place {place.Index}: stored index {place.StoredIndex}, key {place.Key}, scope {place.Scope}, +2 {place.Word2}, +6 {place.Word6}, +0xA {place.WordA}, +0xC {place.WordC}, +0xE {place.WordE}, runtime location 0x{place.RuntimeLocation:X8}");
        foreach (var topic in program.Topics)
        {
            var title = topic.QrcTitleId is { } id ? Message(quest.Text, id) :
                FormattableString.Invariant($"name from section {topic.NamedSection} index {topic.NamedIndex}");
            Line($"Topic {topic.Index}: stored index {topic.StoredIndex}, key {topic.Key}, flags 0x{topic.Flags:X4}, title field {topic.TitleId}, title {title}");
        }
        var states = program.States.ToLookup(state => state.Key);
        foreach (var clock in program.Clocks)
        {
            Line($"Clock {clock.Index}: stored index {clock.StoredIndex}, key {clock.Key}, flags 0x{clock.Flags:X4}, kind {clock.Kind}, minutes {clock.Minutes1}/{clock.Minutes2}, runtime start/duration {clock.RuntimeStart}/{clock.RuntimeDuration}, kind-2 argument {clock.Kind2Argument}");
            if (states[clock.Key].FirstOrDefault() is { } state)
                Line($"  Expiry updates state {state.Index}");
        }
        foreach (var foe in program.Foes)
            Line($"Foe {foe.Index}: flags 0x{foe.Flags:X4}, section-2 index {foe.Section2Index}, count {foe.Count}, raw {Convert.ToHexString(foe.Raw.Span)}");
        foreach (var state in program.States)
            Line($"State {state.Index}: stored index {state.StoredIndex}, key {state.Key}, value 0x{state.Value:X4}");

        output.Append("Actions in file order\n");
        for (var index = 0; index < program.Actions.Count; index++)
        {
            var action = program.Actions[index];
            Line($"#{index} op {action.Opcode} {action.Name}, flags 0x{action.Flags:X4}, stored operand count {action.StoredOperandCount}");
            if (action.IsAnswerShapedDayWindow)
                output.Append("  Answer-shaped operands; the day-window handler does not use the stored answer block.\n");
            foreach (var operand in action.Operands)
            {
                if (operand.IsPastCount)
                {
                    Line($"  Slot {operand.Slot}: residue (past stored count)");
                    continue;
                }

                Line($"  Slot {operand.Slot}: {operand.Role}, stored section {operand.StoredSection}, value {operand.StoredValue}, flags 0x{operand.Flags:X4}");
                if (operand.ReferenceSection is { } section && operand.ReferenceIndex is { } targetIndex)
                {
                    var status = targetIndex >= 0 && targetIndex < program.Counts[section] ? "record" : "out-of-range index";
                    Line($"    Handler section {section} ({SectionNames[section]}), {status} {targetIndex}");
                }
            }

            foreach (var message in action.LiveMessages)
            {
                var target = message.IsEngineText ? FormattableString.Invariant($"engine text {message.Id}") :
                    Message(quest.Text, message.Id);
                Line($"  {message.Source}: {target} (entry {DaggerfallQbn1995Message.Entry}, style {message.Style}, flags 0x{message.Flags:X4})");
            }
        }

        var references = ReferenceLines(quest, program);
        if (references.Count > 0)
        {
            output.Append("References (M = QRC message id)\n");
            foreach (var line in references)
                output.Append("  ").Append(line).Append('\n');
        }
        return output.ToString();

        void WriteRaw(int section, IReadOnlyList<ReadOnlyMemory<byte>> records)
        {
            for (var index = 0; index < records.Count; index++)
                Line($"Section {section} record {index}: raw {Convert.ToHexString(records[index].Span)}");
        }
    }

    /// <summary>One line per macro occurrence, in QRC table order. The M prefix is its message id.</summary>
    internal static IReadOnlyList<string> ReferenceLines(DaggerfallQuestFile quest, DaggerfallQbn1995Program program)
    {
        var lines = new List<string>();
        foreach (var (message, macro) in quest.Macros1995())
        {
            // DQST's existing reference list recognizes a location, a lower-case kind and the value.
            var kind = macro.Section switch { 0 => "item", 3 => "person", 4 => "place", _ => throw new InvalidDataException() };
            var target = program.FindMacroRecord(macro.Section, macro.Key) is { } index
                ? FormattableString.Invariant($"section {macro.Section} record {index}")
                : "unresolved";
            lines.Add(FormattableString.Invariant($"M{message} {kind} {macro.Token} (key {macro.Key}) = {target}"));
        }
        return lines;
    }

    private static string Message(DaggerfallTextFile? text, int id)
    {
        var label = FormattableString.Invariant($"QRC {id}");
        if (text?.FindById(id) is not { } record)
            return label + " (missing)";
        // Avoid making a full copy of a long message for each action that uses it.
        var excerpt = record.Text.Length <= 96 ? record.Text : record.Text[..93] + "...";
        return label + " \"" + excerpt.ReplaceLineEndings(" ") + "\"";
    }
}
