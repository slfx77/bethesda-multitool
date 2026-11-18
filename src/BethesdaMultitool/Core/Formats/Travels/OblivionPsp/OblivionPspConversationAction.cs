namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Action of an Oblivion PSP conversation: a 64-byte record of H24 (little-endian; +0x00 text[32], +0x20 second
///     text[32]) or the inline texts at +0x48 and +0x68 of an H28 or H1C Line or Choice. "Action" is the layout study's
///     word.
/// </summary>
/// <remarks>
///     Read by both readers of the program reading (rule 10, for 2007-1-31 and 2007-4-27): the text up to its first space
///     is a message name and all the rest its parameter; the second text is an extra word (empty in all retail data,
///     Measured); the message is sent when the Line is confirmed or the Choice picked, before the target; several
///     (2007-4-27) in array order. Rule 11 (Read by both, 2007-4-27): <c>CONV</c> is the conversation manager's message
///     (<see cref="ConvCommand" />). Not read for 2006-11-21, 2007-1-11 and 2007-2-1.
/// </remarks>
/// <param name="BlockOffset">The block offset of the record (H24) or of the inline text (H28, H1C: the record + 0x48).</param>
/// <param name="Text">The text: the bytes before the first 0x00 of its 32, Latin-1.</param>
/// <param name="SecondText">The second text, empty kept.</param>
/// <param name="Inline">Whether the texts are inline in a Line or Choice (H28, H1C) rather than an Action record (H24).</param>
internal sealed record OblivionPspConversationAction(int BlockOffset, string Text, string SecondText, bool Inline)
{
    /// <summary>The CONV message name (rule 11).</summary>
    public const string ConvMessage = "CONV";

    /// <summary>Rule 10: the text before its first space; the whole text when it has none.</summary>
    public string MessageName
    {
        get
        {
            var space = Text.IndexOf(' ');
            return space < 0 ? Text : Text[..space];
        }
    }

    /// <summary>Rule 10: everything after the text's first space (leading spaces kept); null when the text has no space.</summary>
    public string? Parameter
    {
        get
        {
            var space = Text.IndexOf(' ');
            return space < 0 ? null : Text[(space + 1)..];
        }
    }

    /// <summary>
    ///     Rule 11: when <see cref="MessageName" /> is <c>CONV</c> (ordinal) and there is a parameter, the parameter's text
    ///     before its first space (all of it when none) is the tag it selects and the text after that space its word;
    ///     otherwise null.
    /// </summary>
    public OblivionPspConvCommand? ConvCommand
    {
        get
        {
            var parameter = Parameter;
            if (parameter is null || !string.Equals(MessageName, ConvMessage, StringComparison.Ordinal))
            {
                return null;
            }

            var space = parameter.IndexOf(' ');
            return space < 0
                ? new OblivionPspConvCommand(parameter, null)
                : new OblivionPspConvCommand(parameter[..space], parameter[(space + 1)..]);
        }
    }
}
