namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The stored edges of one Oblivion PSP conversation (the resources are little-endian) and the States they reach from
///     the State a talk opens in (docs/formats/reference/oblivion-psp.md, the conversation and quest records). Nodes are
///     the States by index in stored order; a number names the first State in stored order that holds it, and 255 names
///     none (rule 2, read by both readers for 2006-11-21, 2007-1-31 and 2007-4-27). Every end comes from the resource's
///     own target helpers (<see cref="OblivionPspConversationResource.StateUsedByLine" />,
///     <see cref="OblivionPspConversationResource.StateUsedByChoice" />,
///     <see cref="OblivionPspConversationResource.StateUsedByNext" />) and the start from
///     <see cref="OblivionPspConversation.FirstStateIndexWithNumber" />; nothing is decoded again. Not read for 2007-1-11
///     and 2007-2-1.
/// </summary>
/// <remarks>
///     <para>
///         The edge set is the union of every stored edge of a reached State: each Line target, each Choice target and the
///         next, whatever path a talk takes. A State it does not reach is reached by no path through stored targets and
///         nexts; whether a path is taken depends on play (rule 3, read by both readers for 2007-1-31 and 2007-4-27).
///     </para>
///     <para>
///         H28 (2006-11-21): a Choice target is the index of a State (rule 5, read by both readers), and the program
///         stores it as the current number; a talk opens in the first State of the current number (rule 2). Both ends are
///         followed (<see cref="OblivionPspConversationEdgeKind.ChoiceTarget" /> and
///         <see cref="OblivionPspConversationEdgeKind.ChoiceTargetAsNumber" />), so a State is left out of
///         <see cref="NotReached" /> whenever either reading reaches it: the list may hold too few States, never one a talk
///         can reach by a stored edge.
///     </para>
///     <para>
///         In 2007-1-31 and 2007-4-27 a message from outside can make any number current (rule 12: read by both readers for
///         2007-1-31, by one for 2007-4-27), so <see cref="NotReached" /> does not say a State is never said.
///     </para>
///     <para>
///         The walk is bounded: each State is marked before it is pushed on an explicit stack of the State count, so it
///         pushes each State at most once and never recurses.
///     </para>
/// </remarks>
internal sealed class OblivionPspConversationGraph
{
    private OblivionPspConversationGraph(OblivionPspConversationFamily family, int startState,
        IReadOnlyList<OblivionPspConversationEdge> edges, IReadOnlyList<bool> reached, IReadOnlyList<int> notReached,
        int edgesNamingNoState)
    {
        Family = family;
        StartState = startState;
        Edges = edges;
        Reached = reached;
        NotReached = notReached;
        EdgesNamingNoState = edgesNamingNoState;
    }

    /// <summary>The family of the conversation's resource, whose rule names each end.</summary>
    public OblivionPspConversationFamily Family { get; }

    /// <summary>The index of the State a talk opens in (the first State of the stored number at +0x28), or -1.</summary>
    public int StartState { get; }

    /// <summary>
    ///     Every stored edge in walking order: per State in stored order its Line targets, then its Choice targets over its
    ///     groups (in H28 each followed by its number end), then its next.
    /// </summary>
    public IReadOnlyList<OblivionPspConversationEdge> Edges { get; }

    /// <summary>Whether each State, by index, is reached from <see cref="StartState" />.</summary>
    public IReadOnlyList<bool> Reached { get; }

    /// <summary>The indexes of the States not reached, ascending.</summary>
    public IReadOnlyList<int> NotReached { get; }

    /// <summary>How many edges store a byte other than 255 that names no State (<see cref="OblivionPspConversationEdge.NamesNoState" />).</summary>
    public int EdgesNamingNoState { get; }

    /// <summary>Builds the graph of one conversation of a resource and walks it from the start.</summary>
    /// <param name="resource">The conversation's resource (its family decides how a Choice target reads).</param>
    /// <param name="conversation">One of the resource's own conversations.</param>
    /// <returns>The graph.</returns>
    /// <exception cref="ArgumentException">The conversation is not one of the resource's.</exception>
    public static OblivionPspConversationGraph Of(OblivionPspConversationResource resource,
        OblivionPspConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(conversation);
        if (conversation.Index < 0 || conversation.Index >= resource.Conversations.Count ||
            !ReferenceEquals(resource.Conversations[conversation.Index], conversation))
        {
            throw new ArgumentException("The conversation is not one of this resource's.", nameof(conversation));
        }

        var states = conversation.States;
        var count = states.Count;
        var addNumberEnd = resource.ChoiceTargetIsIndex;
        var edges = new List<OblivionPspConversationEdge>();
        var firstEdge = new int[count + 1];
        for (var index = 0; index < count; index++)
        {
            firstEdge[index] = edges.Count;
            var state = states[index];
            for (var position = 0; position < state.Lines.Count; position++)
            {
                var line = state.Lines[position];
                if (line.Target is byte target)
                {
                    edges.Add(new OblivionPspConversationEdge(index, OblivionPspConversationEdgeKind.LineTarget, position,
                        target, resource.StateUsedByLine(conversation, line)));
                }
            }

            var choicePosition = 0;
            foreach (var group in state.Groups)
            {
                foreach (var choice in group.Choices)
                {
                    edges.Add(new OblivionPspConversationEdge(index, OblivionPspConversationEdgeKind.ChoiceTarget,
                        choicePosition, choice.Target, resource.StateUsedByChoice(conversation, choice)));
                    if (addNumberEnd && choice.Target != OblivionPspConversation.NoState)
                    {
                        edges.Add(new OblivionPspConversationEdge(index,
                            OblivionPspConversationEdgeKind.ChoiceTargetAsNumber, choicePosition, choice.Target,
                            conversation.FirstStateIndexWithNumber(choice.Target)));
                    }

                    choicePosition++;
                }
            }

            edges.Add(new OblivionPspConversationEdge(index, OblivionPspConversationEdgeKind.Next, -1, state.Next,
                resource.StateUsedByNext(conversation, state)));
        }

        firstEdge[count] = edges.Count;

        var startState = conversation.FirstStateIndexWithNumber(conversation.StoredStart);
        var reached = new bool[count];
        var stack = new int[count];
        var top = 0;
        if (startState >= 0)
        {
            reached[startState] = true;
            stack[top++] = startState;
        }

        while (top > 0)
        {
            var current = stack[--top];
            for (var edgeIndex = firstEdge[current]; edgeIndex < firstEdge[current + 1]; edgeIndex++)
            {
                var to = edges[edgeIndex].ToState;
                if (to >= 0 && !reached[to])
                {
                    reached[to] = true;
                    stack[top++] = to;
                }
            }
        }

        var notReached = new List<int>();
        for (var index = 0; index < count; index++)
        {
            if (!reached[index])
            {
                notReached.Add(index);
            }
        }

        var namingNoState = 0;
        foreach (var edge in edges)
        {
            if (edge.NamesNoState)
            {
                namingNoState++;
            }
        }

        return new OblivionPspConversationGraph(resource.Family, startState, edges.AsReadOnly(),
            Array.AsReadOnly(reached), notReached.AsReadOnly(), namingNoState);
    }
}
