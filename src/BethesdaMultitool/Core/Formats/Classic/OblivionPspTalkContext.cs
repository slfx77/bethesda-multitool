using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     What every Oblivion PSP conversation and quest record of one pack needs, built once by
///     <see cref="OblivionPspTalkRecords" />: the read sets, the build label, the budget, the EditorID of every entry, the
///     record at every place, the payload of every read resource, the equal texts and CONV links by place
///     (docs/formats/reference/oblivion-psp.md, the conversation and quest records). The resources are little-endian;
///     nothing here reads bytes. Every join is a dictionary built once.
/// </summary>
internal sealed class OblivionPspTalkContext
{
    private static readonly IReadOnlyList<OblivionPspTextOccurrence> NoOccurrences = [];
    private static readonly IReadOnlyList<OblivionPspConvLink> NoLinks = [];

    private readonly Dictionary<OblivionPspConversationEntry, string> _conversationIds = new();
    private readonly Dictionary<OblivionPspQuestEntry, string> _questIds = new();
    private readonly Dictionary<OblivionPspPlace, string> _conversationAt = new();
    private readonly Dictionary<OblivionPspPlace, (string EditorId, OblivionPspQuestFamily Family)> _questAt = new();
    private readonly Dictionary<object, OblivionPspBlockPayload> _payloads = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<OblivionPspPlace, List<OblivionPspTextOccurrence>> _occurrences = new();
    private readonly Dictionary<OblivionPspPlace, List<OblivionPspConvLink>> _convLinks = new();
    private readonly Dictionary<(OblivionPspPlace Place, int BlockOffset), bool> _actionOnChoice = new();

    /// <summary>Builds the joins.</summary>
    /// <param name="talk">The pack's conversations and quests.</param>
    /// <param name="buildLabel">The build label, or null.</param>
    /// <param name="budget">The most characters a multi-line field holds.</param>
    /// <param name="conversationEditorIds">The EditorID of each conversation entry, in entry order.</param>
    /// <param name="questEditorIds">The EditorID of each quest entry, in entry order.</param>
    public OblivionPspTalkContext(OblivionPspTalkResources talk, string? buildLabel, int budget,
        IReadOnlyList<string> conversationEditorIds, IReadOnlyList<string> questEditorIds)
    {
        Talk = talk;
        BuildLabel = buildLabel;
        Budget = budget;

        // Bound: the entries and their places, the read resources, the occurrences and links: each once.
        for (var index = 0; index < talk.Conversations.Entries.Count; index++)
        {
            var entry = talk.Conversations.Entries[index];
            _conversationIds[entry] = conversationEditorIds[index];
            foreach (var place in entry.Places)
            {
                _conversationAt.TryAdd(place, conversationEditorIds[index]);
            }
        }

        for (var index = 0; index < talk.Quests.Entries.Count; index++)
        {
            var entry = talk.Quests.Entries[index];
            _questIds[entry] = questEditorIds[index];
            foreach (var place in entry.Places)
            {
                _questAt.TryAdd(place, (questEditorIds[index], entry.Resource.Family));
            }
        }

        foreach (var (payload, resource) in talk.Conversations.Resources)
        {
            _payloads.TryAdd(resource, payload);
            for (var index = 0; index < resource.Conversations.Count; index++)
            {
                var place = new OblivionPspPlace(payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal, index);
                foreach (var state in resource.Conversations[index].States)
                {
                    foreach (var line in state.Lines)
                    {
                        foreach (var action in line.Actions)
                        {
                            _actionOnChoice.TryAdd((place, action.BlockOffset), false);
                        }
                    }

                    foreach (var group in state.Groups)
                    {
                        foreach (var choice in group.Choices)
                        {
                            foreach (var action in choice.Actions)
                            {
                                _actionOnChoice.TryAdd((place, action.BlockOffset), true);
                            }
                        }
                    }
                }
            }
        }

        foreach (var (payload, resource) in talk.Quests.Resources)
        {
            _payloads.TryAdd(resource, payload);
        }

        foreach (var occurrence in talk.Links.Occurrences)
        {
            if (!_occurrences.TryGetValue(occurrence.Place, out var list))
            {
                list = [];
                _occurrences.Add(occurrence.Place, list);
            }

            list.Add(occurrence);
        }

        foreach (var link in talk.Links.ConvLinks)
        {
            if (!_convLinks.TryGetValue(link.Command.Place, out var list))
            {
                list = [];
                _convLinks.Add(link.Command.Place, list);
            }

            list.Add(link);
        }
    }

    /// <summary>The pack's conversations and quests.</summary>
    public OblivionPspTalkResources Talk { get; }

    /// <summary>The build label, or null.</summary>
    public string? BuildLabel { get; }

    /// <summary>The most characters a multi-line field holds.</summary>
    public int Budget { get; }

    /// <summary>Per member index, the sentences that name its records holding a field over the budget.</summary>
    public Dictionary<int, List<string>> OverBudget { get; } = new();

    /// <summary>The EditorID of a conversation entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Its EditorID.</returns>
    public string EditorIdOf(OblivionPspConversationEntry entry)
    {
        return _conversationIds[entry];
    }

    /// <summary>The EditorID of a quest entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Its EditorID.</returns>
    public string EditorIdOf(OblivionPspQuestEntry entry)
    {
        return _questIds[entry];
    }

    /// <summary>The EditorID of the conversation record that holds a place, or null.</summary>
    /// <param name="place">The place.</param>
    /// <returns>The EditorID, or null.</returns>
    public string? ConversationEditorIdAt(OblivionPspPlace place)
    {
        return _conversationAt.TryGetValue(place, out var editorId) ? editorId : null;
    }

    /// <summary>The EditorID and family of the quest record that holds a place, or null.</summary>
    /// <param name="place">The place.</param>
    /// <returns>The EditorID and family, or null.</returns>
    public (string EditorId, OblivionPspQuestFamily Family)? QuestAt(OblivionPspPlace place)
    {
        return _questAt.TryGetValue(place, out var quest) ? quest : null;
    }

    /// <summary>The payload a read resource was read from, or null.</summary>
    /// <param name="resource">A conversation or quest resource of the sets.</param>
    /// <returns>The payload, or null.</returns>
    public OblivionPspBlockPayload? PayloadOf(object resource)
    {
        return _payloads.TryGetValue(resource, out var payload) ? payload : null;
    }

    /// <summary>The texts that can name a message at a place, in pack order.</summary>
    /// <param name="place">The place.</param>
    /// <returns>The occurrences.</returns>
    public IReadOnlyList<OblivionPspTextOccurrence> OccurrencesAt(OblivionPspPlace place)
    {
        return _occurrences.TryGetValue(place, out var list) ? list : NoOccurrences;
    }

    /// <summary>The CONV Actions at a place, with the choices filed under their tags.</summary>
    /// <param name="place">The place.</param>
    /// <returns>The links.</returns>
    public IReadOnlyList<OblivionPspConvLink> ConvLinksAt(OblivionPspPlace place)
    {
        return _convLinks.TryGetValue(place, out var list) ? list : NoLinks;
    }

    /// <summary>Whether the Action at a place and block offset belongs to a choice (true), a line (false), or neither (null).</summary>
    /// <param name="place">The conversation's place.</param>
    /// <param name="blockOffset">The Action's block offset.</param>
    /// <returns>The answer.</returns>
    public bool? ActionOnChoice(OblivionPspPlace place, int blockOffset)
    {
        return _actionOnChoice.TryGetValue((place, blockOffset), out var onChoice) ? onChoice : null;
    }

    /// <summary>Notes that a record of a member holds fields over the budget.</summary>
    /// <param name="memberIndex">The member of the record's first place.</param>
    /// <param name="editorId">The record's EditorID.</param>
    /// <param name="fields">The fields over the budget.</param>
    public void NoteOverBudget(int memberIndex, string editorId, List<string> fields)
    {
        if (fields.Count == 0)
        {
            return;
        }

        var sentence = string.Create(CultureInfo.InvariantCulture,
            $"The record {editorId} holds fields over their budget of {Budget:N0} characters: {string.Join(", ", fields)}.");
        if (!OverBudget.TryGetValue(memberIndex, out var list))
        {
            list = [];
            OverBudget[memberIndex] = list;
        }

        list.Add(sentence);
    }
}
