namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Conversation record of an Oblivion PSP <c>rwID_CONVERSATION</c> resource (little-endian), with its States in
///     stored order. Every value is as stored; nothing is derived or renumbered.
/// </summary>
/// <remarks>
///     <para>
///         Measured (the conversation layout study of 2026-11-17; docs/formats/reference/oblivion-psp.md, "Oblivion PSP:
///         conversation and quest resources"): +0x04 is the add fold of the name (h = h x 33 + byte, then the top bit
///         cleared) on every retail resource; State numbers are not indexes and one conversation per later build stores
///         a number twice; the byte at +0x28 is 255 in two places of each later build.
///     </para>
///     <para>
///         Read by both readers of the program reading (rule 2 of its verified rules; read for 2006-11-21, 2007-1-31 and
///         2007-4-27): the byte at +0x28 is the conversation's current State, its file value the start; the State used
///         is the FIRST State in array order with that number, and 255 or a number no State has gives none
///         (<see cref="FirstStateIndexWithNumber" />). For 2007-1-11 and 2007-2-1 that is not read.
///     </para>
/// </remarks>
/// <param name="Index">The record's index in the resource's Conversation array.</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Name">The name at +0x08: the bytes before the first 0x00 of its 32, Latin-1.</param>
/// <param name="NameTerminated">Whether the 32 name bytes hold a 0x00 (false is a value finding).</param>
/// <param name="StoredHash">The u32 at +0x04 as stored.</param>
/// <param name="StoredStart">The byte at +0x28 as stored (255 included).</param>
/// <param name="StateCount">The byte at +0x29: the number of States.</param>
/// <param name="ElementCount">The byte at +0x30 (H1C, H24): the records numbered from this one; null in H28.</param>
/// <param name="StatusBytes">The ceil(n / 4) status bytes the pointer at +0x2C names (H1C, H24); null in H28.</param>
/// <param name="States">The States in stored order.</param>
internal sealed record OblivionPspConversation(
    int Index,
    int BlockOffset,
    string Name,
    bool NameTerminated,
    uint StoredHash,
    byte StoredStart,
    byte StateCount,
    byte? ElementCount,
    ReadOnlyMemory<byte>? StatusBytes,
    IReadOnlyList<OblivionPspConversationState> States)
{
    /// <summary>The stored number that names no State: 255.</summary>
    public const byte NoState = 0xFF;

    /// <summary>
    ///     The index of the first State in stored order whose number is <paramref name="number" />, or -1 when none is
    ///     (255 always gives -1). Rule 2 (Read by both, for 2006-11-21, 2007-1-31 and 2007-4-27): the State the game uses
    ///     for a number; not read for 2007-1-11 and 2007-2-1.
    /// </summary>
    /// <param name="number">A stored start, next or target number.</param>
    /// <returns>The index into <see cref="States" />, or -1.</returns>
    public int FirstStateIndexWithNumber(byte number)
    {
        if (number == NoState)
        {
            return -1;
        }

        for (var index = 0; index < States.Count; index++)
        {
            if (States[index].Number == number)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Every State whose number is <paramref name="number" />, in stored order; empty for 255.</summary>
    /// <param name="number">A stored start, next or target number.</param>
    /// <returns>The indexes into <see cref="States" />.</returns>
    public IReadOnlyList<int> StateIndexesWithNumber(byte number)
    {
        var indexes = new List<int>();
        if (number == NoState)
        {
            return indexes;
        }

        for (var index = 0; index < States.Count; index++)
        {
            if (States[index].Number == number)
            {
                indexes.Add(index);
            }
        }

        return indexes;
    }
}
