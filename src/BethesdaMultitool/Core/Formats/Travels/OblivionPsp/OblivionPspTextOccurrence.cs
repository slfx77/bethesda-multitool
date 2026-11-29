namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One stored text of an Oblivion PSP conversation or quest, at one place (<see cref="OblivionPspTextLinks" />). The
///     text is as read: the bytes before the first 0x00, Latin-1, every character kept (a buffer's fill after the 0x00 is
///     no part of it).
/// </summary>
/// <param name="Text">The stored text.</param>
/// <param name="Role">Where it sits.</param>
/// <param name="Place">The place of the conversation or quest that holds it.</param>
/// <param name="OwnerName">The name of that conversation or quest.</param>
/// <param name="BlockOffset">
///     The block offset of the text's record (an Action record), of the inline text (H28, H1C), of the tag buffer, or of
///     the pointer field that names the pool string.
/// </param>
/// <param name="FiledTag">For <see cref="OblivionPspTextRole.ChoiceTag" />, the text the tag is filed under (<see cref="OblivionPspConversationChoice.FiledTag" />); null otherwise.</param>
/// <param name="ConvCommand">For <see cref="OblivionPspTextRole.Action" />, the CONV message's split (<see cref="OblivionPspConversationAction.ConvCommand" />); null otherwise.</param>
internal sealed record OblivionPspTextOccurrence(
    string Text,
    OblivionPspTextRole Role,
    OblivionPspPlace Place,
    string OwnerName,
    int BlockOffset,
    string? FiledTag,
    OblivionPspConvCommand? ConvCommand);
