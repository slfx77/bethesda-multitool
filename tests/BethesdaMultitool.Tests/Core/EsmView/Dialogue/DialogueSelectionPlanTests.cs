using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     Look 27's L1 (Morrowind's Greeting 5, 1,409 responses: opening a row grew to 6.7 s by the fortieth step): a
///     selection change refills two rows and redraws the footer only when its state changes, at step 1 as at step
///     400.
/// </summary>
public sealed class DialogueSelectionPlanTests
{
    private const int Greeting5 = 1409;

    /// <summary>
    ///     400 steps down Greeting 5: each refills exactly the row that closes and the row that opens (the first, the
    ///     opened row alone). Near miss: refilling every realized row, or every row opened so far.
    /// </summary>
    [Fact]
    public void Each_step_refills_the_closed_and_the_opened_row_only()
    {
        int? previous = null;
        for (var step = 0; step < 400; step++)
        {
            var rows = DialogueSelectionPlan.RowsToRefill(previous, step, Greeting5);

            if (previous is { } closed)
            {
                Assert.Equal(2, rows.Count);
                Assert.Equal(closed, rows[0]);
                Assert.Equal(step, rows[1]);
            }
            else
            {
                Assert.Equal(step, Assert.Single(rows));
            }

            previous = step;
        }
    }

    /// <summary>
    ///     A reselected row is refilled once, a row outside the list never, a cleared selection closes one row.
    ///     Near miss: the same row refilled twice, or an index past the end refilled.
    /// </summary>
    [Fact]
    public void Same_row_outside_rows_and_a_cleared_selection()
    {
        Assert.Equal(5, Assert.Single(DialogueSelectionPlan.RowsToRefill(5, 5, Greeting5)));
        Assert.Equal(3, Assert.Single(DialogueSelectionPlan.RowsToRefill(3, null, Greeting5)));
        Assert.Empty(DialogueSelectionPlan.RowsToRefill(Greeting5, -1, Greeting5));
        Assert.Equal(0, Assert.Single(DialogueSelectionPlan.RowsToRefill(null, 0, 1)));
    }

    /// <summary>
    ///     The footer's state of 400 selected rows that have no replies and do not end the conversation is the same
    ///     loop-back state each time, so the footer is drawn once, not 400 times (the tab redraws only on a change).
    ///     Near miss: a state that holds the selected row, which would redraw the loop-back list on every step.
    /// </summary>
    [Fact]
    public void The_footer_is_drawn_once_over_four_hundred_selections()
    {
        DialogueFooterState? drawn = null;
        var draws = 0;
        for (var step = 0; step < 400; step++)
        {
            var state = DialogueSelectionPlan.Footer(Greeting5, selected: true, activeHasReplies: false,
                activeEndsHere: false);
            if (drawn != state)
            {
                drawn = state;
                draws++;
            }
        }

        Assert.Equal(1, draws);
        Assert.Equal(new DialogueFooterState(false, DialogueFooterEnd.Loopback), drawn);
    }

    /// <summary>
    ///     The footer's states: "select a response" with two or more rows and none selected; then nothing for rows
    ///     with replies, the link back for an end here, else the loop-back list. Near miss: the pick-row part with one
    ///     row or with a selection.
    /// </summary>
    [Fact]
    public void Footer_states()
    {
        Assert.Equal(new DialogueFooterState(true, DialogueFooterEnd.None),
            DialogueSelectionPlan.Footer(3, selected: false, activeHasReplies: true, activeEndsHere: false));
        Assert.Equal(new DialogueFooterState(false, DialogueFooterEnd.ReturnLink),
            DialogueSelectionPlan.Footer(3, selected: true, activeHasReplies: false, activeEndsHere: true));
        Assert.Equal(new DialogueFooterState(false, DialogueFooterEnd.Loopback),
            DialogueSelectionPlan.Footer(1, selected: false, activeHasReplies: false, activeEndsHere: false));
    }
}
