using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     The Dialogue header's one Info button (DialogueInfoNote, R2-4): Morrowind's choice rule, which had a bare Info
///     icon of its own on the Replies line, joins the list's notes on the header's button.
/// </summary>
public sealed class DialogueInfoNoteTests
{
    private const string ListNote = "The short line names the condition the fewest responses hold.";
    private const string ChoiceRule = "Each choice lists this topic's responses whose conditions include Choice = n.";

    /// <summary>
    ///     Both notes, the list's first; either alone; none gives null (the button hidden). Near miss: the Morrowind
    ///     rule dropped when the list has a note of its own, or a button shown with an empty tooltip.
    /// </summary>
    [Fact]
    public void The_source_note_joins_the_list_note()
    {
        Assert.Equal(ListNote + " " + ChoiceRule, DialogueInfoNote.Join(ListNote, ChoiceRule));
        Assert.Equal(ChoiceRule, DialogueInfoNote.Join(null, ChoiceRule));
        Assert.Equal(ListNote, DialogueInfoNote.Join(ListNote, null));
        Assert.Null(DialogueInfoNote.Join(null, null));
        Assert.Null(DialogueInfoNote.Join(" ", ""));
    }
}
