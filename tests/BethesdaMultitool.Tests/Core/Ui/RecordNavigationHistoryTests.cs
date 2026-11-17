using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The record document's Back and Forward history: the two stacks' old rules, and entries of an older source
///     dropped instead of restored. Each test names the wrong implementation it catches.
/// </summary>
public sealed class RecordNavigationHistoryTests
{
    /// <summary>Catches a limit off by one or trimming the newest entry instead of the oldest.</summary>
    [Fact]
    public void A_push_keeps_the_newest_hundred_and_clears_forward()
    {
        var history = new RecordNavigationHistory<string>();
        for (var i = 0; i <= 100; i++)
        {
            history.Push("L" + i, 0);
        }

        Assert.Equal(100, history.BackCount);
        Assert.True(history.TryBack("now", 0, out var newest));
        Assert.Equal("L100", newest);
        Assert.Equal(1, history.ForwardCount);

        history.Push("after", 0);
        Assert.Equal(0, history.ForwardCount);

        string? last = null;
        while (history.TryBack(null, 0, out var target))
        {
            last = target;
        }

        Assert.Equal("L1", last);
    }

    /// <summary>Catches a Back that loses the current location (Forward then has nothing to return to).</summary>
    [Fact]
    public void Back_keeps_the_current_location_for_Forward()
    {
        var history = new RecordNavigationHistory<string>();
        history.Push("A", 3);

        Assert.True(history.TryBack("B", 3, out var back));
        Assert.Equal("A", back);
        Assert.True(history.TryForward("A", 3, out var forward));
        Assert.Equal("B", forward);
        Assert.Equal(1, history.BackCount);
        Assert.Equal(0, history.ForwardCount);
    }

    /// <summary>
    ///     Catches a history that restores a location of the replaced source (a node of file A shown in file B), and
    ///     one that records the current location although nothing is restored.
    /// </summary>
    [Fact]
    public void Entries_of_an_older_source_are_dropped_not_restored()
    {
        var history = new RecordNavigationHistory<string>();
        history.Push("A1", 0);
        history.Push("A2", 0);

        Assert.False(history.TryBack("B1", 1, out var target));
        Assert.Null(target);
        Assert.Equal(0, history.BackCount);
        Assert.Equal(0, history.ForwardCount);
    }

    /// <summary>Catches an empty Back that still records the current location.</summary>
    [Fact]
    public void Back_on_an_empty_history_changes_nothing()
    {
        var history = new RecordNavigationHistory<string>();

        Assert.False(history.TryBack("here", 0, out _));
        Assert.Equal(0, history.ForwardCount);
    }

    /// <summary>Catches a Clear that keeps one of the two lists.</summary>
    [Fact]
    public void Clear_forgets_both_lists()
    {
        var history = new RecordNavigationHistory<string>();
        history.Push("A", 0);
        history.Push("B", 0);
        Assert.True(history.TryBack("C", 0, out _));

        history.Clear();

        Assert.Equal(0, history.BackCount);
        Assert.Equal(0, history.ForwardCount);
    }

    /// <summary>
    ///     While a link waits, its pending origin turns Back on over an empty back list and Forward off over a full
    ///     forward list, as the old push at the click did. Catches a history without the pending answer (Back off for
    ///     the whole wait) and Forward left on during the wait.
    /// </summary>
    [Fact]
    public void A_pending_origin_turns_Back_on_and_Forward_off()
    {
        var history = new RecordNavigationHistory<string>();
        history.Push("A", 0);
        Assert.True(history.TryBack("B", 0, out _));
        var ticket = new RecordNavigationTicket(0, 1);
        Assert.False(history.CanGoBack(ticket));
        Assert.True(history.CanGoForward(ticket));

        history.BeginPending("B", ticket);

        Assert.True(history.CanGoBack(ticket));
        Assert.False(history.CanGoForward(ticket));
        Assert.Equal(0, history.BackCount);
        Assert.Equal(1, history.ForwardCount);
    }

    /// <summary>
    ///     Back during a wait returns the origin and leaves the stacks HEAD's click and Back left. Before the click:
    ///     back [T0], forward [X]. HEAD pushed T2 at the click (back [T0, T2], forward cleared), then Back moved the
    ///     current location R to forward and popped T2 (back [T0], forward [R]). Staged: nothing pushed, nothing
    ///     popped, forward cleared and given R: back [T0], forward [R]. Catches a Back that pops T0 (losing T2) and
    ///     one that keeps the forward entry X the click had cleared.
    /// </summary>
    [Fact]
    public void Back_during_a_wait_leaves_the_stacks_of_a_click_then_Back()
    {
        var history = new RecordNavigationHistory<string>();
        history.Push("T0", 0);
        history.Push("T1", 0);
        Assert.True(history.TryBack("X", 0, out _));
        var ticket = new RecordNavigationTicket(0, 1);
        history.BeginPending("T2", ticket);

        Assert.True(history.TryReturnToPending("R", ticket, out var origin));

        Assert.Equal("T2", origin);
        Assert.Equal(1, history.BackCount);
        Assert.Equal(1, history.ForwardCount);
        Assert.False(history.TryReturnToPending(null, ticket, out _));
        Assert.True(history.TryForward("T2", 0, out var forward));
        Assert.Equal("R", forward);
        Assert.True(history.TryBack("R", 0, out var back));
        Assert.Equal("T2", back);
        Assert.True(history.TryBack("T2", 0, out var older));
        Assert.Equal("T0", older);
    }

    /// <summary>
    ///     A newer link replaces the pending origin by its own capture: one entry, the newer one. Catches a pending
    ///     origin that keeps the first click's place or answers for a retired ticket.
    /// </summary>
    [Fact]
    public void A_newer_request_replaces_the_pending_origin()
    {
        var history = new RecordNavigationHistory<string>();
        var first = new RecordNavigationTicket(0, 1);
        var second = new RecordNavigationTicket(0, 2);
        history.BeginPending("first", first);
        history.BeginPending("second", second);

        Assert.False(history.EndPending(first));
        Assert.False(history.TryReturnToPending(null, first, out _));
        Assert.True(history.TryReturnToPending(null, second, out var origin));
        Assert.Equal("second", origin);
        Assert.Equal(0, history.BackCount);
    }

    /// <summary>
    ///     A source replacement, a direct selection or a reset during the wait drops the pending origin: nothing is
    ///     restored. Catches a pending origin answered without its ticket (a Back into the replaced file's place).
    /// </summary>
    [Fact]
    public void A_retired_pending_origin_is_never_restored()
    {
        var history = new RecordNavigationHistory<string>();
        var ticket = new RecordNavigationTicket(0, 1);
        history.BeginPending("A", ticket);

        Assert.False(history.CanGoBack(new RecordNavigationTicket(1, 1)));
        Assert.False(history.TryReturnToPending(null, new RecordNavigationTicket(1, 1), out _));
        Assert.False(history.CanGoBack(new RecordNavigationTicket(0, 2)));
        history.Clear();
        Assert.False(history.CanGoBack(ticket));
        Assert.False(history.EndPending(ticket));
    }
}
