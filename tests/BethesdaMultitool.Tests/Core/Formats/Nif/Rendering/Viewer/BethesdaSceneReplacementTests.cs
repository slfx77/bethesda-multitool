using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class BethesdaSceneReplacementTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefusedCandidateRestoresTheRetainedOwnerBeforeRetirement(bool initializationInProgress)
    {
        using var fixture = new ReplacementFixture();
        fixture.Operating = initializationInProgress;
        fixture.Lifetime.Reject("The candidate cannot be rendered.");

        var outcome = await CompleteAsync(fixture.Lifetime.Completion);
        Assert.False(outcome.Ready);
        Assert.Equal("The candidate cannot be rendered.", outcome.Message);
        var rollback = fixture.Lifetime.RollbackAsync();
        if (initializationInProgress)
        {
            Assert.False(rollback.IsCompleted);
            Assert.Equal(0, fixture.RestoreCount);
            Assert.Equal(0, fixture.Candidate.DisposeAttempts);
            fixture.Operating = false;
            fixture.Lifetime.Advance();
        }
        await CompleteAsync(rollback);

        Assert.Same(fixture.AcceptedState, fixture.PresentedState);
        Assert.Equal(1, fixture.RestoreCount);
        Assert.True(fixture.RestoredBeforeCandidateRetirement);
        Assert.Equal(0, fixture.Previous.DisposeAttempts);
        Assert.Equal(1, fixture.Candidate.DisposeAttempts);
        Assert.False(fixture.Lifetime.TryCommit());
    }

    [Fact]
    public async Task CommitRequiresTheCandidatesCompletedPresentation()
    {
        using var fixture = new ReplacementFixture();
        Assert.False(fixture.Lifetime.TryCommit());
        fixture.Operating = true;
        fixture.Lifetime.Presented();
        Assert.False(fixture.Lifetime.Completion.IsCompleted);
        Assert.False(fixture.Lifetime.TryCommit());

        fixture.Operating = false;
        fixture.Lifetime.Presented();
        Assert.True((await CompleteAsync(fixture.Lifetime.Completion)).Ready);
        Assert.True(fixture.Lifetime.TryCommit());
        Assert.False(fixture.Lifetime.TryCommit());
        await CompleteAsync(fixture.Lifetime.RollbackAsync());

        Assert.Equal(1, fixture.Previous.DisposeAttempts);
        Assert.Equal(0, fixture.Candidate.DisposeAttempts);
        Assert.Equal(0, fixture.RestoreCount);
        Assert.Same(fixture.CandidateState, fixture.PresentedState);
    }

    [Fact]
    public async Task FrameRefusalDefersRestoreAndRetirementUntilTheOperationEnds()
    {
        using var fixture = new ReplacementFixture();
        fixture.Operating = true;
        fixture.Lifetime.Reject("First frame refused.");
        var rollback = fixture.Lifetime.RollbackAsync();
        fixture.Lifetime.Advance();

        Assert.False(rollback.IsCompleted);
        Assert.Equal(0, fixture.RestoreCount);
        Assert.Equal(0, fixture.Candidate.DisposeAttempts);
        Assert.Equal(0, fixture.Previous.DisposeAttempts);

        fixture.Operating = false;
        fixture.Lifetime.Advance();
        await CompleteAsync(rollback);
        Assert.Equal(1, fixture.RestoreCount);
        Assert.Equal(1, fixture.Candidate.DisposeAttempts);
        Assert.Equal(0, fixture.Previous.DisposeAttempts);
    }

    [Fact]
    public async Task CancellationAfterPresentStillRestoresTheUncommittedSession()
    {
        using var fixture = new ReplacementFixture();
        fixture.Lifetime.Presented();
        Assert.True((await CompleteAsync(fixture.Lifetime.Completion)).Ready);

        await CompleteAsync(fixture.Lifetime.RollbackAsync());

        Assert.Same(fixture.AcceptedState, fixture.PresentedState);
        Assert.Equal(1, fixture.Candidate.DisposeAttempts);
        Assert.Equal(0, fixture.Previous.DisposeAttempts);
        Assert.False(fixture.Lifetime.TryCommit());
    }

    [Fact]
    public async Task SourceReplacementRejectsLateCompletionWithoutRestoringTheOldSource()
    {
        using var fixture = new ReplacementFixture();
        var replacementSource = new object();
        fixture.PresentedState = replacementSource;
        fixture.Lifetime.Abandon("Another source replaced this choice.");
        fixture.Lifetime.Presented();
        fixture.Lifetime.Reject("A late candidate error.");
        await CompleteAsync(fixture.Lifetime.RollbackAsync());

        Assert.False((await CompleteAsync(fixture.Lifetime.Completion)).Ready);
        Assert.False(fixture.Lifetime.TryCommit());
        Assert.Same(replacementSource, fixture.PresentedState);
        Assert.Equal(0, fixture.RestoreCount);
        Assert.Equal(1, fixture.Previous.DisposeAttempts);
        Assert.Equal(0, fixture.Candidate.DisposeAttempts);
    }

    [Fact]
    public async Task TerminalDeviceFailureDoesNotAttemptToRestoreOldGpuResources()
    {
        using var fixture = new ReplacementFixture();
        fixture.Operating = true;
        fixture.Lifetime.Abandon("The shared graphics device is terminal.");
        var retirement = fixture.Lifetime.RollbackAsync();
        Assert.False((await CompleteAsync(fixture.Lifetime.Completion)).Ready);
        Assert.False(retirement.IsCompleted);
        Assert.Equal(0, fixture.RestoreCount);
        Assert.Equal(0, fixture.Previous.DisposeAttempts);

        fixture.Operating = false;
        fixture.Lifetime.Advance();
        await CompleteAsync(retirement);
        Assert.Equal(1, fixture.Previous.DisposeAttempts);
        Assert.Equal(0, fixture.Candidate.DisposeAttempts);
        Assert.Equal(0, fixture.RestoreCount);
    }

    [Fact]
    public async Task FailedCandidateRetirementKeepsTheRestoredStateAndRetriesItsExactOwner()
    {
        using var fixture = new ReplacementFixture();
        fixture.Candidate.FailuresRemaining = 1;

        await Assert.ThrowsAsync<IOException>(() => CompleteAsync(fixture.Lifetime.RollbackAsync()));

        Assert.Same(fixture.AcceptedState, fixture.PresentedState);
        Assert.True(fixture.Lifetime.HasPendingRetirement);
        Assert.Equal(1, fixture.RestoreCount);
        Assert.Equal(1, fixture.Candidate.DisposeAttempts);
        Assert.Equal(0, fixture.Previous.DisposeAttempts);

        await CompleteAsync(fixture.Lifetime.RollbackAsync());
        Assert.False(fixture.Lifetime.HasPendingRetirement);
        Assert.Null(fixture.Lifetime.RetirementFailure);
        Assert.Equal(1, fixture.RestoreCount);
        Assert.Equal(2, fixture.Candidate.DisposeAttempts);
        Assert.Equal(0, fixture.Previous.DisposeAttempts);
    }

    [Fact]
    public async Task FailedOldSessionRetirementDoesNotUndoSuccessfulAdmission()
    {
        using var fixture = new ReplacementFixture();
        fixture.Previous.FailuresRemaining = 1;
        fixture.Lifetime.Presented();

        Assert.True(fixture.Lifetime.TryCommit());
        Assert.True(fixture.Lifetime.HasPendingRetirement);
        Assert.IsType<IOException>(fixture.Lifetime.RetirementFailure);
        await CompleteAsync(fixture.Lifetime.RollbackAsync());
        Assert.Equal(1, fixture.Previous.DisposeAttempts);
        Assert.Equal(0, fixture.RestoreCount);
        Assert.Equal(0, fixture.Candidate.DisposeAttempts);

        fixture.Lifetime.Advance();
        Assert.False(fixture.Lifetime.HasPendingRetirement);
        Assert.Equal(2, fixture.Previous.DisposeAttempts);
        Assert.Equal(0, fixture.Candidate.DisposeAttempts);
    }

    [Fact]
    public async Task SourceReplacementDuringDeferredRollbackCannotRestoreStaleState()
    {
        using var fixture = new ReplacementFixture();
        fixture.Operating = true;
        var rollback = fixture.Lifetime.RollbackAsync();
        fixture.Lifetime.Abandon("The original source was retired.");
        var newSource = new object();
        fixture.PresentedState = newSource;

        fixture.Operating = false;
        fixture.Lifetime.Advance();
        await CompleteAsync(rollback);

        Assert.Same(newSource, fixture.PresentedState);
        Assert.Equal(0, fixture.RestoreCount);
        Assert.Equal(1, fixture.Previous.DisposeAttempts);
        Assert.Equal(0, fixture.Candidate.DisposeAttempts);
    }

    [Fact]
    public async Task RepeatedRefusalAndBoundaryNotificationsRetireEachOwnerOnlyOnce()
    {
        using var fixture = new ReplacementFixture();
        fixture.Lifetime.Reject("The original failure.");
        fixture.Lifetime.Advance();
        fixture.Lifetime.Reject("A late failure.");
        fixture.Lifetime.Presented();
        fixture.Lifetime.Advance();
        await CompleteAsync(fixture.Lifetime.RollbackAsync());

        Assert.Equal("The original failure.", (await CompleteAsync(fixture.Lifetime.Completion)).Message);
        Assert.Equal(1, fixture.RestoreCount);
        Assert.Equal(1, fixture.Candidate.DisposeAttempts);
        Assert.Equal(0, fixture.Previous.DisposeAttempts);
    }

    private static Task CompleteAsync(Task task) =>
        task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    private static Task<T> CompleteAsync<T>(Task<T> task) =>
        task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

    private sealed class ReplacementFixture : IDisposable
    {
        internal readonly SessionOwner Previous = new();
        internal readonly SessionOwner Candidate = new();
        internal readonly object AcceptedState = new();
        internal readonly object CandidateState = new();
        internal readonly BethesdaSceneReplacement Lifetime;
        internal object PresentedState;
        internal bool Operating;
        internal int RestoreCount;
        internal bool RestoredBeforeCandidateRetirement;

        internal ReplacementFixture()
        {
            PresentedState = CandidateState;
            Lifetime = new BethesdaSceneReplacement(Previous, Candidate, () => Operating, () =>
            {
                RestoreCount++;
                RestoredBeforeCandidateRetirement = Candidate.DisposeAttempts == 0;
                PresentedState = AcceptedState;
            });
        }

        public void Dispose()
        {
            Operating = false;
            Previous.FailuresRemaining = 0;
            Candidate.FailuresRemaining = 0;
            Lifetime.Dispose();
            if (!Previous.Disposed)
            {
                Previous.Dispose();
            }
            if (!Candidate.Disposed)
            {
                Candidate.Dispose();
            }
        }
    }

    private sealed class SessionOwner : IDisposable
    {
        internal bool Disposed;
        internal int DisposeAttempts;
        internal int FailuresRemaining;

        public void Dispose()
        {
            DisposeAttempts++;
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                throw new IOException("The native owner still requires retirement.");
            }

            Disposed = true;
        }
    }
}
