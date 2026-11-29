using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The conversation (<c>OPCV</c>) and quest (<c>OPQU</c>) records of one Oblivion PSP pack, made from its read
///     conversation and quest sets (<see cref="OblivionPspTalkResources" />; the resources are little-endian), and the
///     fields they add to the pack entry records (<c>OPAK</c>): <see cref="ConversationsField" />,
///     <see cref="QuestsField" /> and <see cref="BlockResourcesField" /> (docs/formats/reference/oblivion-psp.md, the
///     conversation and quest records).
/// </summary>
/// <remarks>
///     <para>
///         <b>Identity.</b> One record per entry of the sets, in entry order: the identity is the stored name for the
///         first content of a name and <c>name#k</c> for the k-th, hashed by <see cref="ClassicNameHash.Of" /> to 24 bits
///         in domain <see cref="OblivionPspRecordSource.ConversationDomain" /> or
///         <see cref="OblivionPspRecordSource.QuestDomain" />. Two identities of one domain and one index throw
///         (<see cref="EnsureUnique" />); nothing is renumbered and no record is left out. The hash ignores case, so two
///         names that differ only in case throw too.
///     </para>
///     <para>
///         <b>EditorIDs.</b> The name as an EditorID, <c>name__k</c> for the k-th content; one that is empty or that
///         another record of the load holds, ignoring case, becomes <see cref="ConversationEditorIdFallback" /> or
///         <see cref="QuestEditorIdFallback" /> and the index as six hex digits, then <c>_2</c>, <c>_3</c> and on, and
///         <c>EditorIdNote</c> says why.
///     </para>
///     <para>
///         <b>Budget.</b> Every multi-line field holds at most <see cref="FieldBudget" /> characters; one that would pass
///         it holds a sentence with its length, its entry count and the budget, and the OPAK field of the record's first
///         place names the record.
///     </para>
/// </remarks>
internal static class OblivionPspTalkRecords
{
    /// <summary>The most characters a multi-line field holds.</summary>
    public const int FieldBudget = 65_536;

    /// <summary>The OPAK field of a member that holds conversation resources.</summary>
    public const string ConversationsField = "Conversations";

    /// <summary>The OPAK field of a member that holds quest resources.</summary>
    public const string QuestsField = "Quests";

    /// <summary>The OPAK field of a member the block resource scan noted.</summary>
    public const string BlockResourcesField = "BlockResources";

    /// <summary>The EditorID prefix of a conversation record whose name cannot be its EditorID.</summary>
    public const string ConversationEditorIdFallback = "Conv_";

    /// <summary>The EditorID prefix of a quest record whose name cannot be its EditorID.</summary>
    public const string QuestEditorIdFallback = "Quest_";

    /// <summary>The most items a list in a field names before it counts the rest.</summary>
    public const int MostListed = 8;

    /// <summary>The most places a Variants sentence names.</summary>
    public const int MostPlaces = 3;

    /// <summary>OPCV in entry order, then OPQU, and the OPAK fields (see the type remarks).</summary>
    /// <param name="talk">The pack's conversations and quests.</param>
    /// <param name="buildLabel">The build the pack's directory names, or null for a pack outside the known builds.</param>
    /// <param name="takenEditorIds">The EditorIDs of the source's other records (compared ignoring case).</param>
    /// <param name="memberFields">Receives the OPAK fields.</param>
    /// <returns>The records.</returns>
    /// <exception cref="InvalidOperationException">Two identities of one domain share an index.</exception>
    public static IReadOnlyList<GenericEsmRecord> Build(OblivionPspTalkResources talk, string? buildLabel,
        IReadOnlySet<string> takenEditorIds, OblivionPspMemberFields memberFields)
    {
        return Build(talk, buildLabel, takenEditorIds, memberFields, FieldBudget);
    }

    /// <summary>
    ///     <see cref="Build(OblivionPspTalkResources, string, IReadOnlySet{string}, OblivionPspMemberFields)" /> with the
    ///     field budget given (tests).
    /// </summary>
    /// <param name="talk">The pack's conversations and quests.</param>
    /// <param name="buildLabel">The build label, or null.</param>
    /// <param name="takenEditorIds">The EditorIDs of the source's other records.</param>
    /// <param name="memberFields">Receives the OPAK fields.</param>
    /// <param name="fieldBudget">The most characters a multi-line field holds.</param>
    /// <returns>The records.</returns>
    /// <exception cref="InvalidOperationException">Two identities of one domain share an index.</exception>
    internal static IReadOnlyList<GenericEsmRecord> Build(OblivionPspTalkResources talk, string? buildLabel,
        IReadOnlySet<string> takenEditorIds, OblivionPspMemberFields memberFields, int fieldBudget)
    {
        ArgumentNullException.ThrowIfNull(talk);
        ArgumentNullException.ThrowIfNull(takenEditorIds);
        ArgumentNullException.ThrowIfNull(memberFields);
        ArgumentOutOfRangeException.ThrowIfLessThan(fieldBudget, 1);

        var conversations = talk.Conversations.Entries;
        var quests = talk.Quests.Entries;
        var conversationIndices = new (string Identity, uint Index)[conversations.Count];
        for (var position = 0; position < conversations.Count; position++)
        {
            var identity = IdentityOf(conversations[position].Name, conversations[position].Variant);
            conversationIndices[position] = (identity, ClassicNameHash.Of(identity, 24));
        }

        EnsureUnique("conversations", conversationIndices);
        var questIndices = new (string Identity, uint Index)[quests.Count];
        for (var position = 0; position < quests.Count; position++)
        {
            var identity = IdentityOf(quests[position].Name, quests[position].Variant);
            questIndices[position] = (identity, ClassicNameHash.Of(identity, 24));
        }

        EnsureUnique("quests", questIndices);

        var taken = new HashSet<string>(takenEditorIds, StringComparer.OrdinalIgnoreCase);
        var bound = taken.Count + conversations.Count + quests.Count + 2;
        var conversationIds = new string[conversations.Count];
        var conversationNotes = new string?[conversations.Count];
        for (var position = 0; position < conversations.Count; position++)
        {
            (conversationIds[position], conversationNotes[position]) = EditorIdFor(conversations[position].Name,
                conversations[position].Variant, conversationIndices[position].Index, ConversationEditorIdFallback,
                taken, bound);
        }

        var questIds = new string[quests.Count];
        var questNotes = new string?[quests.Count];
        for (var position = 0; position < quests.Count; position++)
        {
            (questIds[position], questNotes[position]) = EditorIdFor(quests[position].Name, quests[position].Variant,
                questIndices[position].Index, QuestEditorIdFallback, taken, bound);
        }

        var context = new OblivionPspTalkContext(talk, buildLabel, fieldBudget, conversationIds, questIds);
        var records = new List<GenericEsmRecord>(conversations.Count + quests.Count);

        // Bound: the entries of the two sets.
        for (var position = 0; position < conversations.Count; position++)
        {
            records.Add(OblivionPspConversationRecords.Build(conversations[position],
                conversationIndices[position].Index, conversationIds[position], conversationNotes[position], context));
        }

        var conversationOver = new Dictionary<int, List<string>>(context.OverBudget);
        context.OverBudget.Clear();
        for (var position = 0; position < quests.Count; position++)
        {
            records.Add(OblivionPspQuestRecords.Build(quests[position], questIndices[position].Index,
                questIds[position], questNotes[position], context));
        }

        AddMemberFields(talk, context, conversationOver, context.OverBudget, memberFields, fieldBudget);
        return records.AsReadOnly();
    }

    /// <summary>A record's identity: the name for the first content, <c>name#k</c> for the k-th.</summary>
    /// <param name="name">The stored name.</param>
    /// <param name="variant">The variant number, from 1.</param>
    /// <returns>The identity.</returns>
    internal static string IdentityOf(string name, int variant)
    {
        ArgumentNullException.ThrowIfNull(name);
        return variant == 1 ? name : name + "#" + variant.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Throws when two identities share an index, naming both; the name hash must then be widened.</summary>
    /// <param name="kind">The records' kind (<c>conversations</c>, <c>quests</c>).</param>
    /// <param name="indices">Each identity with its index.</param>
    /// <exception cref="InvalidOperationException">Two identities share an index.</exception>
    internal static void EnsureUnique(string kind, IReadOnlyList<(string Identity, uint Index)> indices)
    {
        ArgumentNullException.ThrowIfNull(indices);
        var seen = new Dictionary<uint, string>();
        foreach (var (identity, index) in indices)
        {
            if (seen.TryGetValue(index, out var earlier))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"Oblivion PSP {kind} '{earlier}' and '{identity}' hash to the same record index 0x{index:X6}; the name hash must be widened rather than renumbered."));
            }

            seen[index] = identity;
        }
    }

    /// <summary>A record's EditorID and its note (see the type remarks); the EditorID is added to <paramref name="taken" />.</summary>
    /// <param name="name">The stored name.</param>
    /// <param name="variant">The variant number.</param>
    /// <param name="index">The record index.</param>
    /// <param name="fallbackPrefix">The fallback prefix.</param>
    /// <param name="taken">The EditorIDs already given, ignoring case.</param>
    /// <param name="bound">The most <c>_k</c> suffixes tried.</param>
    /// <returns>The EditorID and the note, or null when the name is used.</returns>
    /// <exception cref="InvalidOperationException">Every suffix up to the bound is taken.</exception>
    internal static (string EditorId, string? Note) EditorIdFor(string name, int variant, uint index,
        string fallbackPrefix, HashSet<string> taken, int bound)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(taken);
        var culture = CultureInfo.InvariantCulture;
        var baseId = ClassicRecordNaming.ToEditorId(name) +
                     (variant == 1 ? string.Empty : "__" + variant.ToString(culture));
        string reason;
        if (name.Length == 0)
        {
            reason = "the stored name is empty; the record index is used.";
        }
        else if (taken.Add(baseId))
        {
            return (baseId, null);
        }
        else
        {
            reason = "another record of this source has the EditorID " + baseId +
                     ", ignoring case; the record index is used.";
        }

        var fallback = fallbackPrefix + index.ToString("X6", culture);
        var final = fallback;
        for (var suffix = 2; taken.Contains(final) && suffix <= bound; suffix++)
        {
            final = fallback + "_" + suffix.ToString(culture);
        }

        if (taken.Contains(final))
        {
            throw new InvalidOperationException("Oblivion PSP record EditorID " + fallback +
                                                " and every suffix up to the bound are taken.");
        }

        taken.Add(final);
        return string.Equals(final, fallback, StringComparison.Ordinal)
            ? (final, reason)
            : (final, reason + " " + fallback + " is taken too, so " + final + " is used.");
    }

    /// <summary>The Variants sentence of a record whose name the pack stores with several contents.</summary>
    /// <param name="kind">The records' kind, plural (<c>conversations</c>, <c>quests</c>).</param>
    /// <param name="name">The stored name.</param>
    /// <param name="count">How many contents the name has.</param>
    /// <param name="variant">This record's number.</param>
    /// <param name="places">This record's places.</param>
    /// <param name="numbers">The other contents' numbers, in variant order.</param>
    /// <param name="editorIds">Their EditorIDs, in the same order.</param>
    /// <returns>The sentence.</returns>
    internal static string VariantsSentence(string kind, string name, int count, int variant,
        IReadOnlyList<OblivionPspPlace> places, IReadOnlyList<string> numbers, IReadOnlyList<string> editorIds)
    {
        var culture = CultureInfo.InvariantCulture;
        var labels = new List<string>(places.Count);
        foreach (var place in places)
        {
            labels.Add(place.Label);
        }

        var others = numbers.Count == 1
            ? "number " + numbers[0] + " is record " + editorIds[0]
            : "numbers " + OblivionPspTalkWords.Join(numbers, MostListed, null, null) + " are records " +
              OblivionPspTalkWords.Join(editorIds, MostListed, null, null);
        return string.Create(culture, $"One of {count} {kind} named ") + OblivionPspStringDatabase.Escape(name) +
               string.Create(culture,
                   $" with different contents; numbered by their order in this pack (another build may number them otherwise), this is number {variant}, at ") +
               OblivionPspTalkWords.Join(labels, MostPlaces, "place", "places") + "; " + others + ".";
    }

    /// <summary>The words for where a quest string sits, as an equal text names it.</summary>
    /// <param name="role">The string's role.</param>
    /// <param name="questReading">The quest record's reading.</param>
    /// <returns>The words.</returns>
    internal static string RoleWords(OblivionPspTextRole role, OblivionPspTalkReading questReading)
    {
        return role switch
        {
            OblivionPspTextRole.QuestNameAtC8 when questReading.Reads(OblivionPspTalkRule.Rule14) => "the start name",
            OblivionPspTextRole.QuestNameAtC8 => "the string at +0xC8",
            OblivionPspTextRole.QuestNameAtC0 => "the string at +0xC0",
            OblivionPspTextRole.QuestNameAtC4 => "the string at +0xC4",
            OblivionPspTextRole.StageName => "a task's string at +0x0C",
            OblivionPspTextRole.ObjectiveAt04 => "a goal's string at +0x04",
            OblivionPspTextRole.ObjectiveAt08 => "a goal's string at +0x08",
            OblivionPspTextRole.ObjectiveAt0C => "a goal's string at +0x0C",
            OblivionPspTextRole.ObjectiveAt10 => "a goal's string at +0x10",
            OblivionPspTextRole.ObjectiveAt14 => "a goal's string at +0x14",
            _ => "a string"
        };
    }

    /// <summary>
    ///     The equal texts of one quest string at a quest's first place: <c>; equal text: the action of a line of
    ///     conversation record X</c> per distinct record, at most <see cref="MostListed" />; empty when none.
    /// </summary>
    /// <param name="place">The quest's first place.</param>
    /// <param name="role">The string's role.</param>
    /// <param name="blockOffset">The block offset of its pointer field.</param>
    /// <param name="context">The pack's context.</param>
    /// <returns>The text.</returns>
    internal static string ActionPartners(OblivionPspPlace place, OblivionPspTextRole role, int blockOffset,
        OblivionPspTalkContext context)
    {
        var partners = new List<string>();
        foreach (var occurrence in context.OccurrencesAt(place))
        {
            if (occurrence.Role != role || occurrence.BlockOffset != blockOffset)
            {
                continue;
            }

            foreach (var partner in context.Talk.Links.EqualTexts(occurrence))
            {
                if (context.ConversationEditorIdAt(partner.Place) is not { } editorId)
                {
                    continue;
                }

                var where = context.ActionOnChoice(partner.Place, partner.BlockOffset) == true
                    ? "the action of a choice"
                    : "the action of a line";
                var words = where + " of conversation record " + editorId;
                if (!partners.Contains(words))
                {
                    partners.Add(words);
                }
            }
        }

        var text = string.Empty;
        for (var index = 0; index < partners.Count && index < MostListed; index++)
        {
            text += "; equal text: " + partners[index];
        }

        if (partners.Count > MostListed)
        {
            text += "; and " + OblivionPspTalkWords.Count(partners.Count - MostListed, "more equal text",
                "more equal texts");
        }

        return text;
    }

    /// <summary>The Resource detail of a record: its first place's resource, container and wrapper.</summary>
    /// <param name="place">The first place.</param>
    /// <param name="container">The resource's container.</param>
    /// <param name="payload">The scanned payload, or null when not found.</param>
    /// <returns>The text.</returns>
    internal static string ResourceText(OblivionPspPlace place, OblivionPspBlockResource container,
        OblivionPspBlockPayload? payload)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = string.Create(culture,
            $"{place.MemberName}/R{place.ResourceOrdinal}: type word 0x{container.TypeWord:X4}, L {container.DeclaredLength}, B {container.BlockLength}, {container.Fixups.Count} pairs");
        if (payload is not null)
        {
            text += string.Create(culture, $"; wrapper GUID {payload.Wrapper.Guid:D}, path ") +
                    payload.Wrapper.AuthoringPath +
                    string.Create(culture, $", payload at member offset {payload.Wrapper.PayloadOffset}");
        }

        if (container.Notes.Count > 0)
        {
            text += "; container notes: " + string.Join("; ", container.Notes);
        }

        return text;
    }

    /// <summary>
    ///     A record's fields: the up-front block with HowToRead last, then Rules and Basis, then the details; the names of
    ///     the fields over the budget.
    /// </summary>
    /// <param name="front">The up-front fields.</param>
    /// <param name="howToRead">The HowToRead text.</param>
    /// <param name="rules">The rules the record's sentences cited.</param>
    /// <param name="basis">The Basis lines.</param>
    /// <param name="details">The details.</param>
    /// <param name="budget">The most characters a multi-line field holds.</param>
    /// <param name="overBudget">The fields over the budget.</param>
    /// <returns>The fields in order.</returns>
    internal static Dictionary<string, object?> Assemble(OblivionPspTalkFieldList front, string howToRead,
        OblivionPspTalkRuleSet rules, List<string> basis, OblivionPspTalkFieldList details, int budget,
        out List<string> overBudget)
    {
        front.Text("HowToRead", howToRead);
        var head = new OblivionPspTalkFieldList(budget);
        head.Lines("Rules", rules.Lines());
        head.Lines("Basis", basis);
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal);
        overBudget = [];
        foreach (var part in new[] { front, head, details })
        {
            foreach (var (field, value) in part.Items)
            {
                fields[field] = value;
            }

            overBudget.AddRange(part.OverBudget);
        }

        return fields;
    }

    /// <summary>The OPAK fields of every member that holds conversation or quest resources or that the scan noted.</summary>
    private static void AddMemberFields(OblivionPspTalkResources talk, OblivionPspTalkContext context,
        Dictionary<int, List<string>> conversationOver, Dictionary<int, List<string>> questOver,
        OblivionPspMemberFields memberFields, int budget)
    {
        var conversationLines = new SortedDictionary<int, MemberLines>();
        foreach (var (payload, resource) in talk.Conversations.Resources)
        {
            var lines = LinesOf(conversationLines, payload.MemberIndex);
            lines.Resources++;
            lines.Records += resource.Conversations.Count;
            var names = new List<string>(resource.Conversations.Count);
            for (var index = 0; index < resource.Conversations.Count; index++)
            {
                var place = new OblivionPspPlace(payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal, index);
                var editorId = context.ConversationEditorIdAt(place) ?? resource.Conversations[index].Name;
                names.Add(editorId + CopyNote(editorId, place, FirstPlaceOf(talk.Conversations, place)));
            }

            lines.Add(payload.ResourceOrdinal, ResourceLine(payload.ResourceOrdinal, names));
            foreach (var finding in resource.Findings)
            {
                if (!resource.Conversations.Any(conversation =>
                        OblivionPspConversationRecords.InRecords(resource, conversation, finding.BlockOffset)))
                {
                    lines.Add(payload.ResourceOrdinal, ResourcePrefix(payload.ResourceOrdinal) + finding.Text);
                }
            }
        }

        AddRefusals(conversationLines, talk.Conversations.Refusals);
        var questLines = new SortedDictionary<int, MemberLines>();
        foreach (var (payload, resource) in talk.Quests.Resources)
        {
            var lines = LinesOf(questLines, payload.MemberIndex);
            lines.Resources++;
            lines.Records += resource.Quests.Count;
            var names = new List<string>(resource.Quests.Count);
            for (var index = 0; index < resource.Quests.Count; index++)
            {
                var place = new OblivionPspPlace(payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal, index);
                var editorId = context.QuestAt(place)?.EditorId ?? resource.Quests[index].Name.Name;
                names.Add(editorId + CopyNote(editorId, place, FirstPlaceOf(talk.Quests, place)));
            }

            lines.Add(payload.ResourceOrdinal, ResourceLine(payload.ResourceOrdinal, names));
            foreach (var finding in resource.Findings)
            {
                if (!resource.Quests.Any(quest =>
                        OblivionPspQuestRecords.InRecords(resource, quest, finding.BlockOffset)))
                {
                    lines.Add(payload.ResourceOrdinal, ResourcePrefix(payload.ResourceOrdinal) + finding.Text);
                }
            }
        }

        AddRefusals(questLines, talk.Quests.Refusals);
        var notes = new SortedDictionary<int, List<string>>();
        foreach (var note in talk.MemberNotes)
        {
            if (!notes.TryGetValue(note.MemberIndex, out var list))
            {
                list = [];
                notes.Add(note.MemberIndex, list);
            }

            list.Add(note.Reason);
        }

        var members = new SortedSet<int>(conversationLines.Keys);
        members.UnionWith(questLines.Keys);
        members.UnionWith(notes.Keys);
        foreach (var member in members)
        {
            if (conversationLines.TryGetValue(member, out var conversationField))
            {
                memberFields.Add(member, ConversationsField, OblivionPspTalkFieldList.Bounded(ConversationsField,
                    conversationField.Text("conversation resource", "conversation resources", "conversation",
                        "conversations", conversationOver.GetValueOrDefault(member)), budget, out _));
            }

            if (questLines.TryGetValue(member, out var questField))
            {
                memberFields.Add(member, QuestsField, OblivionPspTalkFieldList.Bounded(QuestsField,
                    questField.Text("quest resource", "quest resources", "quest", "quests",
                        questOver.GetValueOrDefault(member)), budget, out _));
            }

            if (notes.TryGetValue(member, out var noteLines))
            {
                memberFields.Add(member, BlockResourcesField,
                    OblivionPspTalkFieldList.Bounded(BlockResourcesField, noteLines, budget, out _));
            }
        }
    }

    private static MemberLines LinesOf(SortedDictionary<int, MemberLines> byMember, int member)
    {
        if (!byMember.TryGetValue(member, out var lines))
        {
            lines = new MemberLines();
            byMember.Add(member, lines);
        }

        return lines;
    }

    private static void AddRefusals(SortedDictionary<int, MemberLines> byMember,
        IReadOnlyList<OblivionPspTalkRefusal> refusals)
    {
        foreach (var refusal in refusals)
        {
            var lines = LinesOf(byMember, refusal.Payload.MemberIndex);
            lines.Resources++;
            lines.Refused++;
            lines.Add(refusal.Payload.ResourceOrdinal,
                ResourcePrefix(refusal.Payload.ResourceOrdinal) + "not read: " + refusal.Reason);
        }
    }

    private static string ResourcePrefix(int ordinal)
    {
        return string.Create(CultureInfo.InvariantCulture, $"R{ordinal}: ");
    }

    private static string ResourceLine(int ordinal, List<string> names)
    {
        return ResourcePrefix(ordinal) + (names.Count == 0 ? "no record" : string.Join(", ", names)) + ".";
    }

    private static string CopyNote(string editorId, OblivionPspPlace place, OblivionPspPlace? first)
    {
        return first is not null && first != place ? " (" + editorId + " is a copy of " + first.Label + ")" : string.Empty;
    }

    private static OblivionPspPlace? FirstPlaceOf(OblivionPspConversationSet set, OblivionPspPlace place)
    {
        foreach (var entry in set.Entries)
        {
            if (entry.Places.Contains(place))
            {
                return entry.FirstPlace;
            }
        }

        return null;
    }

    private static OblivionPspPlace? FirstPlaceOf(OblivionPspQuestSet set, OblivionPspPlace place)
    {
        foreach (var entry in set.Entries)
        {
            if (entry.Places.Contains(place))
            {
                return entry.FirstPlace;
            }
        }

        return null;
    }

    /// <summary>The lines of one member's Conversations or Quests field while they are gathered.</summary>
    private sealed class MemberLines
    {
        private readonly List<(int Ordinal, int Order, string Line)> _lines = [];

        public int Resources { get; set; }

        public int Records { get; set; }

        public int Refused { get; set; }

        public void Add(int ordinal, string line)
        {
            _lines.Add((ordinal, _lines.Count, line));
        }

        public string[] Text(string resource, string resources, string record, string records,
            List<string>? overBudget)
        {
            var head = OblivionPspTalkWords.Count(Resources, resource, resources) + ", " +
                       OblivionPspTalkWords.Count(Records, record, records) +
                       (Refused > 0 ? string.Create(CultureInfo.InvariantCulture, $", {Refused} refused") : string.Empty) +
                       ".";
            var ordered = _lines.OrderBy(static line => line.Ordinal).ThenBy(static line => line.Order)
                .Select(static line => line.Line);
            var over = overBudget ?? new List<string>();
            return [head, .. ordered, .. over];
        }
    }
}
