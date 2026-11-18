namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The three layout families of an Oblivion PSP <c>rwID_CONVERSATION</c> resource, each named by the length of its
///     type header (the target of the fixup pair at block offset 0), never by a build's date. Every word is little-endian.
/// </summary>
/// <remarks>
///     Measured (the conversation layout study of 2026-11-17, its check runs on the five builds that hold these resources;
///     docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and quest resources"): every conversation
///     resource of 2006-11-21 is <see cref="H28" />, every one of 2007-1-11, 2007-1-31 and 2007-2-1 is <see cref="H1C" />,
///     every one of 2007-4-27 is <see cref="H24" />; the 2006-6-9 pack holds none. The record and field names (State,
///     Block, Line, Choice group, Choice, Action, target, next, tag) are the study's, not names read anywhere.
/// </remarks>
internal enum OblivionPspConversationFamily
{
    /// <summary>
    ///     A 0x28-byte type header: five array pointers and five u32 counts. 44-byte Conversations, 20-byte States,
    ///     140-byte Lines, 148-byte Choices, the action text inline in the Line and Choice; no element numbers, no status
    ///     bytes, no Line target.
    /// </summary>
    H28,

    /// <summary>
    ///     A 0x1C-byte type header: five array pointers and five count bytes. 52-byte Conversations with status bytes,
    ///     20-byte States, 140-byte Lines and Choices (one record shape), the action text inline.
    /// </summary>
    H1C,

    /// <summary>
    ///     A 0x24-byte type header: seven array pointers and six count bytes. 52-byte Conversations, 24-byte States, 8-byte
    ///     Blocks, 44-byte Lines, 80-byte Choices with an owner pointer and a tag, 64-byte Action records.
    /// </summary>
    H24
}
