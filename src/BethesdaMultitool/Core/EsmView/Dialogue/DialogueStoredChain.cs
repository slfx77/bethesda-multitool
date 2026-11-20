using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A step's shown responses in the SOURCE's order (one plugin: stored; Morrowind: the merged or chain order), as
///     the filters give them (DialogueViewerHelper.FilterInfoChain). Every reader of the stored place takes this type:
///     the header (<see cref="DialogueHeaderFacts" />), the footer (<see cref="DialogueFooterFacts" />) and every plan
///     (<see cref="DialogueStoryChain.Arrange" /> accepts nothing else, so a story order is never arranged again:
///     DIALOGUE-STORY-ORDER M1). It holds its own copy: the list it was made from (often the topic's own InfoChain) is
///     never changed through it. It also knows each response's place in its topic's WHOLE chain, counted before any
///     filter and before a Morrowind Choice step's split, and the whole chain's count: the Details line names that
///     place ("13th of 16 in the file."; second fix list A1), never a place among the shown rows only.
/// </summary>
internal sealed class DialogueStoredChain
{
    /// <summary>No responses.</summary>
    internal static readonly DialogueStoredChain Empty = new([]);

    private readonly InfoDialogueNode[] _nodes;
    private readonly int[]? _wholePlaces;

    /// <summary>
    ///     A copy of <paramref name="nodes" />, in their order, which ARE their topic's whole chain (each one's place
    ///     in the topic is its place here): for a topic shown unfiltered, and for tests.
    /// </summary>
    internal DialogueStoredChain(IEnumerable<InfoDialogueNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        _nodes = [.. nodes];
        _wholePlaces = [.. Enumerable.Range(1, _nodes.Length)];
        WholeCount = _nodes.Length;
    }

    /// <summary>
    ///     A copy of <paramref name="nodes" /> (the step's shown responses, filtered) of <paramref name="topic" />,
    ///     with each one's place in <paramref name="whole" />, the topic's whole chain. Without the whole chain, or
    ///     when a shown response is not in it, no place is known and no Details line is drawn.
    /// </summary>
    internal DialogueStoredChain(IEnumerable<InfoDialogueNode> nodes, TopicDialogueNode? topic,
        IReadOnlyList<InfoDialogueNode>? whole)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        _nodes = [.. nodes];
        Topic = topic;
        if (whole is null)
        {
            return;
        }

        var placeOf = new Dictionary<uint, int>(whole.Count);
        for (var i = 0; i < whole.Count; i++)
        {
            placeOf.TryAdd(whole[i].Info.FormId, i + 1);
        }

        var places = new int[_nodes.Length];
        for (var i = 0; i < _nodes.Length; i++)
        {
            if (!placeOf.TryGetValue(_nodes[i].Info.FormId, out places[i]))
            {
                return;
            }
        }

        _wholePlaces = places;
        WholeCount = whole.Count;
    }

    /// <summary>The responses in the source's order.</summary>
    internal IReadOnlyList<InfoDialogueNode> Nodes => _nodes;

    /// <summary>The number of responses.</summary>
    internal int Count => _nodes.Length;

    /// <summary>The topic (or Morrowind Choice step) the responses were shown under, or null when not given.</summary>
    internal TopicDialogueNode? Topic { get; }

    /// <summary>The count of the topic's whole chain, or null when the places are not known.</summary>
    internal int? WholeCount { get; }

    /// <summary>
    ///     The place of the response at <paramref name="index" /> (its place in this chain, 0 for the first) in the
    ///     topic's whole chain, 1 for the first; null when the places are not known.
    /// </summary>
    internal int? WholePlaceOf(int index) => _wholePlaces?[index];

    /// <summary>Whether <paramref name="node" /> is one of the responses (record equality, as List.Contains).</summary>
    internal bool Contains(InfoDialogueNode node) => Array.IndexOf(_nodes, node) >= 0;

    /// <summary>A new list of the responses in the source's order (for the helpers that take a List).</summary>
    internal List<InfoDialogueNode> ToList() => [.. _nodes];

    /// <summary>
    ///     The whole chain the Details line counts places in for <paramref name="topic" /> (second fix list A1): the
    ///     topic's own InfoChain; for a Morrowind Choice step (its id from FirstChoiceStepFormId on) the chain of the
    ///     topic its lines belong to (the step's lines are that topic's: Tes3DialogueTreeBuilder.NewStep), found by
    ///     name in <paramref name="tes3" />; null when that topic is not found (no line is drawn then).
    /// </summary>
    internal static IReadOnlyList<InfoDialogueNode>? WholeChainOf(TopicDialogueNode topic, Tes3DialogueView? tes3)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (tes3 is null || topic.TopicFormId < Tes3DialogueTreeBuilder.FirstChoiceStepFormId)
        {
            return topic.InfoChain;
        }

        return tes3.FindTopic(topic.TopicName)?.InfoChain;
    }
}
