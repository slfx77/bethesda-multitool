using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     CHOICES-STEPPER where it cannot run headless (App/** is compiled by no test; WinUI elements need a window): the
///     window's Back and Forward ask the conversation path first, the card's keys go through Core's map, a pick is a
///     step on the path, and the Choices region's rows are footer rows. The rules themselves are tested for real in
///     DialogueTrailTests, DialogueStepKeysTests and DialogueChoicesTests.
/// </summary>
public sealed class DialogueStepperSourceContractTests
{
    /// <summary>
    ///     UnifiedBack_Click and UnifiedForward_Click ask DialogueStepKeys.PathFirst before the window history, and
    ///     move the path when it answers yes. Near miss: the window history read first, so Back with the Dialogue tab
    ///     in front leaves the conversation while the path could still step back.
    /// </summary>
    [Fact]
    public void Window_back_and_forward_ask_the_path_first()
    {
        var navigation = SourceContract.ReadAppSource("SingleFileTab.Navigation.cs");
        var back = SourceContract.Extract(navigation, "internal async void UnifiedBack_Click(",
            "_navHistory.CanGoBack(latest)");
        SourceContract.AssertContainsIgnoringWhitespace("DialogueStepKeys.PathFirst(", back);
        SourceContract.AssertContainsIgnoringWhitespace("TryBack()", back);

        var forward = SourceContract.Extract(navigation, "internal async void UnifiedForward_Click(",
            "_navHistory.CanGoForward(_navAuthority.Latest)");
        SourceContract.AssertContainsIgnoringWhitespace("DialogueStepKeys.PathFirst(", forward);
        SourceContract.AssertContainsIgnoringWhitespace("TryForward()", forward);
    }

    /// <summary>
    ///     The conversation card's keys are mapped by DialogueStepKeys.MoveFor (the map DialogueStepKeysTests checks
    ///     against the shortcut list), never by a key compared in the App. Near miss: VirtualKey.Back read in the
    ///     handler, so the shortcut list and the keys drift apart.
    /// </summary>
    [Fact]
    public void The_card_keys_go_through_Core()
    {
        var stepper = SourceContract.ReadAppSource("DialogueStepper.cs");
        SourceContract.AssertContainsIgnoringWhitespace("DialogueStepKeys.MoveFor(", stepper);
        Assert.DoesNotContain("VirtualKey.Back", stepper, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A reply or topic button takes its step on the conversation path (Stepper.Take: T1) and adds no window
    ///     history entry. Near miss: HEAD's EnterStepFromButton, which pushed every pick onto the window history.
    /// </summary>
    [Fact]
    public void A_pick_is_a_step_on_the_path()
    {
        var tab = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        var enter = SourceContract.Extract(tab, "private void EnterStepFromButton(",
            "private Button CreatePlayerChoice(");
        SourceContract.AssertContainsIgnoringWhitespace("Stepper.Take(", enter);
        Assert.DoesNotContain("pushToStack: true", enter, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The Choices region's rows are made as the footer's collapsed lists make theirs (DialogueFooterListView):
    ///     picked by the list's ItemClick, the row's button out of the Tab order, banded by RowBandPlan, and each
    ///     button named for UI Automation as a reply. Near miss: a focusable button in every row (two Tab stops per
    ///     choice), or rows without bands.
    /// </summary>
    [Fact]
    public void The_region_rows_are_footer_rows()
    {
        var view = SourceContract.ReadAppSource("DialogueChoicesView.cs");
        SourceContract.AssertContainsIgnoringWhitespace("button.IsTabStop = false;", view);
        SourceContract.AssertContainsIgnoringWhitespace("list.ItemClick +=", view);
        SourceContract.AssertContainsIgnoringWhitespace("RowBandPlan.IsShadedOrdinal(", view);
        SourceContract.AssertContainsIgnoringWhitespace("\"Dialogue.Reply\"", view);
    }
}
