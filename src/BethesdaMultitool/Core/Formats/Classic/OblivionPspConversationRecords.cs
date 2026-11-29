using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     One Oblivion PSP conversation record (<c>OPCV</c>) per distinct conversation of a pack (docs/formats/reference/oblivion-psp.md,
///     the conversation and quest records). The resources are little-endian; every value shown is as stored.
/// </summary>
/// <remarks>
///     Up front: <c>Variants</c> (only for a name stored with several contents), <c>Opens</c> (the State a talk opens in),
///     <c>Lines</c> (every State's lines and choices in stored order) and <c>HowToRead</c>; then <c>Rules</c> (each rule a
///     sentence cites, quoted once with its mark) and <c>Basis</c>; then the details. <c>NotReached</c>, in the details,
///     lists the States that no stored line target, choice target or next reaches from the State a talk opens in, for a
///     build and layout whose program was read (<see cref="OblivionPspConversationGraph" />). A sentence about what the
///     game does is printed only for the build label and layout family its rule was read for
///     (<see cref="OblivionPspTalkReading" />).
///     Every loop runs over the model's lists, which the reader bounded.
/// </remarks>
internal static class OblivionPspConversationRecords
{
    /// <summary>The declared field order of a conversation record (a field the data does not need is absent, never renamed).</summary>
    public static IReadOnlyList<string> FieldOrder { get; } =
    [
        "Variants", "Opens", "Lines", "HowToRead", "Rules", "Basis", "Name", "Places", "Family", "Counts",
        "StatesDetail", "NotReached", "Texts", "Actions", "Tags", "Status", "UnknownFields", "ValueFindings",
        "ContentNotes", "NameHash", "Resource", "EditorIdNote"
    ];

    private const string Words =
        "State, Line, target and next are BMT's words for stored numbers; choice is the data's own word.";

    private const string ListingWords =
        "Lines lists each State's lines and then its choices in stored order; a line target or next of 255 is not printed there, and StatesDetail lists every stored value.";

    /// <summary>Builds the record of one entry (see the type remarks).</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="index">The record index (24 bits).</param>
    /// <param name="editorId">The record's EditorID.</param>
    /// <param name="editorIdNote">Why the EditorID is not the name, or null.</param>
    /// <param name="context">The pack's context.</param>
    /// <returns>The record.</returns>
    public static GenericEsmRecord Build(OblivionPspConversationEntry entry, uint index, string editorId,
        string? editorIdNote, OblivionPspTalkContext context)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(context);
        var conversation = entry.Conversation;
        var resource = entry.Resource;
        var reading = OblivionPspTalkReading.ForConversations(context.BuildLabel, resource.Family);
        var rules = new OblivionPspTalkRuleSet(reading);
        var basis = new List<string>();
        var front = new OblivionPspTalkFieldList(context.Budget);

        if (entry.VariantCount > 1)
        {
            front.Text("Variants", VariantsSentence(entry, context));
            basis.Add("Variants: two places are one conversation when the name and every stored byte but the stored addresses are equal; the contents of a name are numbered in the order the pack stores them.");
        }

        front.Text("Opens", Opens(conversation, reading));
        basis.Add(OpensBasis(conversation, reading, rules));
        var namesNoState = false;
        front.Lines("Lines", LinesField(entry, reading, context, ref namesNoState));
        basis.Add(LinesBasis(conversation, reading, rules, namesNoState));

        var details = new OblivionPspTalkFieldList(context.Budget);
        details.Text("Name", OblivionPspStringDatabase.Escape(conversation.Name) +
                             (conversation.NameTerminated ? string.Empty : " (no 0x00 in its 32 bytes)"));
        details.Lines("Places", [.. entry.Places.Select(static place => place.Label)]);
        details.Text("Family", resource.Family.ToString());
        details.Text("Counts", Counts(conversation, resource.Family));
        details.Lines("StatesDetail", StatesDetail(conversation, resource.Family));
        details.Text("NotReached", NotReached(entry, reading, rules));
        details.Lines("Texts", Texts(conversation, resource.Family, reading, rules, context));
        details.Lines("Actions", Actions(entry, reading, rules, context));
        details.Lines("Tags", Tags(conversation, reading, rules));
        details.Text("Status", Status(conversation, reading, rules));
        details.Lines("UnknownFields", UnknownFields(conversation));
        var (valueFindings, contentNotes) = Findings(resource, conversation);
        details.Lines("ValueFindings", valueFindings);
        details.Lines("ContentNotes", contentNotes);
        details.Text("NameHash", NameHash(conversation, reading, rules));
        details.Text("Resource", OblivionPspTalkRecords.ResourceText(entry.FirstPlace, resource.Container,
            context.PayloadOf(resource)));
        details.Text("EditorIdNote", editorIdNote);

        var fields = OblivionPspTalkRecords.Assemble(front, HowToRead(reading, resource.Family), rules, basis, details,
            context.Budget, out var over);
        context.NoteOverBudget(entry.FirstPlace.MemberIndex, editorId, over);
        return new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(OblivionPspRecordSource.ConversationDomain, index),
            RecordType = OblivionPspRecordSource.ConversationRecordType,
            EditorId = editorId,
            FullName = FullName(conversation, context.Talk.Texts),
            Fields = fields
        };
    }

    /// <summary>Whether a block offset lies inside one of the conversation's records (by the family's record lengths).</summary>
    /// <param name="resource">The conversation's resource.</param>
    /// <param name="conversation">The conversation.</param>
    /// <param name="blockOffset">The block offset of a finding.</param>
    /// <returns>True when it does.</returns>
    internal static bool InRecords(OblivionPspConversationResource resource, OblivionPspConversation conversation,
        int blockOffset)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(conversation);
        var layout = OblivionPspConversationLayout.For(resource.Family);
        if (Inside(blockOffset, conversation.BlockOffset, layout.ConversationLength))
        {
            return true;
        }

        foreach (var state in conversation.States)
        {
            if (Inside(blockOffset, state.BlockOffset, layout.StateLength))
            {
                return true;
            }

            foreach (var block in state.Blocks)
            {
                if (Inside(blockOffset, block.BlockOffset, layout.BlockLength))
                {
                    return true;
                }
            }

            foreach (var line in state.Lines)
            {
                if (Inside(blockOffset, line.BlockOffset, layout.LineLength) ||
                    ActionsHold(line.Actions, blockOffset, layout.ActionLength))
                {
                    return true;
                }
            }

            foreach (var group in state.Groups)
            {
                if (Inside(blockOffset, group.BlockOffset, layout.GroupLength))
                {
                    return true;
                }

                foreach (var choice in group.Choices)
                {
                    if (Inside(blockOffset, choice.BlockOffset, layout.ChoiceLength) ||
                        ActionsHold(choice.Actions, blockOffset, layout.ActionLength))
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static bool ActionsHold(IReadOnlyList<OblivionPspConversationAction> actions, int blockOffset, int length)
    {
        foreach (var action in actions)
        {
            if (!action.Inline && Inside(blockOffset, action.BlockOffset, length))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Inside(int offset, int start, int length)
    {
        return length > 0 && offset >= start && offset < start + length;
    }

    // ----- up front -----

    private static string VariantsSentence(OblivionPspConversationEntry entry, OblivionPspTalkContext context)
    {
        var variants = context.Talk.Conversations.VariantsOf(entry.Name);
        var numbers = new List<string>();
        var editorIds = new List<string>();
        foreach (var variant in variants)
        {
            if (!ReferenceEquals(variant, entry))
            {
                numbers.Add(variant.Variant.ToString(CultureInfo.InvariantCulture));
                editorIds.Add(context.EditorIdOf(variant));
            }
        }

        return OblivionPspTalkRecords.VariantsSentence("conversations", entry.Name, entry.VariantCount,
            entry.Variant, entry.Places, numbers, editorIds);
    }

    private static string Opens(OblivionPspConversation conversation, OblivionPspTalkReading reading)
    {
        var start = conversation.StoredStart;
        var read = reading.Reads(OblivionPspTalkRule.Rule2);
        var culture = CultureInfo.InvariantCulture;
        if (start == OblivionPspConversation.NoState)
        {
            return read
                ? "None: the stored number is 255, so no talk opens."
                : string.Create(culture, $"255 ({reading.NotRead}).");
        }

        var holders = conversation.StateIndexesWithNumber(start).Count;
        if (holders == 0)
        {
            return read
                ? string.Create(culture, $"None: no State is numbered {start}, so no talk opens.")
                : string.Create(culture, $"State {start}, which no State holds ({reading.NotRead}).");
        }

        if (holders == 1)
        {
            return read
                ? string.Create(culture, $"State {start}.")
                : string.Create(culture, $"State {start} ({reading.NotRead}).");
        }

        return read
            ? string.Create(culture, $"State {start}, the first of {holders} States numbered {start}.")
            : string.Create(culture, $"State {start} ({holders} States hold this number; {reading.NotRead}).");
    }

    private static string OpensBasis(OblivionPspConversation conversation, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules)
    {
        var start = conversation.StoredStart;
        var culture = CultureInfo.InvariantCulture;
        if (!reading.Reads(OblivionPspTalkRule.Rule2))
        {
            return string.Create(culture, $"Opens: the stored number {start} at Conversation +0x28; {reading.NotRead}.");
        }

        if (conversation.FirstStateIndexWithNumber(start) >= 0)
        {
            return string.Create(culture,
                $"Opens: the stored number {start} names State {start}, the first State in stored order with that number, and a talk opens there ({rules.Cite(OblivionPspTalkRule.Rule2)}).");
        }

        var text = string.Create(culture,
            $"Opens: the stored number {start} names no State, so no talk opens ({rules.Cite(OblivionPspTalkRule.Rule2)}).");
        if (!reading.Reads(OblivionPspTalkRule.Rule12))
        {
            return text;
        }

        return reading.Program == OblivionPspTalkProgram.November21
            ? text + " Nothing outside a talk sets it in this build (" + rules.Cite(OblivionPspTalkRule.Rule12) + ")."
            : text + " A message from outside can make another State current (" +
              rules.Cite(OblivionPspTalkRule.Rule12) + ").";
    }

    private static List<string> LinesField(OblivionPspConversationEntry entry, OblivionPspTalkReading reading,
        OblivionPspTalkContext context, ref bool namesNoState)
    {
        var conversation = entry.Conversation;
        var family = entry.Resource.Family;
        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        if (conversation.States.Count == 0)
        {
            lines.Add("No State.");
            return lines;
        }

        var offeredRead = reading.Program == OblivionPspTalkProgram.April27 &&
                          reading.Reads(OblivionPspTalkRule.Rule9);
        for (var index = 0; index < conversation.States.Count; index++)
        {
            var state = conversation.States[index];
            var header = string.Create(culture, $"State {state.Number}");
            if (state.Next != OblivionPspConversation.NoState)
            {
                header += conversation.FirstStateIndexWithNumber(state.Next) >= 0
                    ? string.Create(culture, $", next {state.Next}")
                    : string.Create(culture, $", next {state.Next} (no State holds this number)");
            }

            var earlier = 0;
            for (var before = 0; before < index; before++)
            {
                if (conversation.States[before].Number == state.Number)
                {
                    earlier++;
                }
            }

            if (earlier > 0)
            {
                header += " (" + Ordinal(earlier + 1, state.Number) +
                          (reading.Reads(OblivionPspTalkRule.Rule2) ? "; never taken by number)" : ")");
            }

            lines.Add(header);
            if (state.Blocks.Count > 0)
            {
                for (var block = 0; block < state.Blocks.Count; block++)
                {
                    if (block > 0)
                    {
                        lines.Add(string.Create(culture, $"  (Block {block + 1})"));
                    }

                    var first = state.Blocks[block].FirstLine;
                    var end = Math.Min(state.Lines.Count, first + state.Blocks[block].LineCount);
                    for (var line = Math.Max(0, first); line < end; line++)
                    {
                        AddLine(lines, conversation, state.Lines[line], family, context, ref namesNoState);
                    }
                }
            }
            else
            {
                foreach (var line in state.Lines)
                {
                    AddLine(lines, conversation, line, family, context, ref namesNoState);
                }
            }

            for (var group = 0; group < state.Groups.Count; group++)
            {
                if (group > 0)
                {
                    lines.Add(string.Create(culture, $"  (choice group {group + 1})"));
                }

                foreach (var choice in state.Groups[group].Choices)
                {
                    var text = "  choice " + OblivionPspTalkWords.Shown(context.Talk.Texts.Find(choice.Key)) +
                               string.Create(culture, $" target {choice.Target}");
                    if (choice.Target != OblivionPspConversation.NoState)
                    {
                        text += ChoiceTargetNote(conversation, choice.Target, family, reading, ref namesNoState);
                    }

                    if (offeredRead && choice.Status == 0)
                    {
                        text += ", not offered at first";
                    }

                    lines.Add(text);
                    AddActionLines(lines, choice.Actions);
                }
            }
        }

        return lines;
    }

    private static void AddLine(List<string> lines, OblivionPspConversation conversation,
        OblivionPspConversationLine line, OblivionPspConversationFamily family, OblivionPspTalkContext context,
        ref bool namesNoState)
    {
        var text = "  " + OblivionPspTalkWords.Shown(context.Talk.Texts.Find(line.Key));
        if (line.Target is byte target && target != OblivionPspConversation.NoState &&
            family != OblivionPspConversationFamily.H28)
        {
            text += string.Create(CultureInfo.InvariantCulture, $" target {target}");
            if (conversation.FirstStateIndexWithNumber(target) < 0)
            {
                text += " (no State holds this number)";
                namesNoState = true;
            }
        }

        lines.Add(text);
        AddActionLines(lines, line.Actions);
    }

    private static void AddActionLines(List<string> lines, IReadOnlyList<OblivionPspConversationAction> actions)
    {
        foreach (var action in actions)
        {
            lines.Add("    action " + OblivionPspTalkWords.Quote(action.Text));
        }
    }

    private static string ChoiceTargetNote(OblivionPspConversation conversation, byte target,
        OblivionPspConversationFamily family, OblivionPspTalkReading reading, ref bool namesNoState)
    {
        if (family != OblivionPspConversationFamily.H28)
        {
            if (conversation.FirstStateIndexWithNumber(target) >= 0)
            {
                return string.Empty;
            }

            namesNoState = true;
            return " (no State holds this number)";
        }

        if (target >= conversation.States.Count)
        {
            return " (no State at this index)";
        }

        var number = conversation.States[target].Number;
        return reading.Reads(OblivionPspTalkRule.Rule5) && number != target
            ? string.Create(CultureInfo.InvariantCulture, $" (the State at index {target}, numbered {number})")
            : string.Empty;
    }

    private static string Ordinal(int position, byte number)
    {
        var culture = CultureInfo.InvariantCulture;
        return position switch
        {
            2 => string.Create(culture, $"second State numbered {number}"),
            3 => string.Create(culture, $"third State numbered {number}"),
            _ => string.Create(culture, $"State number {position} of those numbered {number}")
        };
    }

    private static string LinesBasis(OblivionPspConversation conversation, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules, bool namesNoState)
    {
        if (reading.Program == OblivionPspTalkProgram.November21 && reading.Reads(OblivionPspTalkRule.Rule5))
        {
            return "Lines: a choice target is the index of a State in stored order: picking the choice stores the target as the current number and takes the State at that index (" +
                   rules.Cite(OblivionPspTalkRule.Rule5) +
                   "); when a State has no line and no choice left its next becomes the current State, 255 silencing the conversation, but a choice of target 255 closes the talk without it (" +
                   rules.Cite(OblivionPspTalkRule.Rule4) + ").";
        }

        if (!reading.Reads(OblivionPspTalkRule.Rule3))
        {
            return "Lines: the stored States, lines and choices in stored order with their stored numbers; " +
                   reading.NotRead + ".";
        }

        var text = "Lines: a talk shows a State's lines one at a time and then its choices; a line or choice target moves the talk at once to the first State of that number, and when a State has no line and no choice left, or a choice of target 255 is picked, its next becomes the State the next talk opens in, 255 silencing the conversation (" +
                   rules.Cite(OblivionPspTalkRule.Rule3, OblivionPspTalkRule.Rule4) + ").";
        var anyChoice = false;
        var anyStatusZero = false;
        foreach (var state in conversation.States)
        {
            foreach (var group in state.Groups)
            {
                foreach (var choice in group.Choices)
                {
                    anyChoice = true;
                    anyStatusZero |= choice.Status == 0;
                }
            }
        }

        if (reading.Program == OblivionPspTalkProgram.January31 && anyChoice)
        {
            text += " Every choice of a group is shown, whatever its status (" + rules.Cite(OblivionPspTalkRule.Rule9) +
                    ").";
        }
        else if (reading.Program == OblivionPspTalkProgram.April27 && anyStatusZero)
        {
            text += " A choice marked not offered at first has status 0, and a choice is offered while its status is not 0 (" +
                    rules.Cite(OblivionPspTalkRule.Rule9) + ").";
        }

        if (namesNoState && reading.Reads(OblivionPspTalkRule.Rule7))
        {
            text += " A target that names no State is one the program cannot follow (" +
                    rules.Cite(OblivionPspTalkRule.Rule7) + ").";
        }

        return text;
    }

    private static string HowToRead(OblivionPspTalkReading reading, OblivionPspConversationFamily family)
    {
        if (reading.Matches)
        {
            return Words + " What this record says the game does was read in the " + reading.Label +
                   " program; Rules quotes each rule with its mark, and Basis names the stored values behind the lines above. " +
                   ListingWords;
        }

        if (reading.Program != OblivionPspTalkProgram.None)
        {
            return Words +
                   " This build's program was read for another layout of conversations: the record states stored values only. " +
                   ListingWords;
        }

        if (reading.IsUnreadLaterBuild(family == OblivionPspConversationFamily.H1C))
        {
            return Words +
                   " This build's program was not read: the record states stored values only. Its conversations have the layout of the 2007-1-31 build, whose program was read; that the two programs agree is not read.";
        }

        return Words + " This build's program was not read: the record states stored values only. " + ListingWords;
    }

    // ----- details -----

    private static string Counts(OblivionPspConversation conversation, OblivionPspConversationFamily family)
    {
        var blocks = 0;
        var lines = 0;
        var groups = 0;
        var choices = 0;
        var actions = 0;
        foreach (var state in conversation.States)
        {
            blocks += state.Blocks.Count;
            lines += state.Lines.Count;
            groups += state.Groups.Count;
            foreach (var line in state.Lines)
            {
                actions += line.Actions.Count;
            }

            foreach (var group in state.Groups)
            {
                choices += group.Choices.Count;
                foreach (var choice in group.Choices)
                {
                    actions += choice.Actions.Count;
                }
            }
        }

        var parts = new List<string> { OblivionPspTalkWords.Count(conversation.States.Count, "State", "States") };
        if (family == OblivionPspConversationFamily.H24)
        {
            parts.Add(OblivionPspTalkWords.Count(blocks, "Block", "Blocks"));
        }

        parts.Add(OblivionPspTalkWords.Count(lines, "line", "lines"));
        parts.Add(OblivionPspTalkWords.Count(groups, "choice group", "choice groups"));
        parts.Add(OblivionPspTalkWords.Count(choices, "choice", "choices"));
        parts.Add(OblivionPspTalkWords.Count(actions, "action", "actions"));
        parts.Add(conversation.ElementCount is byte elements
            ? OblivionPspTalkWords.Count(elements, "element", "elements")
            : "no element numbers in this layout");
        return string.Join(", ", parts);
    }

    private static List<string> StatesDetail(OblivionPspConversation conversation,
        OblivionPspConversationFamily family)
    {
        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string>(conversation.States.Count);
        for (var index = 0; index < conversation.States.Count; index++)
        {
            var state = conversation.States[index];
            var text = string.Create(culture,
                $"State {state.Number} (index {index}): number {state.Number}, next {state.Next}");
            if (state.ByteAt0A is byte at0A)
            {
                text += string.Create(culture, $", byte at +0x0A {at0A}");
            }

            text += string.Create(culture, $", word {state.StoredWord}");
            text += state.ElementNumber is byte element
                ? ", " + Element(element, state.Status)
                : ", no element in this layout";
            text += "; ";
            if (family == OblivionPspConversationFamily.H24)
            {
                var lineCount = OblivionPspTalkWords.Count(state.Lines.Count, "line", "lines");
                text += state.Blocks.Count switch
                {
                    0 => "no Block",
                    1 => string.Create(culture, $"1 Block (element {state.Blocks[0].ElementNumber}) of {lineCount}"),
                    _ => string.Create(culture, $"{state.Blocks.Count} Blocks of {lineCount}")
                };
            }
            else
            {
                text += OblivionPspTalkWords.Count(state.Lines.Count, "line", "lines");
            }

            text += "; ";
            var choices = 0;
            foreach (var group in state.Groups)
            {
                choices += group.Choices.Count;
            }

            var choiceCount = OblivionPspTalkWords.Count(choices, "choice", "choices");
            if (state.Groups.Count == 0)
            {
                text += "no choice group";
            }
            else if (state.Groups.Count == 1)
            {
                text += state.Groups[0].ElementNumber is byte groupElement
                    ? string.Create(culture, $"1 choice group (element {groupElement}) of {choiceCount}")
                    : "1 choice group of " + choiceCount;
            }
            else
            {
                text += string.Create(culture, $"{state.Groups.Count} choice groups of {choiceCount}");
            }

            lines.Add(text);
        }

        return lines;
    }

    /// <summary>
    ///     The States that no stored line target, choice target or next reaches from the State a talk opens in
    ///     (<see cref="OblivionPspConversationGraph" />): those that are the first State of their number, by number, then
    ///     those that repeat a number; null for a build or layout whose program was not read, and where every State is
    ///     reached.
    /// </summary>
    private static string? NotReached(OblivionPspConversationEntry entry, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules)
    {
        var november = reading.Program == OblivionPspTalkProgram.November21;
        if (!reading.Reads(OblivionPspTalkRule.Rule2) || !reading.Reads(OblivionPspTalkRule.Rule4) ||
            !reading.Reads(OblivionPspTalkRule.Rule12) ||
            !reading.Reads(november ? OblivionPspTalkRule.Rule5 : OblivionPspTalkRule.Rule3))
        {
            return null;
        }

        var conversation = entry.Conversation;
        var graph = OblivionPspConversationGraph.Of(entry.Resource, conversation);
        if (graph.NotReached.Count == 0)
        {
            return null;
        }

        var firsts = new List<byte>();
        var repeated = new List<(byte Number, int Index, int Position)>();
        foreach (var index in graph.NotReached)
        {
            var number = conversation.States[index].Number;
            var earlier = 0;
            for (var before = 0; before < index; before++)
            {
                if (conversation.States[before].Number == number)
                {
                    earlier++;
                }
            }

            if (earlier == 0)
            {
                firsts.Add(number);
            }
            else
            {
                repeated.Add((number, index, earlier + 1));
            }
        }

        firsts.Sort();
        repeated.Sort(static (a, b) => (a.Number, a.Index).CompareTo((b.Number, b.Index)));
        var parts = new List<string>(3);
        if (firsts.Count > 0)
        {
            parts.Add(FirstsSentence(conversation.StoredStart, graph.StartState, firsts, november, rules));
        }

        if (repeated.Count > 0)
        {
            parts.Add(RepeatedSentence(repeated, november, rules));
        }

        if (november)
        {
            parts.Add("Nothing outside a talk sets the current State in this build (" +
                      rules.Cite(OblivionPspTalkRule.Rule12) + ").");
        }
        else if (firsts.Count > 0)
        {
            parts.Add("A message from outside can make a State current by its number (" +
                      rules.Cite(OblivionPspTalkRule.Rule12) + ").");
        }

        return string.Join(" ", parts);
    }

    private static string FirstsSentence(byte start, int startState, List<byte> firsts, bool november,
        OblivionPspTalkRuleSet rules)
    {
        var culture = CultureInfo.InvariantCulture;
        var numbers = new List<string>(firsts.Count);
        foreach (var number in firsts)
        {
            numbers.Add(number.ToString(culture));
        }

        var list = (firsts.Count == 1 ? "State " : "States ") +
                   OblivionPspTalkWords.Join(numbers, OblivionPspTalkRecords.MostListed, null, null);
        var opens = rules.Cite(OblivionPspTalkRule.Rule2);
        if (startState < 0)
        {
            return start == OblivionPspConversation.NoState
                ? list + ": no talk opens, as the stored number is 255 (" + opens + ")."
                : string.Create(culture, $"{list}: no talk opens, as no State is numbered {start} ({opens}).");
        }

        var them = firsts.Count == 1 ? "it" : "them";
        if (november)
        {
            return string.Create(culture,
                $"{list}: a talk opens in State {start} ({opens}), and no choice target, as the index of a State or as the number it makes current, and no next leads from there to {them} ({rules.Cite(OblivionPspTalkRule.Rule4, OblivionPspTalkRule.Rule5)}).");
        }

        return string.Create(culture,
            $"{list}: a talk opens in State {start} ({opens}), and no line target, choice target or next leads from there to {them} ({rules.Cite(OblivionPspTalkRule.Rule3, OblivionPspTalkRule.Rule4)}).");
    }

    private static string RepeatedSentence(List<(byte Number, int Index, int Position)> repeated, bool november,
        OblivionPspTalkRuleSet rules)
    {
        var items = new List<string>(repeated.Count);
        foreach (var (number, _, position) in repeated)
        {
            items.Add(position <= 3 ? "the " + Ordinal(position, number) : Ordinal(position, number));
        }

        var named = OblivionPspTalkWords.Capitalized(
            OblivionPspTalkWords.Join(items, OblivionPspTalkRecords.MostListed, null, null));
        var verb = repeated.Count == 1 ? " is" : " are";
        if (!november)
        {
            return named + verb + " never taken by number (" + rules.Cite(OblivionPspTalkRule.Rule2) + ").";
        }

        var possessive = repeated.Count == 1 ? "its" : "their";
        return named + verb + " never taken by number, and no choice target names " + possessive +
               " index from a State a talk reaches (" +
               rules.Cite(OblivionPspTalkRule.Rule2, OblivionPspTalkRule.Rule5) + ").";
    }

    private static string Element(byte element, byte? status)
    {
        return status is byte value
            ? string.Create(CultureInfo.InvariantCulture, $"element {element} status {value}")
            : string.Create(CultureInfo.InvariantCulture, $"element {element}, past the status bytes");
    }

    private static List<string> Texts(OblivionPspConversation conversation, OblivionPspConversationFamily family,
        OblivionPspTalkReading reading, OblivionPspTalkRuleSet rules, OblivionPspTalkContext context)
    {
        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        var noString = reading.Reads(OblivionPspTalkRule.Rule19);
        foreach (var state in conversation.States)
        {
            for (var index = 0; index < state.Lines.Count; index++)
            {
                var line = state.Lines[index];
                var text = string.Create(culture,
                    $"State {state.Number}, line {index + 1}: {OblivionPspStringDatabase.Escape(line.IdName)}, key 0x{line.Key:X8}");
                if (line.ElementNumber is byte element)
                {
                    text += ", " + Element(element, line.Status);
                }

                if (!string.IsNullOrEmpty(line.InlineSecondText))
                {
                    text += ", second text " + OblivionPspTalkWords.Quote(line.InlineSecondText);
                }

                lines.Add(text + Lookup(context.Talk.Texts.Find(line.Key), context, noString, rules));
            }

            var number = 0;
            foreach (var group in state.Groups)
            {
                foreach (var choice in group.Choices)
                {
                    number++;
                    var text = string.Create(culture,
                        $"State {state.Number}, choice {number}: {OblivionPspStringDatabase.Escape(choice.IdName)}, key 0x{choice.Key:X8}, target {choice.Target}");
                    if (choice.ElementNumber is byte element)
                    {
                        text += ", " + Element(element, choice.Status);
                    }

                    if (choice.WordAt90 is uint word)
                    {
                        text += string.Create(culture, $", word at +0x90 {word}");
                    }

                    if (family == OblivionPspConversationFamily.H24 && choice.OwnerConversationIndex != conversation.Index)
                    {
                        text += choice.OwnerConversationIndex is int owner
                            ? string.Create(culture, $", owner conversation index {owner}")
                            : ", owner pointer null";
                    }

                    if (!string.IsNullOrEmpty(choice.InlineSecondText))
                    {
                        text += ", second text " + OblivionPspTalkWords.Quote(choice.InlineSecondText);
                    }

                    lines.Add(text + Lookup(context.Talk.Texts.Find(choice.Key), context, noString, rules));
                }
            }
        }

        return lines;
    }

    private static string Lookup(OblivionPspText text, OblivionPspTalkContext context, bool noString,
        OblivionPspTalkRuleSet rules)
    {
        return text.State switch
        {
            OblivionPspTextState.Absent => ": no text in " + (context.Talk.Texts.Database?.Name ?? string.Empty) +
                                           (noString
                                               ? "; the game shows NO STRING (" +
                                                 rules.Cite(OblivionPspTalkRule.Rule19) + ")"
                                               : string.Empty),
            OblivionPspTextState.NoDatabase => ": no string database was read",
            _ => string.Empty
        };
    }

    private static List<string> Actions(OblivionPspConversationEntry entry, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules, OblivionPspTalkContext context)
    {
        var lines = new List<string>();
        foreach (var state in entry.Conversation.States)
        {
            for (var index = 0; index < state.Lines.Count; index++)
            {
                foreach (var action in state.Lines[index].Actions)
                {
                    lines.Add(ActionLine(entry, state, "line", index + 1, action, reading, rules, context));
                }
            }

            var number = 0;
            foreach (var group in state.Groups)
            {
                foreach (var choice in group.Choices)
                {
                    number++;
                    foreach (var action in choice.Actions)
                    {
                        lines.Add(ActionLine(entry, state, "choice", number, action, reading, rules, context));
                    }
                }
            }
        }

        return lines;
    }

    private static string ActionLine(OblivionPspConversationEntry entry, OblivionPspConversationState state,
        string owner, int position, OblivionPspConversationAction action, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules, OblivionPspTalkContext context)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"State {state.Number}, {owner} {position}: ") +
                   OblivionPspTalkWords.Quote(action.Text);
        if (reading.Reads(OblivionPspTalkRule.Rule10))
        {
            text += ": the message " + OblivionPspStringDatabase.Escape(action.MessageName) +
                    (action.Parameter is { } parameter
                        ? " with the parameter " + OblivionPspTalkWords.Quote(parameter)
                        : " with no parameter") +
                    (owner == "line" ? ", sent when the line is confirmed" : ", sent when the choice is picked") +
                    ", before its target (" + rules.Cite(OblivionPspTalkRule.Rule10) + ")";
            if (action.SecondText.Length > 0)
            {
                text += "; its second text " + OblivionPspTalkWords.Quote(action.SecondText) +
                        " travels as an extra word";
            }

            if (action.ConvCommand is { } command && reading.Reads(OblivionPspTalkRule.Rule11))
            {
                text += ConvSentence(entry, action, command, rules, context);
            }
        }
        else
        {
            text += ": " + reading.NotRead;
        }

        return text + EqualTexts(entry, action, reading, rules, context) + ".";
    }

    private static string ConvSentence(OblivionPspConversationEntry entry, OblivionPspConversationAction action,
        OblivionPspConvCommand command, OblivionPspTalkRuleSet rules, OblivionPspTalkContext context)
    {
        var editorIds = new List<string>();
        foreach (var link in context.ConvLinksAt(entry.FirstPlace))
        {
            if (link.Command.BlockOffset != action.BlockOffset)
            {
                continue;
            }

            foreach (var filed in link.FiledChoices)
            {
                if (context.ConversationEditorIdAt(filed.Place) is { } editorId && !editorIds.Contains(editorId))
                {
                    editorIds.Add(editorId);
                }
            }
        }

        var text = (command.IsOn ? "; it offers" : "; it withdraws") + " the choices filed under " +
                   OblivionPspTalkWords.Quote(command.Tag);
        if (editorIds.Count == 0)
        {
            text += ", and no choice of this pack is filed under it";
        }
        else
        {
            text += (editorIds.Count == 1 ? ": record " : ": records ") +
                    OblivionPspTalkWords.Join(editorIds, OblivionPspTalkRecords.MostListed, null, null);
        }

        return text + " (" + rules.Cite(OblivionPspTalkRule.Rule11) + ")";
    }

    private static string EqualTexts(OblivionPspConversationEntry entry, OblivionPspConversationAction action,
        OblivionPspTalkReading reading, OblivionPspTalkRuleSet rules, OblivionPspTalkContext context)
    {
        var pairs = new List<(OblivionPspTextRole Role, string EditorId, OblivionPspQuestFamily Family)>();
        foreach (var occurrence in context.OccurrencesAt(entry.FirstPlace))
        {
            if (occurrence.Role != OblivionPspTextRole.Action || occurrence.BlockOffset != action.BlockOffset)
            {
                continue;
            }

            foreach (var partner in context.Talk.Links.EqualTexts(occurrence))
            {
                if (context.QuestAt(partner.Place) is { } quest &&
                    !pairs.Exists(pair => pair.Role == partner.Role && pair.EditorId == quest.EditorId))
                {
                    pairs.Add((partner.Role, quest.EditorId, quest.Family));
                }
            }
        }

        var text = string.Empty;
        for (var index = 0; index < pairs.Count && index < OblivionPspTalkRecords.MostListed; index++)
        {
            var (role, editorId, family) = pairs[index];
            var questReading = OblivionPspTalkReading.ForQuests(context.BuildLabel, family);
            text += "; equal text: " + OblivionPspTalkRecords.RoleWords(role, questReading) + " of quest record " +
                    editorId;
            if (role == OblivionPspTextRole.QuestNameAtC8 && reading.Reads(OblivionPspTalkRule.Rule14) &&
                questReading.Reads(OblivionPspTalkRule.Rule14))
            {
                text += " (a quest of status 0 starts when it hears it, " + rules.Cite(OblivionPspTalkRule.Rule14) + ")";
            }
            else if (role == OblivionPspTextRole.ObjectiveAt08 && reading.Reads(OblivionPspTalkRule.Rule15) &&
                     questReading.Reads(OblivionPspTalkRule.Rule15))
            {
                text += " (a goal listens for it as its trigger, " + rules.Cite(OblivionPspTalkRule.Rule15) + ")";
            }
            else if (role == OblivionPspTextRole.ObjectiveAt10 && reading.Reads(OblivionPspTalkRule.Rule15) &&
                     questReading.Reads(OblivionPspTalkRule.Rule15))
            {
                text += " (its fail trigger, " + rules.Cite(OblivionPspTalkRule.Rule15) + ")";
            }
        }

        if (pairs.Count > OblivionPspTalkRecords.MostListed)
        {
            text += "; and " + OblivionPspTalkWords.Count(pairs.Count - OblivionPspTalkRecords.MostListed,
                "more equal text", "more equal texts");
        }

        return text;
    }

    private static List<string> Tags(OblivionPspConversation conversation, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules)
    {
        var lines = new List<string>();
        var read = reading.Reads(OblivionPspTalkRule.Rule11);
        foreach (var state in conversation.States)
        {
            var number = 0;
            foreach (var group in state.Groups)
            {
                foreach (var choice in group.Choices)
                {
                    number++;
                    if (string.IsNullOrEmpty(choice.Tag))
                    {
                        continue;
                    }

                    var text = string.Create(CultureInfo.InvariantCulture, $"State {state.Number}, choice {number}: tag ") +
                               OblivionPspTalkWords.Quote(choice.Tag);
                    if (!read)
                    {
                        text += "; " + reading.NotRead;
                    }
                    else if (choice.FiledTag is { } filed)
                    {
                        text += ", filed under " + OblivionPspTalkWords.Quote(filed) + ": the message CONV with " +
                                OblivionPspTalkWords.Quote(filed + " ON") +
                                " offers it and any other word withdraws it (" + rules.Cite(OblivionPspTalkRule.Rule11) +
                                ")";
                    }
                    else
                    {
                        text += ", which has no space, so it is filed under nothing (" +
                                rules.Cite(OblivionPspTalkRule.Rule11) + ")";
                    }

                    lines.Add(text);
                }
            }
        }

        return lines;
    }

    private static string Status(OblivionPspConversation conversation, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules)
    {
        if (conversation.StatusBytes is not { } status)
        {
            return "not stored in this layout";
        }

        var elements = conversation.ElementCount ?? 0;
        var text = OblivionPspTalkWords.Hex(status.Span) + ": " +
                   OblivionPspTalkWords.Count(elements, "element", "elements") + "; " +
                   OblivionPspTalkWords.StatusSummary(status.Span, elements) + ".";
        if (reading.Reads(OblivionPspTalkRule.Rule8))
        {
            text += " " + OblivionPspTalkWords.Capitalized(OblivionPspTalkRules.Sentence(OblivionPspTalkRule.Rule8,
                reading.Program)) + " (" + rules.Cite(OblivionPspTalkRule.Rule8) + ").";
        }

        if (reading.Reads(OblivionPspTalkRule.Rule13))
        {
            text += " The status bytes are saved with the game and the stored number is not (" +
                    rules.Cite(OblivionPspTalkRule.Rule13) + ").";
        }

        return text;
    }

    private static List<string> UnknownFields(OblivionPspConversation conversation)
    {
        var lines = new List<string>();
        var zero = 0;
        var any = false;
        void Add(string label, int offset, ReadOnlySpan<byte> bytes)
        {
            any = true;
            if (OblivionPspTalkWords.UnknownLine(label, offset, bytes) is { } line)
            {
                lines.Add(line);
            }
            else
            {
                zero++;
            }
        }

        var culture = CultureInfo.InvariantCulture;
        foreach (var state in conversation.States)
        {
            var stateLabel = string.Create(culture, $"State {state.Number}");
            foreach (var field in state.Unknown)
            {
                Add(stateLabel, field.Offset, field.Bytes.Span);
            }

            for (var block = 0; block < state.Blocks.Count; block++)
            {
                Add(string.Create(culture, $"State {state.Number}, Block {block + 1}"), 0x04,
                    [state.Blocks[block].ByteAt04]);
            }

            for (var index = 0; index < state.Lines.Count; index++)
            {
                foreach (var field in state.Lines[index].Unknown)
                {
                    Add(string.Create(culture, $"State {state.Number}, line {index + 1}"), field.Offset,
                        field.Bytes.Span);
                }
            }

            var number = 0;
            for (var group = 0; group < state.Groups.Count; group++)
            {
                Add(string.Create(culture, $"State {state.Number}, choice group {group + 1}"), 0x04,
                    [state.Groups[group].ByteAt04]);
                foreach (var choice in state.Groups[group].Choices)
                {
                    number++;
                    foreach (var field in choice.Unknown)
                    {
                        Add(string.Create(culture, $"State {state.Number}, choice {number}"), field.Offset,
                            field.Bytes.Span);
                    }
                }
            }
        }

        if (!any)
        {
            return lines;
        }

        if (zero > 0)
        {
            lines.Add("All other unknown fields hold only 0 bytes (" +
                      OblivionPspTalkWords.Count(zero, "field", "fields") + ").");
        }

        return lines;
    }

    private static (List<string> ValueFindings, List<string> ContentNotes) Findings(
        OblivionPspConversationResource resource, OblivionPspConversation conversation)
    {
        var values = new List<string>();
        var notes = new List<string>();
        foreach (var finding in resource.Findings)
        {
            if (!InRecords(resource, conversation, finding.BlockOffset))
            {
                continue;
            }

            (finding.Class == OblivionPspFindingClass.ValueFinding ? values : notes).Add(finding.Text);
        }

        return (values, notes);
    }

    private static string NameHash(OblivionPspConversation conversation, OblivionPspTalkReading reading,
        OblivionPspTalkRuleSet rules)
    {
        var hash = string.Create(CultureInfo.InvariantCulture, $"0x{conversation.StoredHash:X8}.");
        return reading.Reads(OblivionPspTalkRule.Rule1)
            ? hash + " The game finds a conversation by this hash: the first registered conversation that has it is used, and the stored name is not compared (" +
              rules.Cite(OblivionPspTalkRule.Rule1) + ")."
            : hash + " How the game finds a conversation is " + reading.NotRead + ".";
    }

    private static string? FullName(OblivionPspConversation conversation, OblivionPspTextLookup texts)
    {
        foreach (var state in conversation.States)
        {
            if (state.Lines.Count > 0)
            {
                return Summary(texts.Find(state.Lines[0].Key), state.Lines[0].IdName);
            }
        }

        foreach (var state in conversation.States)
        {
            foreach (var group in state.Groups)
            {
                if (group.Choices.Count > 0)
                {
                    return Summary(texts.Find(group.Choices[0].Key), group.Choices[0].IdName);
                }
            }
        }

        return conversation.Name.Length == 0 ? null : conversation.Name;
    }

    private static string? Summary(OblivionPspText text, string idName)
    {
        var shown = text.State == OblivionPspTextState.Present
            ? ClassicRecordNaming.Summarize(text.Text ?? string.Empty)
            : "[" + idName + "]";
        return shown.Length == 0 ? null : shown;
    }
}
