// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Exercises the production authority across delayed preparation and native acknowledgement.</summary>
public sealed class NpcHavokPreviewSelectionTests
{
    private const uint Actor = 0x1C196;
    private static readonly BethesdaViewerHavokSelection First = new("idle-a.hkx", "rig-a.hkx", 0);
    private static readonly BethesdaViewerHavokSelection Second = new("idle-b.hkx", "rig-b.hkx", 0);

    [Fact]
    public async Task PendingChoiceRequiresItsExactPreparedSceneAndNativeReady()
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var request = selection.BeginSelection(source, Actor, false, Second);
        var scene = Scene("candidate");
        Assert.Same(First, selection.Accepted);
        Assert.False(selection.TryCommit(request, scene, true));
        Assert.Same(scene, await selection.PrepareAsync(request, _ => Task.FromResult<BethesdaViewerScene?>(scene), Token));
        Assert.False(selection.TryCommit(request, Scene("another instance"), true));
        Assert.False(selection.TryCommit(request, scene, false));
        Assert.Same(First, selection.Accepted);
        Assert.True(selection.TryCommit(request, scene, true));
        Assert.Same(Second, selection.Accepted);
        selection.Discard(request);
        Assert.True(selection.IsCurrent(request, source, Actor, false));
        Assert.Same(Second, selection.Accepted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RejectedPreparationKeepsAcceptedChoiceIncludingDefaultClear(bool clear)
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var request = selection.BeginSelection(source, Actor, false, clear ? null : Second);
        var completion = Completion();
        var preparing = selection.PrepareAsync(request, _ => completion.Task, Token);
        Assert.Same(First, selection.Accepted);
        completion.SetException(new InvalidDataException("The selected original pair cannot bind."));
        await Assert.ThrowsAsync<InvalidDataException>(() => preparing);
        selection.Discard(request);
        Assert.Same(First, selection.Accepted);
        Assert.Same(First, selection.BeginReload(source, Actor, false).Choice);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancellationAfterPreparationRetiresDoesNotAdoptItsChoice(bool clear)
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var request = selection.BeginSelection(source, Actor, false, clear ? null : Second);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var completion = Completion();
        var preparing = selection.PrepareAsync(request, _ => completion.Task, cancellation.Token);
        await cancellation.CancelAsync();
        var scene = Scene("retired canceled preparation");
        completion.SetResult(scene);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => preparing);
        Assert.False(selection.TryCommit(request, scene, true));
        selection.Discard(request);
        Assert.Same(First, selection.Accepted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NullSceneCannotCommitOrClearAcceptedChoice(bool clear)
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var request = selection.BeginSelection(source, Actor, false, clear ? null : Second);
        Assert.Null(await selection.PrepareAsync(request, _ => Task.FromResult<BethesdaViewerScene?>(null), Token));
        Assert.False(selection.TryCommit(request, null, true));
        selection.Discard(request);
        Assert.Same(First, selection.Accepted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NewerIntentWinsWhenEarlierPreparationFinishesLast(bool clear)
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var old = selection.BeginSelection(source, Actor, false, clear ? null : Second);
        var completion = Completion();
        var preparing = selection.PrepareAsync(old, _ => completion.Task, Token);
        var current = selection.BeginReload(source, Actor, false);
        var currentScene = Scene("accepted reload");
        await selection.PrepareAsync(current, _ => Task.FromResult<BethesdaViewerScene?>(currentScene), Token);
        completion.SetResult(Scene("stale candidate"));
        Assert.Null(await preparing.WaitAsync(TimeSpan.FromSeconds(10), Token));
        selection.Discard(old);
        Assert.True(selection.TryCommit(current, currentScene, true));
        Assert.Same(First, selection.Accepted);
        Assert.False(selection.IsCurrent(old, source, Actor, false));
    }

    [Fact]
    public async Task ResetDuringDrainPreventsSourceReadAndLatePublication()
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var request = selection.BeginSelection(source, Actor, false, Second);
        selection.Reset();
        var called = false;
        Assert.Null(await selection.PrepareAsync(request, _ =>
        {
            called = true;
            return Task.FromResult<BethesdaViewerScene?>(Scene("wrong owner"));
        }, Token));
        Assert.False(called);
        Assert.False(selection.IsCurrent(request, source, Actor, false));
        Assert.Null(selection.Accepted);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task ReplacementSourceOrActorCannotInheritOrAdmitPreviousChoice(
        bool replaceSource, bool replaceActor, bool replaceFamily)
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var old = selection.BeginSelection(source, Actor, false, Second);
        var completion = Completion();
        var preparing = selection.PrepareAsync(old, _ => completion.Task, Token);
        var nextSource = replaceSource ? new object() : source;
        var nextActor = replaceActor ? Actor + 1 : Actor;
        var current = selection.BeginReload(nextSource, nextActor, replaceFamily);
        var oldScene = Scene("old source");
        completion.SetResult(oldScene);
        Assert.Null(await preparing.WaitAsync(TimeSpan.FromSeconds(10), Token));
        Assert.False(selection.TryCommit(old, oldScene, true));
        Assert.Null(current.Choice);
        Assert.Null(selection.Accepted);
        Assert.False(selection.IsCurrent(old, nextSource, nextActor, replaceFamily));
        Assert.True(selection.IsCurrent(current, nextSource, nextActor, replaceFamily));
    }

    [Fact]
    public async Task DefaultClearIsCommittedOnlyAfterItsOwnNativeAcknowledgement()
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var request = selection.BeginSelection(source, Actor, false, null);
        Assert.True(request.ChangesSelection);
        var scene = Scene("source default");
        await selection.PrepareAsync(request, _ => Task.FromResult<BethesdaViewerScene?>(scene), Token);
        Assert.False(selection.TryCommit(request, scene, false));
        Assert.Same(First, selection.Accepted);
        Assert.True(selection.TryCommit(request, scene, true));
        Assert.Null(selection.Accepted);
        Assert.Null(selection.BeginReload(source, Actor, false).Choice);
    }

    [Fact]
    public async Task CanceledBeforePreparationNeverCallsTheReader()
    {
        var selection = new NpcHavokPreviewSelection();
        var request = selection.BeginSelection(new object(), Actor, false, Second);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var called = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => selection.PrepareAsync(request, _ =>
        {
            called = true;
            return Task.FromResult<BethesdaViewerScene?>(Scene("unused"));
        }, cancellation.Token));
        Assert.False(called);
        Assert.Null(selection.Accepted);
    }

    [Fact]
    public async Task DiscardedNativeCandidateCannotCommitAfterALateReadyNotification()
    {
        var source = new object();
        var selection = new NpcHavokPreviewSelection();
        await AcceptAsync(selection, source, First);
        var request = selection.BeginSelection(source, Actor, false, Second);
        var scene = Scene("rejected native candidate");
        await selection.PrepareAsync(request, _ => Task.FromResult<BethesdaViewerScene?>(scene), Token);
        selection.Discard(request);
        Assert.False(selection.TryCommit(request, scene, true));
        Assert.Same(First, selection.Accepted);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BethesdaViewerScene Scene(string label) => new(label, BethesdaViewerScenePurpose.NpcAppearance);

    private static TaskCompletionSource<BethesdaViewerScene?> Completion() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task AcceptAsync(NpcHavokPreviewSelection selection, object source,
        BethesdaViewerHavokSelection choice)
    {
        var request = selection.BeginSelection(source, Actor, false, choice);
        var scene = Scene("accepted");
        await selection.PrepareAsync(request, _ => Task.FromResult<BethesdaViewerScene?>(scene), Token);
        Assert.True(selection.TryCommit(request, scene, true));
    }
}
