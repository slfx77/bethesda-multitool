using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The topic's kind on a Dialogue picker row, as words (look 27's L2; moved here unchanged by QUEST-DIALOGUE-UI
///     R2-4, which removed the kind's glyph so the WORD is the one place the kind is shown). Under a quest row or the
///     unassigned topics every kind but the plain "Topic" (type 0) is drawn as the row's detail ("Combat"); type 0 is
///     only said (the row's accessible name), so the name takes the room; under a speaker's kind row (NPC mode)
///     neither, as that row's own name says it. A row without a topic record says nothing. A classic view topic draws
///     its own detail under its quest node and under its speaker alike (ClassicDialogueTopic.PickerDetail; a speaker's
///     row expands to its steps, with no kind row: F12-DIALOGUE-GUI section 6): a Fallout or Fallout 2 step "Start" or
///     its procedure's name ("Killian01"), a Battlespire step its Saycode.
/// </summary>
/// <param name="Detail">The kind drawn beside the name, or null.</param>
/// <param name="Spoken">The kind only said, or null.</param>
internal readonly record struct PickerTopicKind(string? Detail, string? Spoken)
{
    /// <summary>The kind words of a topic row.</summary>
    /// <param name="topic">The row's topic record, or null.</param>
    /// <param name="underSpeaker">True under a speaker's kind row (the picker browses by NPC).</param>
    /// <param name="showEditorIds">Whether the source ID is already the primary text.</param>
    internal static PickerTopicKind For(DialogTopicRecord? topic, bool underSpeaker, bool showEditorIds = false)
    {
        if (topic?.Classic is { } classic)
        {
            return new PickerTopicKind(classic.PickerDetailBeside(showEditorIds ? null : topic.FullName), null);
        }

        var kind = underSpeaker ? null : topic?.TopicTypeName;
        if (kind is null)
        {
            return default;
        }

        return topic!.TopicType == 0 ? new PickerTopicKind(null, kind) : new PickerTopicKind(kind, null);
    }
}
