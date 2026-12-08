using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI P3-MINIMAL A.4 with the main session's R2: where each of the 34 things the conversation pane
///     showed now is. ResponseRowRegions is the table as data, pinned here row by row; it documents the drawing and
///     does not guard it (the review's S5): a look checks the two agree.
/// </summary>
public sealed class ResponseRowRegionsTests
{
    private static readonly RowItem[] OpenedOutsideDetails = [RowItem.Audio, RowItem.TopicsAndEndLine];

    /// <summary>
    ///     The 34 rows of A.4 after R2, in its order: up front, the opened row keeps only Play and the topics;
    ///     everything else of the opened row is in Details. Since CHOICES-STEPPER the replies are in the Choices region
    ///     under the responses, and so is the end line of a response without choices (DialogueChoiceList.EndText):
    ///     item 27 stays in the opened row for its topics. Near miss: the legend, the When lines or the emotion words
    ///     in the opened row outside Details (the clutter the owner saw), or anywhere up front; the replies left in the
    ///     opened row.
    /// </summary>
    [Theory]
    [InlineData(1, RowItem.Breadcrumb, RowRegion.UpFront)]
    [InlineData(2, RowItem.QuestPlain, RowRegion.UpFront)]
    [InlineData(3, RowItem.Title, RowRegion.UpFront)]
    [InlineData(4, RowItem.PlayerLine, RowRegion.UpFront)]
    [InlineData(5, RowItem.StepRecords, RowRegion.Details)]
    [InlineData(6, RowItem.SpeechChallenge, RowRegion.UpFront)]
    [InlineData(7, RowItem.CountLine, RowRegion.UpFront)]
    [InlineData(8, RowItem.OrderInfo, RowRegion.UpFront)]
    [InlineData(9, RowItem.Legend, RowRegion.Details)]
    [InlineData(10, RowItem.SharedMark, RowRegion.UpFront)]
    [InlineData(11, RowItem.SharedLines, RowRegion.UpFront)]
    [InlineData(12, RowItem.Number, RowRegion.UpFront)]
    [InlineData(13, RowItem.Speaker, RowRegion.UpFront)]
    [InlineData(14, RowItem.Text, RowRegion.UpFront)]
    [InlineData(15, RowItem.TextNote, RowRegion.UpFront)]
    [InlineData(16, RowItem.EmotionWords, RowRegion.Details)]
    [InlineData(17, RowItem.FlagWords, RowRegion.Details)]
    [InlineData(18, RowItem.RowMark, RowRegion.UpFront)]
    [InlineData(19, RowItem.SameWordsAs, RowRegion.Details)]
    [InlineData(20, RowItem.WhenLines, RowRegion.Details)]
    [InlineData(21, RowItem.ScriptLines, RowRegion.Details)]
    [InlineData(22, RowItem.Tes3LineNotes, RowRegion.Details)]
    [InlineData(23, RowItem.Audio, RowRegion.Opened)]
    [InlineData(24, RowItem.ResponseRecords, RowRegion.Details)]
    [InlineData(25, RowItem.Replies, RowRegion.Choices)]
    [InlineData(26, RowItem.ReplyRecords, RowRegion.Details)]
    [InlineData(27, RowItem.TopicsAndEndLine, RowRegion.Opened)]
    [InlineData(28, RowItem.FollowUps, RowRegion.Details)]
    [InlineData(29, RowItem.FollowUpRecords, RowRegion.Details)]
    [InlineData(30, RowItem.Footer, RowRegion.Footer)]
    [InlineData(31, RowItem.RowMenu, RowRegion.UpFront)]
    [InlineData(32, RowItem.PaneStates, RowRegion.UpFront)]
    [InlineData(33, RowItem.WordsColumn, RowRegion.Removed)]
    [InlineData(34, RowItem.AudioPanel, RowRegion.SpeechPanel)]
    [InlineData(35, RowItem.AnswerLine, RowRegion.UpFront)]
    [InlineData(36, RowItem.RowVerdict, RowRegion.Details)]
    [InlineData(37, RowItem.WalkLines, RowRegion.Details)]
    internal void Each_item_of_the_table_has_its_region(int number, RowItem item, RowRegion region)
    {
        Assert.Equal(number, (int)item);
        Assert.Equal(region, ResponseRowRegions.Region(item));
    }

    /// <summary>
    ///     Every item has a region and nothing is dropped but the words column (its words moved, items 16 to 18); the
    ///     opened row outside Details holds exactly two items, Play and the topics (the replies and the end line left
    ///     it for the Choices region in CHOICES-STEPPER). NV-ANSWER adds three (the sentence up front, the verdict and
    ///     the walk's lines in Details): 37. Near miss: a new item falling to Removed by default, or the walk's lines
    ///     in the opened row outside Details.
    /// </summary>
    [Fact]
    public void Nothing_is_removed_but_the_words_column()
    {
        var items = Enum.GetValues<RowItem>();

        Assert.Equal(37, items.Length);
        Assert.Equal(RowItem.WordsColumn, Assert.Single(items, item => ResponseRowRegions.Region(item) ==
            RowRegion.Removed));
        Assert.Equal(OpenedOutsideDetails,
            items.Where(item => ResponseRowRegions.Region(item) == RowRegion.Opened));
    }
}
