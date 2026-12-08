namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Every thing the Dialogue tab's conversation pane showed before QUEST-DIALOGUE-UI P3-MINIMAL (its table A.4,
///     numbered as there), so nothing is dropped without the table saying where it went.
/// </summary>
internal enum RowItem
{
    Breadcrumb = 1,
    QuestPlain,
    Title,
    PlayerLine,
    StepRecords,
    SpeechChallenge,
    CountLine,
    OrderInfo,
    Legend,
    SharedMark,
    SharedLines,
    Number,
    Speaker,
    Text,
    TextNote,
    EmotionWords,
    FlagWords,
    RowMark,
    SameWordsAs,
    WhenLines,
    ScriptLines,
    Tes3LineNotes,
    Audio,
    ResponseRecords,
    Replies,
    ReplyRecords,

    /// <summary>
    ///     The opened row's named and unlocked topics. Since CHOICES-STEPPER the end line of a response without
    ///     choices is the Choices region's end text (DialogueChoiceList.EndText), not the opened row's.
    /// </summary>
    TopicsAndEndLine,
    FollowUps,
    FollowUpRecords,
    Footer,
    RowMenu,
    PaneStates,
    WordsColumn,
    AudioPanel,

    /// <summary>NV-ANSWER: the one sentence of what the character says here, the header's last line.</summary>
    AnswerLine,

    /// <summary>NV-ANSWER: the opened row's verdict, the first line of "How the game picks".</summary>
    RowVerdict,

    /// <summary>NV-ANSWER: the walk's numbered lines and the state's lines under "How the game picks".</summary>
    WalkLines
}

/// <summary>Where a <see cref="RowItem" /> is drawn.</summary>
internal enum RowRegion
{
    /// <summary>Before anything is opened: the header, the collapsed row, the menu and the pane's states.</summary>
    UpFront,

    /// <summary>In the selected (opened) row, outside its Details: its topics and Play.</summary>
    Opened,

    /// <summary>In the opened row's one collapsed "Details" expander (the footer's for a topic without rows).</summary>
    Details,

    /// <summary>Under the rows.</summary>
    Footer,

    /// <summary>Under the responses: what the player can pick next (the Choices region).</summary>
    Choices,

    /// <summary>The speech column (or, at narrow widths, the panel under the conversation).</summary>
    SpeechPanel,

    /// <summary>No longer drawn: its words moved (the words column only).</summary>
    Removed
}

/// <summary>
///     The design's table A.4, as revised by the main session's R2 (the opened row is light), as DATA: where each of
///     the 34 things the pane showed before P3-MINIMAL now is, so nothing is dropped without the table saying where it
///     went, and the three NV-ANSWER adds (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.2, 2.6: the sentence up front, the
///     verdict and the walk's lines in Details). CHOICES-STEPPER takes the replies out of the opened row into the
///     Choices region under the responses (DialogueChoices); since then the end line of a response without choices is
///     that region's end text (DialogueChoiceList.EndText), so item 27 is drawn in the opened row by its topics only.
///     It documents the drawing; it does not guard it (the review's S5): the builder draws by its own code, and a look
///     checks that the two agree.
/// </summary>
internal static class ResponseRowRegions
{
    /// <summary>The region of an item (the A.4 "After" column, with R2).</summary>
    internal static RowRegion Region(RowItem item) => item switch
    {
        RowItem.StepRecords or RowItem.ResponseRecords or RowItem.ReplyRecords or RowItem.FollowUpRecords
            or RowItem.Legend or RowItem.EmotionWords or RowItem.FlagWords or RowItem.SameWordsAs
            or RowItem.WhenLines or RowItem.ScriptLines or RowItem.Tes3LineNotes or RowItem.FollowUps
            or RowItem.RowVerdict or RowItem.WalkLines =>
            RowRegion.Details,
        RowItem.Audio or RowItem.TopicsAndEndLine => RowRegion.Opened,
        RowItem.Replies => RowRegion.Choices,
        RowItem.Footer => RowRegion.Footer,
        RowItem.AudioPanel => RowRegion.SpeechPanel,
        RowItem.WordsColumn => RowRegion.Removed,
        _ => RowRegion.UpFront
    };
}
