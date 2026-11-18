namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Line record of an Oblivion PSP conversation (little-endian): what the actor says, by string key, with its
///     Actions and, in H1C and H24, its target. "Line", "target" and "Action" are the layout study's words.
/// </summary>
/// <remarks>
///     Measured (the conversation layout study of 2026-11-17; docs/formats/reference/oblivion-psp.md): the key is the add
///     fold of the id name; the target is 255 or a State number. Read by both readers of the program reading (rule 3, for
///     2007-1-31 and 2007-4-27): a target other than 255 moves the talk to that State at once; 2006-11-21 has no Line
///     target; not read for 2007-1-11 and 2007-2-1.
/// </remarks>
/// <param name="IndexInState">The Line's index among its State's Lines.</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Key">The string key at +0x00.</param>
/// <param name="IdName">The id name at +0x04: the bytes before the first 0x00 of its 32, Latin-1.</param>
/// <param name="Target">The target byte (H1C +0x88, H24 +0x29), 255 included; null in H28.</param>
/// <param name="ElementNumber">The element number (H1C +0x89, H24 +0x2A); null in H28.</param>
/// <param name="Status">The two status bits of the element; null where the family has none.</param>
/// <param name="InlineText">The text at +0x48 (H28, H1C), empty kept; null in H24.</param>
/// <param name="InlineSecondText">The text at +0x68 (H28, H1C), empty kept; null in H24.</param>
/// <param name="Actions">
///     H24: its Action records (pointer +0x24, count +0x28). H28 and H1C: one inline Action exactly when
///     <paramref name="InlineText" /> is not empty; both inline texts stay members either way.
/// </param>
/// <param name="Unknown">The 36-byte zero run at +0x24 (H28, H1C) and the u32 at +0x88 (H28), by place.</param>
internal sealed record OblivionPspConversationLine(
    int IndexInState,
    int BlockOffset,
    uint Key,
    string IdName,
    byte? Target,
    byte? ElementNumber,
    byte? Status,
    string? InlineText,
    string? InlineSecondText,
    IReadOnlyList<OblivionPspConversationAction> Actions,
    IReadOnlyList<OblivionPspRawField> Unknown);
