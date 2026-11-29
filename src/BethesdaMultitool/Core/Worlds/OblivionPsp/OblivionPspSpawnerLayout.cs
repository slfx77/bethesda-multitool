namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One layout of the <c>CGenericSpawner</c> commands of a placed Oblivion PSP spawner: the family key (the command
///     count and the anchors) and the indices BMT names, each with its kind. Little-endian, as every entity command.
/// </summary>
/// <remarks>
///     The names are BMT's labels on stored positions (the template, the conversation name, the start message, the
///     listener slots, the fixed messages, the despawn message, the behavior name, the effect name). Every one of SPAWN_G36's is
///     character data in the 2007-1-31 program (read by both readers, rule Q10); the 2007-4-27 program reads the conversation and the slots
///     the same way (rule Q1b). A family is recognized from the data only (<see cref="OblivionPspSpawnerLayouts.Match" />),
///     never from a build label.
/// </remarks>
/// <param name="Family">The layout's name (<c>SPAWN_G36</c>).</param>
/// <param name="CommandCount">The number of <c>CGenericSpawner</c> commands, indices 0 to count - 1.</param>
/// <param name="Anchors">The values every spawner of the family holds.</param>
/// <param name="TemplateIndex">The index of the template text (a pack member name).</param>
/// <param name="ConversationIndex">The index of the conversation name, or null.</param>
/// <param name="StartMessageIndex">The index of the start message, or null.</param>
/// <param name="FirstListenerIndex">The first listener slot, or null.</param>
/// <param name="ListenerCount">The number of listener slots from <paramref name="FirstListenerIndex" />.</param>
/// <param name="FirstFixedMessageIndex">The first fixed message, or null.</param>
/// <param name="FixedMessageCount">The number of fixed messages from <paramref name="FirstFixedMessageIndex" />.</param>
/// <param name="DespawnMessageIndex">The index of the despawn message, or null.</param>
/// <param name="BehaviourNameIndex">The index of the behavior name, or null.</param>
/// <param name="EffectNameIndex">The index of the effect name, or null.</param>
/// <param name="WordIndices">The indices read as words (the anchors that hold words).</param>
internal sealed record OblivionPspSpawnerLayout(
    string Family,
    int CommandCount,
    IReadOnlyList<OblivionPspSpawnerAnchor> Anchors,
    int TemplateIndex,
    int? ConversationIndex,
    int? StartMessageIndex,
    int? FirstListenerIndex,
    int ListenerCount,
    int? FirstFixedMessageIndex,
    int FixedMessageCount,
    int? DespawnMessageIndex,
    int? BehaviourNameIndex,
    int? EffectNameIndex,
    IReadOnlyList<int> WordIndices)
{
    /// <summary>Whether the layout names <paramref name="index" /> as a text.</summary>
    /// <param name="index">The command index.</param>
    /// <returns>True for the template, conversation, start, listener, fixed, despawn, behavior and effect indices.</returns>
    public bool IsTextIndex(int index)
    {
        return index == TemplateIndex || index == ConversationIndex || index == StartMessageIndex ||
               index == DespawnMessageIndex || index == BehaviourNameIndex || index == EffectNameIndex ||
               InRange(index, FirstListenerIndex, ListenerCount) ||
               InRange(index, FirstFixedMessageIndex, FixedMessageCount);
    }

    /// <summary>Whether the layout names <paramref name="index" /> as a word.</summary>
    /// <param name="index">The command index.</param>
    /// <returns>True for the word indices.</returns>
    public bool IsWordIndex(int index)
    {
        return WordIndices.Contains(index);
    }

    /// <summary>Whether a word index is a float anchor (<see cref="OblivionPspSpawnerLayouts.FiveWord" />).</summary>
    /// <param name="index">The command index.</param>
    /// <returns>True when an anchor at that index holds the stored 5.0.</returns>
    public bool IsSingleIndex(int index)
    {
        foreach (var anchor in Anchors)
        {
            if (anchor.Index == index && anchor.Kind == OblivionPspCommandKind.Word &&
                anchor.Word == OblivionPspSpawnerLayouts.FiveWord)
            {
                return true;
            }
        }

        return false;
    }

    private static bool InRange(int index, int? first, int count)
    {
        return first is { } start && index >= start && index < start + count;
    }
}
