using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The record document's navigation authority: a ticket publishes only while it is the latest request under the
///     current source. Each test names the wrong rule it catches.
/// </summary>
public sealed class RecordNavigationAuthorityTests
{
    /// <summary>
    ///     Catches a rule that compares only the source generation (two clicks in one file both publish).
    /// </summary>
    [Fact]
    public void A_newer_request_retires_the_older_one()
    {
        var authority = new RecordNavigationAuthority();
        var first = authority.Begin();
        Assert.True(authority.MayPublish(first));

        var second = authority.Begin();
        Assert.False(authority.MayPublish(first));
        Assert.True(authority.MayPublish(second));
        Assert.Equal(new RecordNavigationTicket(0, 1), first);
        Assert.Equal(new RecordNavigationTicket(0, 2), second);
    }

    /// <summary>Catches a rule that compares only the sequence (a click on file A publishes into file B).</summary>
    [Fact]
    public void Renewing_the_source_retires_every_ticket_of_the_old_source()
    {
        var authority = new RecordNavigationAuthority();
        var ticket = authority.Begin();
        authority.RenewSource();

        Assert.False(authority.MayPublish(ticket));
        Assert.False(authority.IsSourceCurrent(ticket));
        Assert.Equal(1, authority.SourceGeneration);
        var next = authority.Begin();
        Assert.Equal(new RecordNavigationTicket(1, 2), next);
        Assert.True(authority.MayPublish(next));
    }

    /// <summary>
    ///     Catches a newer request that is mistaken for a source change (the progress of the newer is hidden).
    /// </summary>
    [Fact]
    public void A_newer_request_keeps_the_older_ticket_on_the_current_source()
    {
        var authority = new RecordNavigationAuthority();
        var older = authority.Begin();
        authority.Begin();

        Assert.True(authority.IsSourceCurrent(older));
        Assert.False(authority.MayPublish(older));
    }

    /// <summary>
    ///     Catches a direct selection that does not retire a waiting link (the older click overrides the user).
    /// </summary>
    [Fact]
    public void A_direct_selection_retires_waiting_requests_without_a_ticket()
    {
        var authority = new RecordNavigationAuthority();
        var ticket = authority.Begin();
        authority.Supersede();

        Assert.False(authority.MayPublish(ticket));
        Assert.Equal(new RecordNavigationTicket(0, 2), authority.Latest);
    }

    /// <summary>Catches an authority whose default ticket publishes before any request began.</summary>
    [Fact]
    public void The_default_ticket_never_publishes()
    {
        var authority = new RecordNavigationAuthority();

        Assert.False(authority.MayPublish(default));
        Assert.False(authority.MayPublish(authority.Latest));
        Assert.False(authority.IsSourceCurrent(default));
    }

    /// <summary>
    ///     The load-order apply retires the waiting navigation with Supersede: the old ticket may not publish, its
    ///     source stays current, and a history entry made before stays restorable (a failed or cancelled apply changes
    ///     nothing). Catches Supersede implemented as RenewSource.
    /// </summary>
    [Fact]
    public void Superseding_keeps_the_source_and_its_history()
    {
        var authority = new RecordNavigationAuthority();
        var history = new RecordNavigationHistory<string>();
        var ticket = authority.Begin();
        history.Push("A", authority.SourceGeneration);

        authority.Supersede();

        Assert.False(authority.MayPublish(ticket));
        Assert.True(authority.IsSourceCurrent(ticket));
        Assert.True(history.TryBack("B", authority.SourceGeneration, out var target));
        Assert.Equal("A", target);
    }
}
