using System.Buffers.Binary;
using System.Collections.Concurrent;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Controlled scheduling and actual Bethesda adapter/source leases; no new production testing seam.</summary>
public sealed class DaggerfallQuestPreviewSourceTests
{
    private static readonly string[] UnlistedMovie = ["ANIM0008.VID"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Busy_HasNoThirdRead_AndSettlementCannotBeLostOrCanceledByAnotherWaiter()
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
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var first = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        var second = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        try
        {
            await Wait(both.Task);
            var busy = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
            Assert.Equal(DaggerfallQuestPreparationStatus.Busy, busy.Status);
            Assert.Equal(2, filesystem.Reads["A.QRC"]);
            using var superseded = CancellationTokenSource.CreateLinkedTokenSource(Token);
            var abandoned = fixture.Previews.WaitForSettlementAsync(busy.SettlementVersion, superseded.Token);
            var survivor = fixture.Previews.WaitForSettlementAsync(busy.SettlementVersion, Token);
            await superseded.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await abandoned);
            Assert.False(survivor.IsCompleted);
            finish.TrySetResult();
            await Wait(Task.WhenAll(first, second));
            await Wait(survivor);
            Assert.True(fixture.Previews.WaitForSettlementAsync(busy.SettlementVersion, Token).IsCompletedSuccessfully);
            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, (await first).Status);
            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, (await second).Status);
        }
        finally { finish.TrySetResult(); }
    }

    [Fact]
    public async Task Dispose_DrainsPublishedOuterPromiseBeforeEnsure_WithoutStartingReads()
    {
        var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var context = new HeldContext();
        var previous = SynchronizationContext.Current;
        Task<DaggerfallQuestPreview> operation;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        var disposal = fixture.Previews.DisposeAsync().AsTask();
        Assert.False(disposal.IsCompleted);
        Assert.False(fixture.Previews.IsRetired);
        Assert.Empty(filesystem.Reads);
        context.ReleaseOne();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Wait(operation));
        await Wait(disposal);
        Assert.True(fixture.Previews.IsRetired);
        Assert.Empty(filesystem.Reads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FinalLeaseFailure_IsRetained_OriginalOperationFailureSurvivesSuccessfulRetry(bool canceledCleanup)
    {
        var filesystem = new PreviewFilesystem { CleanupFailures = 2, CancelCleanup = canceledCleanup };
        var entered = Signal();
        var finish = Signal();
        filesystem.OnRead = path => { if (path == "A.QRC") { entered.TrySetResult(); Block(finish.Task); } };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        try
        {
            await Wait(entered.Task);
            await fixture.Browser.DisposeAsync();
            Assert.Equal(0, filesystem.CleanupAttempts);
            finish.TrySetResult();
            var failure = await Assert.ThrowsAsync<AggregateException>(async () => await Wait(operation));
            Assert.Contains(failure.Flatten().InnerExceptions, error => error is OperationCanceledException);
            if (!canceledCleanup)
                Assert.Contains(failure.Flatten().InnerExceptions, error => error is IOException);
            Assert.Equal(2, filesystem.CleanupAttempts);
            Assert.False(fixture.Previews.IsRetired);
            var rejected = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
            Assert.Equal(DaggerfallQuestPreparationStatus.CleanupRequired, rejected.Status);
            var reads = filesystem.Reads["A.QRC"];
            await fixture.Previews.DisposeAsync();
            Assert.True(fixture.Previews.IsRetired);
            Assert.Equal(3, filesystem.CleanupAttempts);
            Assert.Equal(1, filesystem.CleanupSuccesses);
            Assert.Equal(reads, filesystem.Reads["A.QRC"]);
            Assert.Same(failure, await Assert.ThrowsAsync<AggregateException>(async () => await operation));
        }
        finally { finish.TrySetResult(); }
    }

    [Fact]
    public async Task OverlappingDisposal_JoinsOneRetry_AndCleanupCallbackDoesNotHoldServiceGate()
    {
        var filesystem = new PreviewFilesystem { CleanupFailures = 2 };
        var reading = Signal();
        var finishRead = Signal();
        filesystem.OnRead = path => { if (path == "A.QRC") { reading.TrySetResult(); Block(finishRead.Task); } };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        await Wait(reading.Task);
        await fixture.Browser.DisposeAsync();
        finishRead.TrySetResult();
        await Assert.ThrowsAsync<AggregateException>(async () => await Wait(operation));
        var cleaning = Signal();
        var finishCleanup = Signal();
        filesystem.OnCleanup = () =>
        {
            // A different thread must acquire the gate while the external callback is running.
            Assert.False(Task.Run(() => fixture.Previews.IsRetired, Token).WaitAsync(TimeSpan.FromSeconds(10), Token)
                .GetAwaiter().GetResult());
            cleaning.TrySetResult();
            Block(finishCleanup.Task);
        };
        var attempt = Task.Run(async () => await fixture.Previews.DisposeAsync(), Token);
        try
        {
            await Wait(cleaning.Task);
            var joined1 = fixture.Previews.DisposeAsync().AsTask();
            var joined2 = fixture.Previews.DisposeAsync().AsTask();
            Assert.Same(joined1, joined2);
            Assert.False(joined1.IsCompleted);
            Assert.Equal(3, filesystem.CleanupAttempts);
            finishCleanup.TrySetResult();
            await Wait(Task.WhenAll(attempt, joined1));
            Assert.True(fixture.Previews.IsRetired);
        }
        finally { finishCleanup.TrySetResult(); }
    }

    [Fact]
    public async Task TwoWorkFailures_RemainIndependent_OnlyFinalSnapshotLeaseOwnsCleanup()
    {
        var filesystem = new PreviewFilesystem { CleanupFailures = 2 };
        var entered = new CountdownEvent(2);
        var finish = Signal();
        filesystem.OnRead = path =>
        {
            if (path != "A.QRC") return;
            entered.Signal();
            Block(finish.Task);
            throw new InvalidOperationException("Independent selected-read failure.");
        };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var first = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        var second = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        try
        {
            Assert.True(await Task.Run(() => entered.Wait(TimeSpan.FromSeconds(10), Token), Token));
            await fixture.Browser.DisposeAsync();
            finish.TrySetResult();
            var firstFailure = Record.ExceptionAsync(async () => await first);
            var secondFailure = Record.ExceptionAsync(async () => await second);
            Exception?[] failures = [await firstFailure, await secondFailure];
            Assert.All(failures, error => Assert.NotNull(error));
            Assert.Single(failures.OfType<InvalidOperationException>());
            var aggregate = Assert.Single(failures.OfType<AggregateException>());
            Assert.Contains(aggregate.Flatten().InnerExceptions, error => error is InvalidOperationException);
            Assert.Contains(aggregate.Flatten().InnerExceptions, error => error is IOException);
            Assert.Equal(2, filesystem.CleanupAttempts);
            await fixture.Previews.DisposeAsync();
            Assert.Equal(3, filesystem.CleanupAttempts);
        }
        finally { finish.TrySetResult(); entered.Dispose(); }
    }

    [Fact]
    public async Task SharedIndex_FirstSelectionCancellationDoesNotCancelSecondOrReplayBuilder()
    {
        var filesystem = new PreviewFilesystem();
        var entered = Signal();
        var finish = Signal();
        filesystem.OnRead = path => { if (path == "COUNT.DAT") { entered.TrySetResult(); Block(finish.Task); } };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        using var firstSelection = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var first = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), firstSelection.Token);
        try
        {
            await Wait(entered.Task);
            var second = fixture.Previews.PrepareAsync(fixture.Node("B.QRC"), Token);
            await firstSelection.CancelAsync();
            finish.TrySetResult();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Wait(first));
            Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, (await Wait(second)).Status);
            Assert.Equal(1, filesystem.Reads["COUNT.DAT"]);
        }
        finally { finish.TrySetResult(); }
    }

    [Fact]
    public async Task IndexOperationalFailure_IsCachedAsFailureUntilNewService()
    {
        var filesystem = new PreviewFilesystem();
        var original = new InvalidOperationException("Controlled optional-index failure.");
        filesystem.OnRead = path => { if (path == "COUNT.DAT") throw original; };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        Assert.Same(original, await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token)));
        Assert.Same(original, await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await fixture.Previews.PrepareAsync(fixture.Node("B.QRC"), Token)));
        Assert.Equal(1, filesystem.Reads["COUNT.DAT"]);
    }

    [Fact]
    public async Task UnrelatedCancellationException_RemainsFaulted()
    {
        var filesystem = new PreviewFilesystem();
        using var unrelated = new CancellationTokenSource();
        await unrelated.CancelAsync();
        var original = new OperationCanceledException(unrelated.Token);
        filesystem.OnRead = _ => throw original;
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Same(original, await Assert.ThrowsAsync<OperationCanceledException>(async () => await operation));
        Assert.True(operation.IsFaulted);
        Assert.False(operation.IsCanceled);
    }

    [Fact]
    public async Task PreAdmissionCancellation_AndCancellationAfterBoundedRead_DoNotPrepare()
    {
        var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        using var selection = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await selection.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), selection.Token));
        Assert.Empty(filesystem.Reads);
        using var afterRead = CancellationTokenSource.CreateLinkedTokenSource(Token);
        filesystem.OnRead = _ => afterRead.Cancel();
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), afterRead.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await operation);
        Assert.True(operation.IsCanceled);
        Assert.Single(filesystem.Reads);
        Assert.Equal(1, filesystem.Reads["A.QRC"]);
    }

    [Fact]
    public async Task ReentrantWorkerDisposal_PublishesAndJoinsWithoutWaitingUnderServiceGate()
    {
        var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        Task? retirement = null;
        filesystem.OnRead = _ =>
        {
            retirement = fixture.Previews.DisposeAsync().AsTask();
            Assert.False(retirement.IsCompleted);
            Assert.False(Task.Run(() => fixture.Previews.IsRetired, Token).WaitAsync(TimeSpan.FromSeconds(10), Token)
                .GetAwaiter().GetResult());
        };
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Wait(operation));
        Assert.NotNull(retirement);
        await Wait(retirement);
        Assert.True(fixture.Previews.IsRetired);
        Assert.Single(filesystem.Reads);
    }

    /// <summary>
    ///     Retirement requested inside the selected half's read stops the worker before the counterpart's read: the
    ///     read requests disposal and returns at once, without yielding to the thread pool, so no callback of the
    ///     retirement's CancelAsync has to have run. ⛔ Rival: a worker that tests only its linked token, which
    ///     CancelAsync cancels from a callback the pool runs later; against it this test fails almost always, not
    ///     always (the pool could run that callback before the worker reaches the counterpart). Control: exactly one
    ///     read, the operation ends canceled by the retirement (not the opening, not the selection) and the source
    ///     retires.
    /// </summary>
    [Fact]
    public async Task RetirementDuringRead_StopsBeforeCounterpartRead_WithoutWaitingForCallbacks()
    {
        // The fixture's session disposes it as well; this fake's Dispose only counts.
        using var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var opening = fixture.Browser.Current!.CancellationToken;
        Task? retirement = null;
        filesystem.OnRead = _ => retirement ??= fixture.Previews.DisposeAsync().AsTask();
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await Wait(operation));
        var canceled = await Assert.ThrowsAsync<TaskCanceledException>(async () => await operation);
        Assert.True(operation.IsCanceled);
        Assert.True(canceled.CancellationToken.IsCancellationRequested);
        Assert.False(opening.IsCancellationRequested);
        Assert.NotEqual(opening, canceled.CancellationToken);
        Assert.NotEqual(Token, canceled.CancellationToken);
        Assert.NotNull(retirement);
        await Wait(retirement);
        Assert.True(fixture.Previews.IsRetired);
        var read = Assert.Single(filesystem.Reads);
        Assert.Equal("A.QRC", read.Key);
        Assert.Equal(1, read.Value);
    }

    [Fact]
    public async Task DisposalDuringFinalCleanup_DrainsTheFullOperationBeforeRetryingItsOwner()
    {
        var filesystem = new PreviewFilesystem { CleanupFailures = 2 };
        var reading = Signal();
        var finishRead = Signal();
        var cleaning = Signal();
        var finishCleanup = Signal();
        filesystem.OnRead = path => { if (path == "A.QRC") { reading.TrySetResult(); Block(finishRead.Task); } };
        filesystem.OnCleanup = () => { cleaning.TrySetResult(); Block(finishCleanup.Task); };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        try
        {
            await Wait(reading.Task);
            await fixture.Browser.DisposeAsync();
            finishRead.TrySetResult();
            await Wait(cleaning.Task);
            var disposal = fixture.Previews.DisposeAsync().AsTask();
            Assert.False(disposal.IsCompleted);
            Assert.False(operation.IsCompleted);
            Assert.Equal(1, filesystem.CleanupAttempts);
            finishCleanup.TrySetResult();
            await Assert.ThrowsAsync<AggregateException>(async () => await Wait(operation));
            await Wait(disposal);
            Assert.True(fixture.Previews.IsRetired);
            Assert.Equal(3, filesystem.CleanupAttempts);
            Assert.Equal(1, filesystem.CleanupSuccesses);
        }
        finally { finishRead.TrySetResult(); finishCleanup.TrySetResult(); }
    }

    [Fact]
    public async Task SuccessfulTerminalRetry_DoesNotEraseOriginalWorkAndCleanupFailure()
    {
        var filesystem = new PreviewFilesystem { CleanupFailures = 1 };
        var reading = Signal();
        var finish = Signal();
        filesystem.OnRead = path => { if (path == "A.QRC") { reading.TrySetResult(); Block(finish.Task); } };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var operation = fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        try
        {
            await Wait(reading.Task);
            await fixture.Browser.DisposeAsync();
            finish.TrySetResult();
            var original = await Assert.ThrowsAsync<AggregateException>(async () => await Wait(operation));
            Assert.Contains(original.InnerExceptions, error => error is IOException);
            Assert.Equal(2, filesystem.CleanupAttempts);
            Assert.Equal(1, filesystem.CleanupSuccesses);
            await fixture.Previews.DisposeAsync();
            Assert.True(fixture.Previews.IsRetired);
            Assert.Equal(2, filesystem.CleanupAttempts);
            Assert.Same(original, await Assert.ThrowsAsync<AggregateException>(async () => await operation));
        }
        finally { finish.TrySetResult(); }
    }

    [Fact]
    public async Task SameStemAcrossParentsAndSnapshots_HasDistinctDocumentBindingAndCopiedOrigin()
    {
        var filesystem = new PreviewFilesystem();
        filesystem.Payloads["sub\\A.QRC"] = PreviewFixture.Text("different"u8.ToArray());
        filesystem.Payloads["sub\\A.QBN"] = new byte[60];
        await using var first = await PreviewFixture.CreateAsync(filesystem);
        await using var second = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        var root = await first.Previews.PrepareAsync(first.Node("A.QRC"), Token);
        var nested = await first.Previews.PrepareAsync(first.Node("sub\\A.QRC"), Token);
        var other = await second.Previews.PrepareAsync(second.Node("A.QRC"), Token);
        Assert.Equal(root.SourceId, nested.SourceId);
        Assert.NotEqual(root.SelectedPath, nested.SelectedPath);
        Assert.NotEqual(root.Text!.Sha256, nested.Text!.Sha256);
        Assert.NotSame(root.Document!.Document.Domain, nested.Document!.Document.Domain);
        Assert.NotEqual(root.SourceId, other.SourceId);
        Assert.NotEqual(root.ServiceId, other.ServiceId);
        await first.Browser.DisposeAsync();
        Assert.Equal(DaggerfallQuestPreparationStatus.Retired,
            (await first.Previews.PrepareAsync(first.Node("A.QRC"), Token)).Status);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, root.Status); // Detached data survives, never current authorization.
    }

    [Theory]
    [InlineData("A.QRC")]
    [InlineData("A.QBN")]
    public async Task UnavailableCounterpart_IsNotMissing_AndSelectedDisappearanceDoesNotSwitchHalves(string selected)
    {
        var filesystem = new PreviewFilesystem();
        var counterpart = selected.EndsWith("QRC", StringComparison.Ordinal) ? "A.QBN" : "A.QRC";
        filesystem.Unreadable.Add(counterpart);
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var result = await fixture.Previews.PrepareAsync(fixture.Node(selected), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Unavailable, result.Status);
        Assert.Null(result.Quest);
        Assert.Null(result.Document);
        Assert.Equal(DaggerfallQuestAvailability.Unavailable, selected.EndsWith("QRC", StringComparison.Ordinal)
            ? result.Program!.Availability : result.Text!.Availability);
        filesystem.Unreadable.Add(selected);
        var before = filesystem.Reads[counterpart];
        result = await fixture.Previews.PrepareAsync(fixture.Node(selected), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Unavailable, result.Status);
        Assert.Equal(before, filesystem.Reads[counterpart]);
    }

    [Fact]
    public async Task ActualReadableLayerProvenance_IsIndependentForEachHalf()
    {
        var upper = new PreviewFilesystem { Label = "upper" };
        var lower = new PreviewFilesystem { Label = "lower" };
        upper.Unreadable.Add("A.QRC");
        await using var fixture = await PreviewFixture.CreateAsync(new LayeredGameFileSystem([upper, lower]));
        var result = await fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, result.Status);
        Assert.Equal("lower", result.Text!.ActualSource);
        Assert.Equal("upper", result.Program!.ActualSource);
        Assert.Equal("A.QRC", result.Text.ActualPath);
        Assert.NotNull(result.Text.Sha256);
        Assert.Equal(DaggerfallQuestAvailability.NotPrepared, result.StartedBy);
        Assert.Equal(DaggerfallQuestAvailability.NotPrepared, result.ProbablePairing);
    }

    [Theory]
    [InlineData("../A.QRC")]
    [InlineData("/A.QRC")]
    [InlineData("C:\\A.QRC")]
    public async Task ForeignOrInvalidNode_DoesNotRead(string path)
    {
        var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var node = new AssetNode("A.QRC", path, AssetNodeKind.Text, 0);
        fixture.Source.Session.Root.AddChild(node);
        Assert.Equal(DaggerfallQuestPreparationStatus.InvalidInput,
            (await fixture.Previews.PrepareAsync(node, Token)).Status);
        var foreign = new AssetNode("A.QRC", "A.QRC", AssetNodeKind.Text, 0);
        Assert.Equal(DaggerfallQuestPreparationStatus.InvalidInput,
            (await fixture.Previews.PrepareAsync(foreign, Token)).Status);
        Assert.Empty(filesystem.Reads);
    }

    /// <summary>
    ///     Only a .QBN or .QRC leaf of a Daggerfall-profiled opening is a quest page candidate, by name alone: not
    ///     other text, a folder (one named like a quest included), an actor (its name is a display name, never a
    ///     file's), a leaf without an opening, or the same name in another game's source. ⛔ Rival: the name check
    ///     alone (the quest-named folder and actor would be claimed). Control: nothing is read.
    /// </summary>
    [Fact]
    public async Task IsCandidate_ClaimsQuestLeavesOfADaggerfallOpeningOnly()
    {
        var filesystem = new PreviewFilesystem();
        filesystem.Payloads["readme.txt"] = [1];
        filesystem.Payloads["QUESTS\\C.QBN"] = new byte[60];
        filesystem.Payloads["S0000003.QBN\\inner.txt"] = [1];
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        var arenaFiles = new PreviewFilesystem();
        await using var arena = new BrowserSession();
        await arena.ReplaceAsync(new BethesdaBrowseSource(new AssetBrowseSession(arenaFiles, "arena", "arena",
            AssetTreeBuilder.Build(arenaFiles, "arena"), GameProfiles.For(BethesdaGame.Arena))), Token);
        var snapshot = fixture.Browser.Current;
        var arenaQuest = ((BethesdaBrowseSource)arena.Current!.Source).Session.Root.Children
            .Single(child => child.Name == "A.QRC");

        Assert.True(DaggerfallQuestPreviewSource.IsCandidate(snapshot, fixture.Node("A.QRC")));
        Assert.True(DaggerfallQuestPreviewSource.IsCandidate(snapshot, fixture.Node("B.QBN")));
        Assert.True(DaggerfallQuestPreviewSource.IsCandidate(snapshot, fixture.Node("QUESTS\\C.QBN")));
        Assert.False(DaggerfallQuestPreviewSource.IsCandidate(snapshot, fixture.Node("readme.txt")));
        Assert.False(DaggerfallQuestPreviewSource.IsCandidate(snapshot, fixture.Node("QUESTS")));
        var questNamedFolder = fixture.Node("S0000003.QBN");
        Assert.Equal(AssetNodeKind.Folder, questNamedFolder.Kind);
        Assert.False(DaggerfallQuestPreviewSource.IsCandidate(snapshot, questNamedFolder));
        Assert.False(DaggerfallQuestPreviewSource.IsCandidate(snapshot,
            new AssetNode("S0000004.QBN", "S0000004.QBN", AssetNodeKind.Actor, 0)));
        Assert.False(DaggerfallQuestPreviewSource.IsCandidate(null, fixture.Node("A.QRC")));
        Assert.False(DaggerfallQuestPreviewSource.IsCandidate(arena.Current, arenaQuest));
        Assert.Throws<ArgumentNullException>(() => DaggerfallQuestPreviewSource.IsCandidate(snapshot, null!));
        Assert.Empty(filesystem.Reads);
        Assert.Empty(arenaFiles.Reads);
    }

    /// <summary>
    ///     The host's policy and this opening's fixed tree decide which links the document keeps: of two movies the
    ///     fresh catalog names, only the one the tree listed when it was built is an asset link (the other is a
    ///     display-only row), refused kinds take no occurrence, and record links follow the Records policy. ⛔ Rival:
    ///     trusting the catalog observation instead of the snapshot's tree.
    /// </summary>
    [Fact]
    public async Task PolicyAndFixedTree_DecideWhichLinksNavigate()
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QBN", DaggerfallQbnFixture.Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [DaggerfallQbnFixture.State(0, false, 0, DaggerfallQbnFixture.Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                DaggerfallQbnFixture.ActionRecord(50, 2, -1, DaggerfallQbnFixture.Reference(9, 0),
                    DaggerfallQbnFixture.Immediate(7)),
                DaggerfallQbnFixture.ActionRecord(50, 2, -1, DaggerfallQbnFixture.Reference(9, 0),
                    DaggerfallQbnFixture.Immediate(8))
            ]
        }));
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        directory.Write("ANIM0007.VID", [1]);
        await using var fixture = await PreviewFixture.CreateAsync(new LooseFileSystem(directory.Path));
        // Written after the fixed tree was built: the fresh catalog the index observes names it, the tree does not.
        directory.Write("ANIM0008.VID", [1]);
        var node = fixture.Node("A.QRC");

        var all = await fixture.Previews.PrepareAsync(node, DaggerfallQuestLinkPolicy.All, Token);
        var noAssets = await fixture.Previews.PrepareAsync(node,
            DaggerfallQuestLinkPolicy.All with { Assets = false }, Token);
        var noRecords = await fixture.Previews.PrepareAsync(node,
            DaggerfallQuestLinkPolicy.All with { Records = false }, Token);

        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, all.Status);
        Assert.Equal(2, all.View!.References.Count(reference =>
            reference is { Kind: DaggerfallQuestReferenceKind.Movie, Status: DaggerfallQuestReferenceStatus.Named }));
        Assert.Equal("ANIM0007.VID", Assert.Single(all.Document!.Targets,
            target => target.Kind == DaggerfallQuestLinkKind.Asset).FileName);
        Assert.Equal(2, Videos(all));
        Assert.DoesNotContain(noAssets.Document!.Targets, target => target.Kind == DaggerfallQuestLinkKind.Asset);
        Assert.Equal(2, Videos(noAssets));
        Assert.DoesNotContain(noRecords.Document!.Targets, target => target.Kind == DaggerfallQuestLinkKind.Record);
        Assert.Equal("ANIM0007.VID", Assert.Single(noRecords.Document.Targets,
            target => target.Kind == DaggerfallQuestLinkKind.Asset).FileName);
        Assert.Equal(all.Document.Document.Links.Count, noAssets.Document.Document.Links.Count);
        Assert.Equal(all.Document.Document.Links.Count, noRecords.Document.Document.Links.Count);
        // The page's links note learns what was refused: the movie the tree does not list, or every refused movie.
        Assert.Equal(UnlistedMovie, all.Document.Refused.Select(target => target.FileName));
        Assert.Equal(2, noAssets.Document.Refused.Count);
        Assert.All(noAssets.Document.Refused, target => Assert.Equal(DaggerfallQuestLinkKind.Asset, target.Kind));
    }

    private static int Videos(DaggerfallQuestPreview preview) => preview.Document!.Targets.Count(target =>
        target is { Kind: DaggerfallQuestLinkKind.Record, RecordType: DaggerfallRecordSource.VideoRecordType });

    internal static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal static void Block(Task task) => task.WaitAsync(TimeSpan.FromSeconds(10), Token).GetAwaiter().GetResult();
    internal static Task Wait(Task task) => task.WaitAsync(TimeSpan.FromSeconds(10), Token);
    internal static Task<T> Wait<T>(Task<T> task) => task.WaitAsync(TimeSpan.FromSeconds(10), Token);

    /// <summary>
    ///     Holds every continuation posted to it until a test releases it: where a test installs it, the preview
    ///     service's scheduling boundary (its Task.Yield before it links its tokens) waits for the test.
    /// </summary>
    internal sealed class HeldContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _callbacks = new();
        public override void Post(SendOrPostCallback d, object? state) => _callbacks.Enqueue((d, state));
        internal void ReleaseOne()
        {
            Assert.True(_callbacks.TryDequeue(out var item));
            item.Callback(item.State);
        }
    }
}

internal sealed class PreviewFixture : IAsyncDisposable
{
    private PreviewFixture(BrowserSession browser, BethesdaBrowseSource source, DaggerfallQbnBuild build)
    {
        Browser = browser;
        Source = source;
        Previews = new DaggerfallQuestPreviewSource(browser.Current!, build);
    }
    internal BrowserSession Browser { get; }
    internal BethesdaBrowseSource Source { get; }
    internal DaggerfallQuestPreviewSource Previews { get; }
    internal AssetNode Node(string path) => Find(Source.Session.Root, path)
        ?? throw new InvalidOperationException("Fixture node not found: " + path);
    private static AssetNode? Find(AssetNode node, string path) => node.VirtualPath.Equals(path, StringComparison.OrdinalIgnoreCase)
        ? node : node.Children.Select(child => Find(child, path)).FirstOrDefault(found => found is not null);

    internal static async Task<PreviewFixture> CreateAsync(IGameFileSystem filesystem,
        DaggerfallQbnBuild build = DaggerfallQbnBuild.Release107)
    {
        var root = AssetTreeBuilder.Build(filesystem, "quest preview fixture");
        var source = new BethesdaBrowseSource(new AssetBrowseSession(filesystem, "fixture", "fixture", root,
            GameProfiles.For(BethesdaGame.Daggerfall)));
        var browser = new BrowserSession();
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);
        return new PreviewFixture(browser, source, build);
    }

    public async ValueTask DisposeAsync()
    {
        await Previews.DisposeAsync();
        await Browser.DisposeAsync();
    }

    internal static byte[] Text(byte[] raw, int references = 1)
    {
        var header = checked((references + 1) * 6);
        var bytes = new byte[2 + header + raw.Length + 1];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, checked((ushort)header));
        for (var index = 0; index < references; index++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2 + index * 6), checked((ushort)index));
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 + index * 6), (uint)(2 + header));
        }
        raw.CopyTo(bytes, 2 + header);
        bytes[^1] = 0xFE;
        return bytes;
    }
}

/// <summary>Opaque source for scheduling/ownership controls; negative observation deliberately cannot trust it.</summary>
internal sealed class PreviewFilesystem : IGameFileSystem
{
    internal Dictionary<string, byte[]> Payloads { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A.QRC"] = PreviewFixture.Text("alpha"u8.ToArray()), ["A.QBN"] = new byte[60],
        ["B.QRC"] = PreviewFixture.Text("beta"u8.ToArray()), ["B.QBN"] = new byte[60]
    };
    internal HashSet<string> Unreadable { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal ConcurrentDictionary<string, int> Reads { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal Action<string>? OnRead { get; set; }
    internal Action? OnCleanup { get; set; }
    internal int CleanupFailures { get; set; }
    internal bool CancelCleanup { get; set; }
    internal int CleanupAttempts { get; private set; }
    internal int CleanupSuccesses { get; private set; }
    public string Label { get; init; } = "preview";
    public bool Exists(string path) => Payloads.ContainsKey(path);
    public GameFileEntry? TryStat(string path) => Payloads.TryGetValue(path, out var bytes)
        ? new GameFileEntry(path, bytes.Length, Label) : null;
    public byte[]? TryReadAllBytes(string path) => throw new InvalidOperationException("Unbounded read is forbidden in this control.");
    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
    {
        Reads.AddOrUpdate(path, 1, (_, count) => count + 1);
        OnRead?.Invoke(path);
        return !Unreadable.Contains(path) && Payloads.TryGetValue(path, out var bytes) && bytes.Length <= maximumBytes
            ? new GameFileReadResult(new GameFileEntry(path, bytes.Length, Label), bytes.ToArray()) : null;
    }
    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => Payloads
        .Where(pair => prefix is null || pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        .Select(pair => new GameFileEntry(pair.Key, pair.Value.Length, Label));
    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
        throw new InvalidOperationException("Opaque filesystem must not be used as complete negative evidence.");
    public void Dispose()
    {
        CleanupAttempts++;
        OnCleanup?.Invoke();
        if (CleanupFailures > 0)
        {
            CleanupFailures--;
#pragma warning disable S3877 // This fixture deliberately retains a failed owner for retry assertions.
            if (CancelCleanup)
                throw new OperationCanceledException(new CancellationToken(canceled: true));
            throw new IOException("Controlled filesystem release failure.");
#pragma warning restore S3877
        }
        CleanupSuccesses++;
    }
}
