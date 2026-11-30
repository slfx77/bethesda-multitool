using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     One script with a conversation as the Dialogue view shows it (F12-DIALOGUE-GUI section 3): its conversation, the
///     view ids of its quest node and of its speaker, the speaker's label, its carriers, where its message files are,
///     and the catalog its words were built in. Every row and topic of the script refers to this one object.
/// </summary>
internal sealed class FalloutDialogueScript
{
    /// <summary>The script's conversation, as the reader read it.</summary>
    public required FalloutConversation Conversation { get; init; }

    /// <summary>The view id of the script's quest node (the picker's script row).</summary>
    public required uint QuestFormId { get; init; }

    /// <summary>
    ///     The FormID of the script's record in the Records tab (<c>FSCR</c>; <c>FalloutScriptRecordIds.Assign</c> over
    ///     the install's scripts, as the record source assigns it): a record id, unlike every other id here; 0 when not
    ///     known. The Details' Script row links to it.
    /// </summary>
    public uint RecordFormId { get; init; }

    /// <summary>The view id of the script's speaker; null for a script SCRIPTS.LST does not name.</summary>
    public uint? SpeakerFormId { get; init; }

    /// <summary>The speaker's label: the first carrier with a name, else the script's name.</summary>
    public required string Label { get; init; }

    /// <summary>The script's picker name: its SCRIPTS.LST comment, else its name, or the unlisted name.</summary>
    public required string DisplayName { get; init; }

    /// <summary>The script's carriers, prototypes first; empty when not known or unlisted.</summary>
    public IReadOnlyList<FalloutCarrier> Carriers { get; init; } = [];

    /// <summary>The message file a list number names by the list rule, or null (none for an unlisted script).</summary>
    public Func<int, string?> MessageFileOf { get; init; } = static _ => null;

    /// <summary>The catalog the conversation's words were built in.</summary>
    public required IStringCatalog Strings { get; init; }
}
