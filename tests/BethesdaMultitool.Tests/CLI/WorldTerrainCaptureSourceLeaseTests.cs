using BethesdaMultitool.CLI.Rendering.World;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Portable source-retirement behavior, including failed admission cleanup and creating-thread retry.</summary>
public sealed class WorldTerrainCaptureSourceLeaseTests
{
    /// <summary>Taking ownership invokes no source code, and successful repeated retirement releases the source once.</summary>
    [Fact]
    public void ConstructionDoesNotDisposeAndSuccessfulRetirementIsIdempotent()
    {
        var source = new CountingSource();
        using var lease = new WorldTerrainCaptureSourceLease(source);
        try
        {
            Assert.Equal(0, source.Attempts);

            lease.Dispose();
            lease.Dispose();
            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();

            Assert.Equal(1, source.Attempts);
            Assert.Equal(1, source.Successes);
        }
        finally
        {
            Cleanup(lease, source);
        }
    }

    /// <summary>A failed source remains reachable for explicit retry and is not released twice after that retry succeeds.</summary>
    [Fact]
    public void FailedRetirementRemainsReachableUntilRetrySucceeds()
    {
        var source = new CountingSource { ThrowOnDispose = true };
        using var lease = new WorldTerrainCaptureSourceLease(source);
        try
        {
            Assert.Throws<IOException>(lease.Dispose);
            Assert.Equal(1, source.Attempts);
            Assert.Equal(0, source.Successes);
            source.ThrowOnDispose = false;

            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();
            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();
            lease.Dispose();

            Assert.Equal(2, source.Attempts);
            Assert.Equal(1, source.Successes);
        }
        finally
        {
            Cleanup(lease, source);
        }
    }

    /// <summary>Two failed owners are preserved; one retry stops at its first failure without discarding either owner.</summary>
    [Fact]
    public void TwoFailedOwnersSurviveAStoppedRetryAndBothEventuallyRetire()
    {
        var first = new CountingSource { ThrowOnDispose = true };
        var second = new CountingSource { ThrowOnDispose = true };
        using var firstLease = new WorldTerrainCaptureSourceLease(first);
        using var secondLease = new WorldTerrainCaptureSourceLease(second);
        try
        {
            Assert.Throws<IOException>(firstLease.Dispose);
            Assert.Throws<IOException>(secondLease.Dispose);

            Assert.Throws<IOException>(WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread);
            Assert.Equal(3, first.Attempts + second.Attempts);
            Assert.Equal(0, first.Successes + second.Successes);
            first.ThrowOnDispose = false;
            second.ThrowOnDispose = false;

            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();
            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();

            Assert.Equal(5, first.Attempts + second.Attempts);
            Assert.Equal(1, first.Successes);
            Assert.Equal(1, second.Successes);
        }
        finally
        {
            first.ThrowOnDispose = false;
            second.ThrowOnDispose = false;
            Cleanup(firstLease, first);
            Cleanup(secondLease, second);
        }
    }

    /// <summary>A successful direct retry removes the retained entry, so a later pending-list retry cannot release it again.</summary>
    [Fact]
    public void SuccessfulDirectRetryUnlinksThePendingOwner()
    {
        var source = new CountingSource { ThrowOnDispose = true };
        using var lease = new WorldTerrainCaptureSourceLease(source);
        try
        {
            Assert.Throws<IOException>(lease.Dispose);
            source.ThrowOnDispose = false;

            lease.Dispose();
            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();

            Assert.Equal(2, source.Attempts);
            Assert.Equal(1, source.Successes);
        }
        finally
        {
            Cleanup(lease, source);
        }
    }

    /// <summary>A foreign-thread retry leaves a retained source untouched until its creating thread retries it.</summary>
    [Fact]
    public void ForeignThreadCannotRetryTheCreatingThreadsSource()
    {
        var source = new CountingSource { ThrowOnDispose = true };
        using var lease = new WorldTerrainCaptureSourceLease(source);
        var ownerThread = Environment.CurrentManagedThreadId;
        try
        {
            Assert.Throws<IOException>(lease.Dispose);
            source.ThrowOnDispose = false;

            RunOnOtherThread(WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread);
            RunOnOtherThread(() => Assert.Throws<InvalidOperationException>(lease.Dispose));

            Assert.Equal(1, source.Attempts);
            Assert.Equal(0, source.Successes);
            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();
            Assert.Equal(2, source.Attempts);
            Assert.Equal(1, source.Successes);
            Assert.Equal(ownerThread, source.LastThread);
        }
        finally
        {
            Cleanup(lease, source);
        }
    }

    /// <summary>Recursive disposal or retry from the first source callback refuses without clearing ownership.</summary>
    /// <param name="retryPending">Whether the callback recursively retries the list instead of disposing its own lease.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FirstDisposalRejectsReentrancyAndRetainsTheSource(bool retryPending)
    {
        var source = new CountingSource();
        using var lease = new WorldTerrainCaptureSourceLease(source);
        source.OnDispose = retryPending
            ? WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread
            : lease.Dispose;
        try
        {
            Assert.Throws<InvalidOperationException>(lease.Dispose);
            Assert.Equal(1, source.Attempts);
            Assert.Equal(0, source.Successes);
            source.OnDispose = null;

            WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();
            lease.Dispose();

            Assert.Equal(2, source.Attempts);
            Assert.Equal(1, source.Successes);
        }
        finally
        {
            Cleanup(lease, source);
        }
    }

    /// <summary>A source callback allows another thread to inspect the retry list before that callback returns.</summary>
    [Fact]
    public void SourceCallbacksRunOutsideThePendingListLock()
    {
        var source = new CountingSource
        {
            OnDispose = () => RunOnOtherThread(WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread)
        };
        using var lease = new WorldTerrainCaptureSourceLease(source);
        try
        {
            lease.Dispose();

            Assert.Equal(1, source.Attempts);
            Assert.Equal(1, source.Successes);
        }
        finally
        {
            Cleanup(lease, source);
        }
    }

    /// <summary>Disarms a synthetic source and retires its lease and any remaining owner on the original test thread.</summary>
    /// <param name="lease">The test-owned source lease.</param>
    /// <param name="source">Its synthetic source.</param>
    private static void Cleanup(WorldTerrainCaptureSourceLease lease, CountingSource source)
    {
        source.ThrowOnDispose = false;
        source.OnDispose = null;
        lease.Dispose();
        WorldTerrainCaptureSourceLease.RetryPendingOnCurrentThread();
    }

    /// <summary>Runs a bounded foreign-thread action, propagating its failure to the test without polling or sleeps.</summary>
    /// <param name="action">The action to perform on another managed thread.</param>
    private static void RunOnOtherThread(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        })
        {
            IsBackground = true
        };
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "The source callback must not hold the retry-list lock.");
        Assert.Null(failure);
    }

    /// <summary>A synthetic source whose failed releases retain its state and whose successful releases are counted.</summary>
    private sealed class CountingSource : IDisposable
    {
        /// <summary>Every entered release, including a failed one.</summary>
        public int Attempts { get; private set; }

        /// <summary>Releases that completed successfully.</summary>
        public int Successes { get; private set; }

        /// <summary>The thread that last entered the source callback.</summary>
        public int LastThread { get; private set; }

        /// <summary>Whether a release must fail while retaining source state.</summary>
        public bool ThrowOnDispose { get; set; }

        /// <summary>An optional nested operation before release completes.</summary>
        public Action? OnDispose { get; set; }

        /// <inheritdoc />
        public void Dispose()
        {
            Attempts++;
            LastThread = Environment.CurrentManagedThreadId;
            OnDispose?.Invoke();
            if (ThrowOnDispose)
            {
                throw new IOException("Synthetic source retirement failed.");
            }

            Successes++;
        }
    }
}
