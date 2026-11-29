namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The equal texts of one Oblivion PSP pack's conversations and quests: every stored text that can name a message, at
///     every place (copies included), and which of them are equal. Equality is ordinal on the WHOLE stored text (the bytes
///     before the first 0x00): no prefix, no case folding, no trimming of anything but the buffer's fill. Little-endian
///     data; nothing here reads bytes.
/// </summary>
/// <remarks>
///     <para>
///         The texts, in pack order (the conversation payloads, then the quest payloads; within a conversation each
///         State's Lines and their Actions, then its Choices, each Choice's Actions before its tag; within a quest the
///         strings at +0xC0, +0xC4 and +0xC8, then each Stage's string at +0x0C and each of its Objectives' strings at
///         +0x04 to +0x14): every Action text (an empty H24 Action text included, as stored), every H24 Choice tag that is
///         not empty, and every quest pool string that a pointer names.
///     </para>
///     <para>
///         Two kinds of link. <see cref="EqualTexts" />: an Action text and an equal quest string (+0xC0, +0xC4, +0xC8, a
///         Stage's +0x0C, an Objective's +0x04 to +0x14), both ways. Read (the program reading, rule 10, Read by both,
///         2007-1-31 and 2007-4-27): an Action's text is the message sent when its Line is confirmed or its Choice picked;
///         rule 14 (Read by both, 2007-1-31; Read by one, 2007-4-27): a quest of status 0 starts when it hears the name
///         at +0xC8; rule 15 (Read by both, 2007-1-31): an Objective listens for its strings at +0x08 and +0x10. An equal text is a fact of the data; for
///         a build those rules are not read on it says nothing about play. <see cref="ConvLinks" />: each CONV Action and
///         the Choice tags filed under its tag (rule 11, 2007-4-27; <see cref="OblivionPspConvLink" />).
///     </para>
///     <para>
///         Measured (the conversation layout study's message census of 2026-11-17, distinct Action texts and Choice tags):
///         12 and 0 in 2006-11-21, 29 and 0 in 2007-1-11, 2007-1-31 and 2007-2-1, 66 and 24 in 2007-4-27.
///     </para>
/// </remarks>
internal sealed class OblivionPspTextLinks
{
    private static readonly IReadOnlyList<OblivionPspTextOccurrence> NoOccurrences = [];

    private readonly Dictionary<string, List<OblivionPspTextOccurrence>> _byText;

    private OblivionPspTextLinks(IReadOnlyList<OblivionPspTextOccurrence> occurrences,
        Dictionary<string, List<OblivionPspTextOccurrence>> byText, IReadOnlyList<OblivionPspConvLink> convLinks)
    {
        Occurrences = occurrences;
        _byText = byText;
        ConvLinks = convLinks;
    }

    /// <summary>Every stored text that can name a message, at every place, in pack order (see the type remarks).</summary>
    public IReadOnlyList<OblivionPspTextOccurrence> Occurrences { get; }

    /// <summary>Every CONV Action at every place, in pack order, with the Choice tags filed under its tag.</summary>
    /// <remarks>
    ///     A goal's string at +0x0C that reads as a CONV command is not linked (Measured: three in 2007-4-27): that a goal
    ///     sends its +0x0C name is rule 15, Read by both for 2007-1-31 only.
    /// </remarks>
    public IReadOnlyList<OblivionPspConvLink> ConvLinks { get; }

    /// <summary>Whether a role is a quest's string (+0xC0, +0xC4, +0xC8, a Stage's +0x0C, an Objective's +0x04 to +0x14).</summary>
    /// <param name="role">The role.</param>
    /// <returns>True for a quest role.</returns>
    public static bool IsQuestRole(OblivionPspTextRole role)
    {
        return role is OblivionPspTextRole.QuestNameAtC0 or OblivionPspTextRole.QuestNameAtC4
            or OblivionPspTextRole.QuestNameAtC8 or OblivionPspTextRole.StageName or OblivionPspTextRole.ObjectiveAt04
            or OblivionPspTextRole.ObjectiveAt08 or OblivionPspTextRole.ObjectiveAt0C
            or OblivionPspTextRole.ObjectiveAt10 or OblivionPspTextRole.ObjectiveAt14;
    }

    /// <summary>Every occurrence of exactly this text, in pack order; empty when none.</summary>
    /// <param name="text">The text, compared ordinally.</param>
    /// <returns>The occurrences.</returns>
    public IReadOnlyList<OblivionPspTextOccurrence> WithText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return _byText.TryGetValue(text, out var all) ? all.AsReadOnly() : NoOccurrences;
    }

    /// <summary>
    ///     The occurrences whose text equals this one's and that sit on the other side of the Action and quest pairing: for
    ///     an Action, the equal quest strings; for a quest string, the equal Action texts; for a Choice tag, none (see
    ///     <see cref="ConvLinks" />). In pack order.
    /// </summary>
    /// <param name="occurrence">One of <see cref="Occurrences" />.</param>
    /// <returns>The linked occurrences.</returns>
    public IReadOnlyList<OblivionPspTextOccurrence> EqualTexts(OblivionPspTextOccurrence occurrence)
    {
        ArgumentNullException.ThrowIfNull(occurrence);
        if (!_byText.TryGetValue(occurrence.Text, out var all))
        {
            return NoOccurrences;
        }

        var linked = new List<OblivionPspTextOccurrence>();
        foreach (var other in all)
        {
            if (IsPartner(occurrence.Role, other.Role))
            {
                linked.Add(other);
            }
        }

        return linked.AsReadOnly();
    }

    /// <summary>Gathers the texts of the read resources of both sets (see the type remarks).</summary>
    /// <param name="conversations">The pack's conversations.</param>
    /// <param name="quests">The pack's quests.</param>
    /// <returns>The links.</returns>
    internal static OblivionPspTextLinks Build(OblivionPspConversationSet conversations, OblivionPspQuestSet quests)
    {
        ArgumentNullException.ThrowIfNull(conversations);
        ArgumentNullException.ThrowIfNull(quests);
        var occurrences = new List<OblivionPspTextOccurrence>();

        // Bound: every record of every read resource, once.
        foreach (var (payload, resource) in conversations.Resources)
        {
            var layout = OblivionPspConversationLayout.For(resource.Family);
            for (var index = 0; index < resource.Conversations.Count; index++)
            {
                var conversation = resource.Conversations[index];
                var place = new OblivionPspPlace(payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal, index);
                AddConversation(occurrences, conversation, place, layout);
            }
        }

        foreach (var (payload, resource) in quests.Resources)
        {
            for (var index = 0; index < resource.Quests.Count; index++)
            {
                var place = new OblivionPspPlace(payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal, index);
                AddQuest(occurrences, resource.Quests[index], place);
            }
        }

        var byText = new Dictionary<string, List<OblivionPspTextOccurrence>>(StringComparer.Ordinal);
        var filed = new Dictionary<string, List<OblivionPspTextOccurrence>>(StringComparer.Ordinal);
        foreach (var occurrence in occurrences)
        {
            Add(byText, occurrence.Text, occurrence);
            if (occurrence.Role == OblivionPspTextRole.ChoiceTag && occurrence.FiledTag is string tag)
            {
                Add(filed, tag, occurrence);
            }
        }

        var convLinks = new List<OblivionPspConvLink>();
        foreach (var occurrence in occurrences)
        {
            if (occurrence.Role != OblivionPspTextRole.Action || occurrence.ConvCommand is not { } command)
            {
                continue;
            }

            IReadOnlyList<OblivionPspTextOccurrence> choices = NoOccurrences;
            if (filed.TryGetValue(command.Tag, out var under))
            {
                choices = under.AsReadOnly();
            }

            convLinks.Add(new OblivionPspConvLink(occurrence, command, choices));
        }

        return new OblivionPspTextLinks(occurrences.AsReadOnly(), byText, convLinks.AsReadOnly());
    }

    private static bool IsPartner(OblivionPspTextRole role, OblivionPspTextRole other)
    {
        return (role == OblivionPspTextRole.Action && IsQuestRole(other))
            || (IsQuestRole(role) && other == OblivionPspTextRole.Action);
    }

    private static void Add(Dictionary<string, List<OblivionPspTextOccurrence>> index, string text,
        OblivionPspTextOccurrence occurrence)
    {
        if (!index.TryGetValue(text, out var list))
        {
            list = [];
            index.Add(text, list);
        }

        list.Add(occurrence);
    }

    private static void AddConversation(List<OblivionPspTextOccurrence> occurrences,
        OblivionPspConversation conversation, OblivionPspPlace place, OblivionPspConversationLayout layout)
    {
        var name = conversation.Name;
        foreach (var state in conversation.States)
        {
            foreach (var line in state.Lines)
            {
                AddActions(occurrences, line.Actions, place, name);
            }

            foreach (var group in state.Groups)
            {
                foreach (var choice in group.Choices)
                {
                    AddActions(occurrences, choice.Actions, place, name);
                    if (!string.IsNullOrEmpty(choice.Tag))
                    {
                        occurrences.Add(new OblivionPspTextOccurrence(choice.Tag, OblivionPspTextRole.ChoiceTag, place,
                            name, choice.BlockOffset + layout.ChoiceTag, choice.FiledTag, null));
                    }
                }
            }
        }
    }

    private static void AddActions(List<OblivionPspTextOccurrence> occurrences,
        IReadOnlyList<OblivionPspConversationAction> actions, OblivionPspPlace place, string name)
    {
        foreach (var action in actions)
        {
            occurrences.Add(new OblivionPspTextOccurrence(action.Text, OblivionPspTextRole.Action, place, name,
                action.BlockOffset, null, action.ConvCommand));
        }
    }

    private static void AddQuest(List<OblivionPspTextOccurrence> occurrences, OblivionPspQuest quest,
        OblivionPspPlace place)
    {
        var name = quest.Name.Name;
        AddString(occurrences, quest.NameAtC0, OblivionPspTextRole.QuestNameAtC0, place, name,
            quest.BlockOffset + OblivionPspQuestLayout.QuestNameAtC0);
        AddString(occurrences, quest.NameAtC4, OblivionPspTextRole.QuestNameAtC4, place, name,
            quest.BlockOffset + OblivionPspQuestLayout.QuestNameAtC4);
        AddString(occurrences, quest.NameAtC8, OblivionPspTextRole.QuestNameAtC8, place, name,
            quest.BlockOffset + OblivionPspQuestLayout.QuestNameAtC8);
        foreach (var stage in quest.Stages)
        {
            AddString(occurrences, stage.Name, OblivionPspTextRole.StageName, place, name,
                stage.BlockOffset + OblivionPspQuestLayout.StageName);
            foreach (var objective in stage.Objectives)
            {
                var at = objective.BlockOffset;
                AddString(occurrences, objective.Parameter, OblivionPspTextRole.ObjectiveAt04, place, name,
                    at + OblivionPspQuestLayout.ObjectiveAt04);
                AddString(occurrences, objective.Trigger, OblivionPspTextRole.ObjectiveAt08, place, name,
                    at + OblivionPspQuestLayout.ObjectiveAt08);
                AddString(occurrences, objective.SentWhenMet, OblivionPspTextRole.ObjectiveAt0C, place, name,
                    at + OblivionPspQuestLayout.ObjectiveAt0C);
                AddString(occurrences, objective.FailTrigger, OblivionPspTextRole.ObjectiveAt10, place, name,
                    at + OblivionPspQuestLayout.ObjectiveAt10);
                AddString(occurrences, objective.SentWhenFailed, OblivionPspTextRole.ObjectiveAt14, place, name,
                    at + OblivionPspQuestLayout.ObjectiveAt14);
            }
        }
    }

    private static void AddString(List<OblivionPspTextOccurrence> occurrences, string? text, OblivionPspTextRole role,
        OblivionPspPlace place, string name, int blockOffset)
    {
        if (text is not null)
        {
            occurrences.Add(new OblivionPspTextOccurrence(text, role, place, name, blockOffset, null, null));
        }
    }
}
