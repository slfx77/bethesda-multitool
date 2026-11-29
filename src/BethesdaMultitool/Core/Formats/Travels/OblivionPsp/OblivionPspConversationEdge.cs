namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One stored edge of an Oblivion PSP conversation (the resources are little-endian): from a State, by a Line target,
///     a Choice target or a next, to the State the family's rule names (<see cref="OblivionPspConversationEdgeKind" />).
///     The stored byte is kept as stored; the end is computed, never stored.
/// </summary>
/// <param name="FromState">The index of the State the edge leaves (stored order).</param>
/// <param name="Kind">The kind of the edge.</param>
/// <param name="Position">
///     The Line's index among its State's Lines, or the Choice's position among its State's Choices over its groups
///     (from 0); -1 for a next.
/// </param>
/// <param name="Stored">The target or next byte as stored, 255 included.</param>
/// <param name="ToState">The index of the State the edge names, or -1 when it names none.</param>
internal readonly record struct OblivionPspConversationEdge(
    int FromState,
    OblivionPspConversationEdgeKind Kind,
    int Position,
    byte Stored,
    int ToState)
{
    /// <summary>
    ///     Whether the stored byte is not 255 and still names no State: a number no State holds (H1C, H24) or an index at
    ///     or past the State count (an H28 Choice). Never true for <see cref="OblivionPspConversationEdgeKind.ChoiceTargetAsNumber" />.
    /// </summary>
    public bool NamesNoState => Kind != OblivionPspConversationEdgeKind.ChoiceTargetAsNumber &&
                                Stored != OblivionPspConversation.NoState && ToState < 0;
}
