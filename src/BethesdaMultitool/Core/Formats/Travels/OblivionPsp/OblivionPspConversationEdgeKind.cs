namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The kinds of stored edge of an Oblivion PSP conversation (the resources are little-endian), as
///     <see cref="OblivionPspConversationGraph" /> follows them (docs/formats/reference/oblivion-psp.md, the conversation
///     and quest records). "Line", "target", "Choice" and "next" are the layout study's words for stored values.
/// </summary>
/// <remarks>
///     The rules are those of the program reading, with their marks; none is read for 2007-1-11 and 2007-2-1.
/// </remarks>
internal enum OblivionPspConversationEdgeKind
{
    /// <summary>
    ///     A Line's target (H1C, H24; an H28 Line stores none): the first State of that number (rules 2 and 3, read by both
    ///     readers for 2007-1-31 and 2007-4-27); 255 ends nothing.
    /// </summary>
    LineTarget,

    /// <summary>
    ///     A Choice's target by the family's rule: in H1C and H24 the first State of that number (rules 2 and 3, read by
    ///     both readers for 2007-1-31 and 2007-4-27); in H28 the State at that index (rule 5, read by both readers for
    ///     2006-11-21); 255 ends nothing.
    /// </summary>
    ChoiceTarget,

    /// <summary>
    ///     H28 only, beside every <see cref="ChoiceTarget" /> other than 255: the first State of the target's number. Rule
    ///     5 (read by both readers for 2006-11-21) stores the target as the current number, and a talk opens in the first
    ///     State of the current number (rule 2, read by both readers); that the next talk can open there is Inferred from
    ///     the two.
    /// </summary>
    ChoiceTargetAsNumber,

    /// <summary>
    ///     A State's next: the first State of that number, which becomes current when a talk ends in the State (rules 2
    ///     and 4, read by both readers for 2006-11-21, 2007-1-31 and 2007-4-27); 255 ends nothing.
    /// </summary>
    Next
}
