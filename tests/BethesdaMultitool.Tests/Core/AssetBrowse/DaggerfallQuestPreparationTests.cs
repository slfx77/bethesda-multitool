using BethesdaMultitool.Core.AssetBrowse;
using Xunit;
using static BethesdaMultitool.Tests.Core.AssetBrowse.DaggerfallQuestPreviewSourceTests;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A quest page's latest-only preparation over the real preview service and its leases (the Q4a fixtures, a
///     blocking read or a held synchronization context as the only scheduling controls; no new production seam): the
///     newest selection wins and the older is canceled, even before the service links its token (R9), a busy service
///     is waited for and admission retried, a superseded wait never readmits, retained cleanup returns at once, a fault
///     is a failure (late or foreign, never a supersession), cancellation, a clear and disposal drain the read (a clear
///     refusing new runs meanwhile), and only the published prepared page is reused.
/// </summary>
public sealed class DaggerfallQuestPreparationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     A second run cancels the first, which reports itself superseded and is not the latest; the second prepares
    ///     and is. ⛔ Rivals: no cancellation (the first prepares), or the last run to finish wins.
    /// </summary>
    [Fact]
    public async Task TheNewestSelectionWins_AndTheOlderIsCanceled()
    {
        var filesystem = new PreviewFilesystem();
        var entered = Signal();
        var finish = Signal();
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC")
            {
                entered.TrySetResult();
                Block(finish.Task);
            }
        };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var preparation = new DaggerfallQuestPreparation();
        var older = preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All);
        try
        {
            await Wait(entered.Task);
            var newer = preparation.RunAsync(fixture.Previews, fixture.Node("B.QRC"), DaggerfallQuestLinkPolicy.All);
            var second = await Wait(newer);
            finish.TrySetResult();
            var first = await Wait(older);

            Assert.True(first.Superseded);
            Assert.Null(first.Preview);
            Assert.Null(first.Failure);
            Assert.False(preparation.IsLatest(first.Version));
            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, second.Preview!.Status);
            Assert.True(preparation.IsLatest(second.Version));
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     R9: a run superseded before the service first registers its token (the service's scheduling boundary, its
    ///     Task.Yield before it links the token, is held until the newer run has canceled and disposed the older run's
    ///     source) reports itself superseded and reads nothing; the newer run prepares. Every other test here cancels a
    ///     run whose token is already registered. ⛔ Rivals: a registration on the canceled, disposed source that
    ///     throws (the run would be a failure) or never runs its callback (the run would read A.QRC and prepare).
    /// </summary>
    [Fact]
    public async Task ARunSupersededBeforeTheServiceLinksItsToken_IsSupersededAndReadsNothing()
    {
        var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var preparation = new DaggerfallQuestPreparation();
        var context = new HeldContext();
        var previous = SynchronizationContext.Current;
        Task<DaggerfallQuestPreparationResult> held;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            held = preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }

        var newer = preparation.RunAsync(fixture.Previews, fixture.Node("B.QRC"), DaggerfallQuestLinkPolicy.All);
        var completedWhileHeld = held.IsCompleted;
        context.ReleaseOne();
        var superseded = await Wait(held);
        var prepared = await Wait(newer);

        Assert.False(completedWhileHeld);
        Assert.True(superseded.Superseded);
        Assert.Null(superseded.Failure);
        Assert.False(preparation.IsLatest(superseded.Version));
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, prepared.Preview!.Status);
        Assert.True(preparation.IsLatest(prepared.Version));
        Assert.False(filesystem.Reads.ContainsKey("A.QRC"));
    }

    /// <summary>
    ///     With both admission slots held, a run reads nothing and does not complete; once a slot settles it is
    ///     admitted and prepares, reading its quest once. ⛔ Rival: returning the Busy result at once.
    /// </summary>
    [Fact]
    public async Task Busy_WaitsForASettlementThenRetries()
    {
        var (filesystem, both, finish) = HoldingBothSlots();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var held = new[]
        {
            fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token),
            fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token)
        };
        await using var preparation = new DaggerfallQuestPreparation();
        try
        {
            await Wait(both.Task);
            var run = preparation.RunAsync(fixture.Previews, fixture.Node("B.QRC"), DaggerfallQuestLinkPolicy.All);

            Assert.False(run.IsCompleted);
            Assert.False(filesystem.Reads.ContainsKey("B.QRC"));
            finish.TrySetResult();
            await Wait(Task.WhenAll(held));
            var result = await Wait(run);

            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Preview!.Status);
            Assert.Equal(1, filesystem.Reads["B.QRC"]);
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     A run waiting on a busy service that a newer run supersedes abandons its wait at once: it reports itself
    ///     superseded while both slots are still held, and after they settle only the newer run reads. ⛔ Rival: a
    ///     superseded run that keeps waiting for the settlement (it would not complete before the release). The read
    ///     counts pin that nothing but the newer run is admitted after the release; a retry under the run's own
    ///     canceled token could not readmit anyway (the service refuses a canceled selection before admission).
    /// </summary>
    [Fact]
    public async Task ASupersededBusyWait_NeverReadmits()
    {
        var (filesystem, both, finish) = HoldingBothSlots();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var held = new[]
        {
            fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token),
            fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token)
        };
        await using var preparation = new DaggerfallQuestPreparation();
        try
        {
            await Wait(both.Task);
            var waiting = preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All);
            var newer = preparation.RunAsync(fixture.Previews, fixture.Node("B.QRC"), DaggerfallQuestLinkPolicy.All);
            var superseded = await Wait(waiting);

            Assert.True(superseded.Superseded);
            finish.TrySetResult();
            await Wait(Task.WhenAll(held));
            var result = await Wait(newer);

            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Preview!.Status);
            Assert.Equal(2, filesystem.Reads["A.QRC"]);
            Assert.Equal(1, filesystem.Reads["B.QRC"]);
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     A service that retains failed lease cleanup answers at once with its status, and the run returns it without
    ///     waiting for a settlement nobody will signal. ⛔ Rival: treating it like Busy (the wait times out).
    /// </summary>
    [Fact]
    public async Task CleanupRequired_ReturnsWithoutWaiting()
    {
        var filesystem = new PreviewFilesystem { CleanupFailures = 2 };
        var entered = Signal();
        var finish = Signal();
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC")
            {
                entered.TrySetResult();
                Block(finish.Task);
            }
        };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        await using var preparation = new DaggerfallQuestPreparation();
        try
        {
            await Wait(entered.Task);
            await fixture.Browser.DisposeAsync();
            finish.TrySetResult();
            await Assert.ThrowsAsync<AggregateException>(async () => await Wait(operation));

            var result = await Wait(preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"),
                DaggerfallQuestLinkPolicy.All));

            Assert.Equal(DaggerfallQuestPreparationStatus.CleanupRequired, result.Preview!.Status);
            Assert.False(result.Superseded);
            Assert.Null(result.Failure);
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     Canceling leaves nothing latest, and a drain waits until the canceled read has returned; the run then
    ///     reports itself superseded.
    /// </summary>
    [Fact]
    public async Task Cancel_LeavesNothingLatest_AndDrainWaitsForTheRead()
    {
        var (filesystem, entered, finish) = BlockingOneRead();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var preparation = new DaggerfallQuestPreparation();
        var run = preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All);
        try
        {
            await Wait(entered.Task);
            preparation.Cancel();
            var drain = preparation.DrainAsync();

            Assert.False(drain.IsCompleted);
            finish.TrySetResult();
            await Wait(drain);
            var result = await Wait(run);
            Assert.True(result.Superseded);
            Assert.False(preparation.IsLatest(result.Version));
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     Disposal cancels the run, waits for its read to return, and refuses later runs; it may be repeated.
    /// </summary>
    [Fact]
    public async Task Dispose_DrainsAndRefusesNewRuns()
    {
        var (filesystem, entered, finish) = BlockingOneRead();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var preparation = new DaggerfallQuestPreparation();
        var run = preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All);
        try
        {
            await Wait(entered.Task);
            var disposal = preparation.DisposeAsync().AsTask();

            Assert.False(disposal.IsCompleted);
            finish.TrySetResult();
            await Wait(disposal);
            Assert.True((await Wait(run)).Superseded);
            Assert.Throws<ObjectDisposedException>(() =>
            {
                _ = preparation.RunAsync(fixture.Previews, fixture.Node("B.QRC"), DaggerfallQuestLinkPolicy.All);
            });
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     Only the published prepared page of exactly this opening, leaf and policy is reused: another leaf, another
    ///     policy, a forgotten page, a page that is not prepared or a retired opening is prepared again.
    /// </summary>
    [Fact]
    public async Task Reuse_OnlyTheSamePublishedPreparedPage()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var preparation = new DaggerfallQuestPreparation();
        var snapshot = fixture.Browser.Current!;
        var node = fixture.Node("A.QRC");
        var policy = DaggerfallQuestLinkPolicy.All;
        var prepared = await Wait(fixture.Previews.PrepareAsync(node, Token));
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, prepared.Status);

        preparation.Publish(snapshot, node, policy, prepared);

        Assert.True(preparation.TryReuse(snapshot, node, policy, out var reused));
        Assert.Same(prepared, reused);
        Assert.True(preparation.TryReuse(snapshot, node, new DaggerfallQuestLinkPolicy(true, true, true, true), out _));
        Assert.False(preparation.TryReuse(snapshot, fixture.Node("B.QRC"), policy, out _));
        Assert.False(preparation.TryReuse(snapshot, node, policy with { Records = false }, out _));
        preparation.Forget();
        Assert.False(preparation.TryReuse(snapshot, node, policy, out _));
        var unavailable = prepared with { Status = DaggerfallQuestPreparationStatus.Unavailable };
        preparation.Publish(snapshot, node, policy, unavailable);
        Assert.False(preparation.TryReuse(snapshot, node, policy, out _));
        preparation.Publish(snapshot, node, policy, prepared);
        await fixture.Browser.DisposeAsync();
        Assert.False(preparation.TryReuse(snapshot, node, policy, out _));
    }

    /// <summary>
    ///     A fault of the current run is its result's failure, never a supersession, and the run stays the latest, so
    ///     the host's gate shows it. ⛔ Rival: reporting every fault as superseded (the page would show nothing).
    /// </summary>
    [Fact]
    public async Task AFault_IsAFailure_NotASupersession()
    {
        var original = new IOException("Controlled selected-read failure.");
        var filesystem = new PreviewFilesystem();
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC")
            {
                throw original;
            }
        };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var preparation = new DaggerfallQuestPreparation();

        var result = await Wait(preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"),
            DaggerfallQuestLinkPolicy.All));

        Assert.Same(original, result.Failure);
        Assert.False(result.Superseded);
        Assert.Null(result.Preview);
        Assert.True(preparation.IsLatest(result.Version));
    }

    /// <summary>
    ///     A fault that arrives after a newer run superseded its run is still a failure, not a supersession, but no
    ///     longer the latest: the late error of the quest view readiness contract, which the host's gate drops by its
    ///     latest check. ⛔ Rival: reporting any fault of a canceled run as superseded.
    /// </summary>
    [Fact]
    public async Task ALateFault_IsAFailureThatIsNoLongerTheLatest()
    {
        var original = new IOException("Controlled late selected-read failure.");
        var filesystem = new PreviewFilesystem();
        var entered = Signal();
        var finish = Signal();
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC")
            {
                entered.TrySetResult();
                Block(finish.Task);
                throw original;
            }
        };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var preparation = new DaggerfallQuestPreparation();
        var older = preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All);
        try
        {
            await Wait(entered.Task);
            var newer = await Wait(preparation.RunAsync(fixture.Previews, fixture.Node("B.QRC"),
                DaggerfallQuestLinkPolicy.All));
            finish.TrySetResult();
            var late = await Wait(older);

            Assert.Same(original, late.Failure);
            Assert.False(late.Superseded);
            Assert.False(preparation.IsLatest(late.Version));
            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, newer.Preview!.Status);
            Assert.True(preparation.IsLatest(newer.Version));
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     A cancellation by a token that is not the run's is a failure (the service keeps it as a fault): only the
    ///     run's own token supersedes it. ⛔ Rival: treating every OperationCanceledException as superseded.
    /// </summary>
    [Fact]
    public async Task AForeignCancellation_IsAFailure()
    {
        using var unrelated = new CancellationTokenSource();
        await unrelated.CancelAsync();
        var original = new OperationCanceledException(unrelated.Token);
        var filesystem = new PreviewFilesystem();
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC")
            {
                throw original;
            }
        };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var preparation = new DaggerfallQuestPreparation();

        var result = await Wait(preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"),
            DaggerfallQuestLinkPolicy.All));

        Assert.Same(original, result.Failure);
        Assert.False(result.Superseded);
        Assert.True(preparation.IsLatest(result.Version));
    }

    /// <summary>
    ///     A clear cancels the run in flight and refuses every run asked for while it drains (superseded at once, never
    ///     the latest, reading nothing), so when it completes no run of the preparation reads the source; afterwards a
    ///     run is admitted again. ⛔ Rival: draining only the runs that existed when the clear began (the run asked for
    ///     during the drain would be admitted and would read B.QRC).
    /// </summary>
    [Fact]
    public async Task Clear_RefusesRunsWhileItDrains_ThenAdmitsAgain()
    {
        var (filesystem, entered, finish) = BlockingOneRead();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var preparation = new DaggerfallQuestPreparation();
        var run = preparation.RunAsync(fixture.Previews, fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All);
        try
        {
            await Wait(entered.Task);
            var clear = preparation.ClearAsync();
            var during = preparation.RunAsync(fixture.Previews, fixture.Node("B.QRC"), DaggerfallQuestLinkPolicy.All);

            Assert.False(clear.IsCompleted);
            Assert.True(during.IsCompletedSuccessfully);
            var refused = await during;
            Assert.True(refused.Superseded);
            Assert.False(preparation.IsLatest(refused.Version));
            finish.TrySetResult();
            await Wait(clear);
            Assert.True((await Wait(run)).Superseded);
            Assert.False(filesystem.Reads.ContainsKey("B.QRC"));
            var admitted = await Wait(preparation.RunAsync(fixture.Previews, fixture.Node("B.QRC"),
                DaggerfallQuestLinkPolicy.All));
            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, admitted.Preview!.Status);
            Assert.Equal(1, filesystem.Reads["B.QRC"]);
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     A filesystem whose first two reads of A.QRC block until released, signaling once both are blocked.
    /// </summary>
    private static (PreviewFilesystem Filesystem, TaskCompletionSource Both, TaskCompletionSource Finish)
        HoldingBothSlots()
    {
        var filesystem = new PreviewFilesystem();
        var both = Signal();
        var finish = Signal();
        var entered = 0;
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC" && Interlocked.Increment(ref entered) <= 2)
            {
                if (Volatile.Read(ref entered) == 2) both.TrySetResult();
                Block(finish.Task);
            }
        };
        return (filesystem, both, finish);
    }

    /// <summary>A filesystem whose reads of A.QRC block until released, signaling the first.</summary>
    private static (PreviewFilesystem Filesystem, TaskCompletionSource Entered, TaskCompletionSource Finish)
        BlockingOneRead()
    {
        var filesystem = new PreviewFilesystem();
        var entered = Signal();
        var finish = Signal();
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC")
            {
                entered.TrySetResult();
                Block(finish.Task);
            }
        };
        return (filesystem, entered, finish);
    }
}
