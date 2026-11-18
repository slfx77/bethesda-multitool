namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One <c>rwID_CONVERSATION</c> resource of an Oblivion PSP pack as <see cref="OblivionPspConversationReader" /> read
///     it: its family, its container, its Conversations in stored order and the reader's findings. The target helpers
///     apply the family's rule for which State a stored target or next names, computed and never stored.
/// </summary>
/// <remarks>
///     <para>
///         Read by both readers of the program reading: a next is a State NUMBER in every family (rule 4: 2006-11-21,
///         2007-1-31, 2007-4-27); a Line target is a number (rule 3: 2007-1-31, 2007-4-27; 2006-11-21 has none); a Choice
///         target is a number in 2007-1-31 and 2007-4-27 (rule 3) and the INDEX of a State in 2006-11-21 (rule 5); a
///         number names the FIRST State in stored order that holds it, and 255 names none (rule 2). Not read for 2007-1-11
///         and 2007-2-1.
///     </para>
///     <para>
///         Inferred: each build's program reads its own family only, so the index rule goes with the family
///         (<see cref="OblivionPspConversationFamily.H28" />, the 2006-11-21 family) and never with a date; the helpers of
///         the two later families apply the number rule.
///     </para>
/// </remarks>
internal sealed class OblivionPspConversationResource
{
    /// <summary>Holds a read resource.</summary>
    /// <param name="family">The family the type header names.</param>
    /// <param name="container">The block container the resource was read from.</param>
    /// <param name="conversations">The Conversations in stored order.</param>
    /// <param name="findings">The value findings and content notes, in walking order.</param>
    internal OblivionPspConversationResource(OblivionPspConversationFamily family, OblivionPspBlockResource container,
        IReadOnlyList<OblivionPspConversation> conversations, IReadOnlyList<OblivionPspFinding> findings)
    {
        Family = family;
        Container = container;
        Conversations = conversations;
        Findings = findings;
    }

    /// <summary>The family the type header names.</summary>
    public OblivionPspConversationFamily Family { get; }

    /// <summary>The block container: every record's block offset counts from its block's first byte.</summary>
    public OblivionPspBlockResource Container { get; }

    /// <summary>The Conversations in stored order.</summary>
    public IReadOnlyList<OblivionPspConversation> Conversations { get; }

    /// <summary>
    ///     The reader's value findings (a stored value outside its measured domain: read and shown) and content notes (an
    ///     authored oddity measured in retail: a State number stored more than once, a stored start of 255, a Choice target
    ///     of 255, an H28 Choice target whose State holds another number), in walking order.
    /// </summary>
    public IReadOnlyList<OblivionPspFinding> Findings { get; }

    /// <summary>Whether a Choice target is a State index (H28) rather than a State number (rule 5).</summary>
    public bool ChoiceTargetIsIndex => Family == OblivionPspConversationFamily.H28;

    /// <summary>
    ///     The States a Choice's target names: H28, the State at that index when it is below the State count (rule 5); H1C
    ///     and H24, every State of that number (rule 3); none for 255.
    /// </summary>
    /// <param name="conversation">The Choice's conversation.</param>
    /// <param name="choice">The Choice.</param>
    /// <returns>Indexes into the conversation's States, in stored order.</returns>
    /// <exception cref="ArgumentException">The conversation is not one of this resource's.</exception>
    public IReadOnlyList<int> StatesNamedByChoice(OblivionPspConversation conversation,
        OblivionPspConversationChoice choice)
    {
        RequireOwn(conversation);
        ArgumentNullException.ThrowIfNull(choice);
        if (!ChoiceTargetIsIndex)
        {
            return conversation.StateIndexesWithNumber(choice.Target);
        }

        var named = new List<int>(1);
        if (choice.Target != OblivionPspConversation.NoState && choice.Target < conversation.States.Count)
        {
            named.Add(choice.Target);
        }

        return named;
    }

    /// <summary>
    ///     The State a Choice's target moves to: H28, the State at that index (rule 5); H1C and H24, the first State of
    ///     that number (rules 2 and 3); -1 for 255 or a target that names no State.
    /// </summary>
    /// <param name="conversation">The Choice's conversation.</param>
    /// <param name="choice">The Choice.</param>
    /// <returns>An index into the conversation's States, or -1.</returns>
    /// <exception cref="ArgumentException">The conversation is not one of this resource's.</exception>
    public int StateUsedByChoice(OblivionPspConversation conversation, OblivionPspConversationChoice choice)
    {
        RequireOwn(conversation);
        ArgumentNullException.ThrowIfNull(choice);
        if (!ChoiceTargetIsIndex)
        {
            return conversation.FirstStateIndexWithNumber(choice.Target);
        }

        return choice.Target != OblivionPspConversation.NoState && choice.Target < conversation.States.Count
            ? choice.Target
            : -1;
    }

    /// <summary>The States a Line's target names (H1C, H24: every State of that number, rule 3); none in H28 and for 255.</summary>
    /// <param name="conversation">The Line's conversation.</param>
    /// <param name="line">The Line.</param>
    /// <returns>Indexes into the conversation's States, in stored order.</returns>
    /// <exception cref="ArgumentException">The conversation is not one of this resource's.</exception>
    public IReadOnlyList<int> StatesNamedByLine(OblivionPspConversation conversation, OblivionPspConversationLine line)
    {
        RequireOwn(conversation);
        ArgumentNullException.ThrowIfNull(line);
        return line.Target is byte target ? conversation.StateIndexesWithNumber(target) : new List<int>();
    }

    /// <summary>The State a Line's target moves to (the first State of that number, rules 2 and 3); -1 in H28, for 255 or for none.</summary>
    /// <param name="conversation">The Line's conversation.</param>
    /// <param name="line">The Line.</param>
    /// <returns>An index into the conversation's States, or -1.</returns>
    /// <exception cref="ArgumentException">The conversation is not one of this resource's.</exception>
    public int StateUsedByLine(OblivionPspConversation conversation, OblivionPspConversationLine line)
    {
        RequireOwn(conversation);
        ArgumentNullException.ThrowIfNull(line);
        return line.Target is byte target ? conversation.FirstStateIndexWithNumber(target) : -1;
    }

    /// <summary>The States a State's next names: every State of that number in every family (rule 4); none for 255.</summary>
    /// <param name="conversation">The State's conversation.</param>
    /// <param name="state">The State.</param>
    /// <returns>Indexes into the conversation's States, in stored order.</returns>
    /// <exception cref="ArgumentException">The conversation is not one of this resource's.</exception>
    public IReadOnlyList<int> StatesNamedByNext(OblivionPspConversation conversation, OblivionPspConversationState state)
    {
        RequireOwn(conversation);
        ArgumentNullException.ThrowIfNull(state);
        return conversation.StateIndexesWithNumber(state.Next);
    }

    /// <summary>The State a State's next makes current: the first State of that number (rules 2 and 4); -1 for 255 or for none.</summary>
    /// <param name="conversation">The State's conversation.</param>
    /// <param name="state">The State.</param>
    /// <returns>An index into the conversation's States, or -1.</returns>
    /// <exception cref="ArgumentException">The conversation is not one of this resource's.</exception>
    public int StateUsedByNext(OblivionPspConversation conversation, OblivionPspConversationState state)
    {
        RequireOwn(conversation);
        ArgumentNullException.ThrowIfNull(state);
        return conversation.FirstStateIndexWithNumber(state.Next);
    }

    /// <summary>Refuses a conversation that is not this resource's own (its family decides how targets read).</summary>
    private void RequireOwn(OblivionPspConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        if (conversation.Index < 0 || conversation.Index >= Conversations.Count
            || !ReferenceEquals(Conversations[conversation.Index], conversation))
        {
            throw new ArgumentException("The conversation is not one of this resource's.", nameof(conversation));
        }
    }
}
