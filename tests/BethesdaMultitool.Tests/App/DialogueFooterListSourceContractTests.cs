using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     DIALOGUE-FOOTER-LAZY where it cannot run headless (App/** is compiled by no test; WinUI elements need a
///     window): a footer topic list over the inline limit is one Expander whose ListView is made on its first opening,
///     bounded in height and invoked by ItemClick; the tab draws a list through AddFooterList, which takes Core's
///     rule (DialogueFooterList.Collapsed). The rule, the names and the counts are tested for real in
///     DialogueFooterListTests and DialogueTimingLinesTests.
/// </summary>
public sealed class DialogueFooterListSourceContractTests
{
    /// <summary>
    ///     The Expander makes its list in Expanding, once, and only there: the rows (list.Choices) are asked for in
    ///     BuildList alone. The list is a ListView bounded by ListMaxHeight, with no selection, invoked by ItemClick;
    ///     each realized row's button leaves the Tab order. Near miss: the rows made when the Expander is built (the
    ///     2,355 buttons again), or a list of unbounded height (no virtualization inside the footer).
    /// </summary>
    [Fact]
    public void A_collapsed_list_is_made_on_first_opening_and_bounded()
    {
        var view = SourceContract.ReadAppSource("DialogueFooterListView.cs");
        var build = SourceContract.Extract(view, "internal static Expander Build(",
            "private static ListView BuildList(");
        SourceContract.AssertOrderIgnoringWhitespace(build, "expander.Expanding +=",
            "if (expander.Content is not null)", "expander.Content = BuildList(");
        Assert.Equal(1, SourceContract.CountOccurrences(view, "list.Choices()"));

        var list = SourceContract.Extract(view, "private static ListView BuildList(", "private static void FillRow(");
        SourceContract.AssertContainsIgnoringWhitespace("SelectionMode = ListViewSelectionMode.None,", list);
        SourceContract.AssertContainsIgnoringWhitespace("IsItemClickEnabled = true,", list);
        SourceContract.AssertContainsIgnoringWhitespace("MaxHeight = ListMaxHeight,", list);
        SourceContract.AssertContainsIgnoringWhitespace("ItemsSource = list.Choices()", list);
        SourceContract.AssertContainsIgnoringWhitespace("view.ItemClick +=", list);
        SourceContract.AssertContainsIgnoringWhitespace("internal const double ListMaxHeight = 400;", view);
        SourceContract.AssertContainsIgnoringWhitespace("button.IsTabStop = false;", view);
    }

    /// <summary>
    ///     The footer draws both topic lists through AddFooterList (the loop-back list inside the panel kept once per
    ///     step), which folds a list by Core's rule and makes inline buttons only otherwise. Near miss: the footer's
    ///     unlocked topics drawn by AddUnlockedTopics again (one button per topic of every row).
    /// </summary>
    [Fact]
    public void The_footer_draws_its_lists_by_cores_rule()
    {
        var tab = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        Assert.DoesNotContain("AddUnlockedTopics(DialogueFooterPanel", tab, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "_ = AddFooterList(DialogueFooterPanel, DialogueFooterList.Unlocked(",
            SourceContract.Extract(tab, "private void RebuildDialogueFooter()", "private bool ChainHasReplies("));
        SourceContract.AssertContainsIgnoringWhitespace("_dialogueLoopbackButtons = AddFooterList(panel, list,",
            SourceContract.Extract(tab, "private StackPanel BuildLoopbackPanel(", "private DialogueFooterListInputs"));
        SourceContract.AssertOrderIgnoringWhitespace(SourceContract.Extract(tab, "private int AddFooterList(",
                "private Button FooterChoiceButton("),
            "if (list.Collapsed)", "DialogueFooterListView.Build(list,", "return 0;",
            "foreach (var choice in list.Choices())");
    }
}
