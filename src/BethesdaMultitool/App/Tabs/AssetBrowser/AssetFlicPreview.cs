using BethesdaMultitool.Core.AssetBrowse;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Playback;
using Windows.Media.Playback;

namespace BethesdaMultitool;

/// <summary>Owns one retained native FLC preview without changing the browser's existing dispatch.</summary>
/// <remarks>Use on the view dispatcher. Selection preparation, native retirement and the borrowed view have
/// distinct lifetimes. The application policy loops finite FLC input; the native probe verifies that behavior.</remarks>
internal sealed class AssetFlicPreview : IAsyncDisposable
{
    private readonly NativeMediaPreview _view;
    private readonly NativeMediaSession _media;
    private readonly List<object> _failedOwners = [];
    private CancellationTokenSource? _selection;
    private Task _work = Task.CompletedTask;
    private Task? _shutdown;
    private Exception? _retirementFailure;
    private long _revision;
    private bool _disposed;
    private bool _nativeRetired;

    /// <summary>Borrows the retained view, configured with exact canvas fit and no invented audio presentation.</summary>
    internal AssetFlicPreview(NativeMediaPreview view)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
        _view.Stretch = Stretch.Uniform;
        _view.IsAudioOnly = false;
        _view.ShowAudioWaveform = false;
        _media = new NativeMediaSession(view);
        _media.Failed += OnFailed;
    }

    /// <summary>The borrowed current player, for native observations rather than direct playback commands.</summary>
    internal MediaPlayer? Player => _media.Player;
    /// <summary>Exact adopted source metadata; no session remains owned by this transferred result.</summary>
    internal FlicPreviewPreparation? Current { get; private set; }
    /// <summary>Successful session retirement is required before the caller disposes its borrowed view.</summary>
    internal bool NativeResourcesRetired => _nativeRetired && _retirementFailure is null && _failedOwners.Count == 0;
    /// <summary>Reports only the current native player's actual failure on the owning dispatcher.</summary>
    internal event EventHandler<string>? Failed;

    /// <summary>Replaces exact source selection, returning detached legacy metadata only when still current.</summary>
    /// <param name="snapshot">Exact source opening retained through preparation and adopted decoded samples.</param>
    /// <param name="node">Builder-owned source leaf.</param>
    /// <param name="cancellationToken">The owning pane's selected-source lifetime.</param>
    /// <returns>Current prepared metadata (possibly legacy), or null after replacement/cancellation.</returns>
    internal Task<FlicPreviewPreparation?> ShowAsync(BrowserSnapshot snapshot, AssetNode node,
        CancellationToken cancellationToken = default)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowRetirementFailure();
        var predecessor = _work;
        var previousCancellation = _selection;
        var selection = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken, cancellationToken);
        var revision = ++_revision;
        var completion = new TaskCompletionSource<FlicPreviewPreparation?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _selection = selection;
        _work = completion.Task; // Publish every owner before any cancellation callback can reenter.
        Exception? cancellationFailure = null;
        try { previousCancellation?.Cancel(); }
        catch (Exception failure) { cancellationFailure = failure; }
        _ = ShowCoreAsync(predecessor, previousCancellation, selection, revision, snapshot, node,
            cancellationFailure, completion);
        return completion.Task;
    }

    /// <summary>Uses Shared's coordinated native playback intent; initial adoption remains paused.</summary>
    internal void Play() { VerifyAccess(); _media.Play(); }
    /// <summary>Cancels pending native seek-resume intent and pauses the current player.</summary>
    internal void Pause() { VerifyAccess(); _media.Pause(); }
    /// <summary>Uses the actual decoded seek coordinator for explicit seek and replay.</summary>
    internal void Seek(TimeSpan position, bool resumePlayback = false)
    {
        VerifyAccess();
        _media.Seek(position, resumePlayback);
    }

    /// <summary>Cancels the current selection and drains its CPU/native work before releasing a browser source.</summary>
    internal Task ClearAsync()
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        var predecessor = _work;
        var selection = _selection;
        _selection = null;
        ++_revision;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _work = completion.Task;
        Exception? failure = null;
        try { selection?.Cancel(); }
        catch (Exception error) { failure = error; }
        _ = ClearCoreAsync(predecessor, selection, failure, completion);
        return completion.Task;
    }

    /// <summary>Closes admission synchronously and observes one terminal cleanup without an implicit retry.</summary>
    public ValueTask DisposeAsync()
    {
        VerifyAccess();
        if (_shutdown is not null) { return new ValueTask(_shutdown); }
        _disposed = true;
        ++_revision;
        var pending = _work;
        var selection = _selection;
        _selection = null;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _shutdown = completion.Task;
        Exception? failure = null;
        try { selection?.Cancel(); }
        catch (Exception error) { failure = error; }
        _ = DisposeCoreAsync(pending, selection, failure, completion);
        return new ValueTask(completion.Task);
    }

    /// <summary>Serializes replacements while the latest published identity independently cancels obsolete preparation.</summary>
    private async Task ShowCoreAsync(Task predecessor, CancellationTokenSource? previousCancellation,
        CancellationTokenSource selection, long revision, BrowserSnapshot snapshot, AssetNode node,
        Exception? cancellationFailure, TaskCompletionSource<FlicPreviewPreparation?> completion)
    {
        FlicPreviewPreparation? prepared = null;
        var nativeAttempted = false;
        try
        {
            try { await predecessor; } catch { /* The prior caller owns its preparation error. Retirement faults stay below. */ }
            previousCancellation?.Dispose();
            if (cancellationFailure is not null) { throw cancellationFailure; }
            ThrowRetirementFailure();
            if (!IsCurrent(revision, selection, snapshot)) { completion.TrySetResult(null); return; }
            await ClearNativeAsync();
            if (!IsCurrent(revision, selection, snapshot)) { completion.TrySetResult(null); return; }
            prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, selection.Token);
            if (!IsCurrent(revision, selection, snapshot)) { await RetirePreparationAsync(prepared); completion.TrySetResult(null); return; }
            if (prepared.DecodedSession is { } session)
            {
                var format = session.Description.Tracks[0].Video!;
                nativeAttempted = true;
                await _media.ReplaceAsync(token =>
                {
                    token.ThrowIfCancellationRequested();
                    if (!IsCurrent(revision, selection, snapshot)) { throw new OperationCanceledException(selection.Token); }
                    var input = PreparedMediaInput.FromDecoded(session, maximumBufferedSamples: 2,
                        maximumBufferedBytes: checked(2L * format.StoredWidth * format.StoredHeight * 8));
                    prepared.TakeDecodedSession(); // The successful bridge now owns the entire source-lease chain.
                    return Task.FromResult(input);
                }, autoPlay: false, cancellationToken: selection.Token);
                if (!IsCurrent(revision, selection, snapshot))
                {
                    await ClearNativeAsync();
                    await RetirePreparationAsync(prepared);
                    completion.TrySetResult(null);
                    return;
                }
                if (_media.Player is not { } player) { throw new InvalidOperationException("FLC native adoption produced no player."); }
                player.IsLoopingEnabled = true;
                Current = prepared;
            }
            await RetirePreparationAsync(prepared); // Transferred or legacy results contain no live prerequisites.
            completion.TrySetResult(prepared);
        }
        catch (Exception failure)
        {
            // Preserve the original failed preparation before additional native cleanup wraps its exception.
            if (failure.Data["RetainedFlicPreparation"] is { } retained)
            {
                _failedOwners.Add(retained);
                _retirementFailure ??= failure;
            }
            if (nativeAttempted && _retirementFailure is null)
            {
                try { await ClearNativeAsync(); }
                catch (Exception cleanup) { failure = new AggregateException(failure, cleanup); }
            }
            if (prepared is not null)
            {
                try { await RetirePreparationAsync(prepared); }
                catch (Exception cleanup) { failure = new AggregateException(failure, cleanup); }
            }
            if (failure is OperationCanceledException && selection.IsCancellationRequested && _retirementFailure is null)
            {
                completion.TrySetResult(null);
            }
            else { completion.TrySetException(failure); }
        }
    }

    /// <summary>Checks the exact published selection and source cancellation after every asynchronous boundary.</summary>
    private bool IsCurrent(long revision, CancellationTokenSource selection, BrowserSnapshot snapshot) =>
        !_disposed && revision == _revision && ReferenceEquals(selection, _selection) &&
        !selection.IsCancellationRequested && !snapshot.CancellationToken.IsCancellationRequested;

    /// <summary>Clears native resources and retains any failed native owner as a permanent admission barrier.</summary>
    private async Task ClearNativeAsync()
    {
        ThrowRetirementFailure();
        try { await _media.ClearAsync(); Current = null; }
        catch (Exception failure) { _retirementFailure = failure; throw; }
    }

    /// <summary>Observes one preparation's terminal cleanup and retains failures without retrying its prerequisite.</summary>
    private async Task RetirePreparationAsync(FlicPreviewPreparation prepared)
    {
        try { await prepared.DisposeAsync(); }
        catch (Exception failure)
        {
            if (!_failedOwners.Contains(prepared)) { _failedOwners.Add(prepared); }
            _retirementFailure ??= failure;
            throw;
        }
    }

    /// <summary>Drains the published predecessor before native clear, including when ordinary preparation failed.</summary>
    private async Task ClearCoreAsync(Task predecessor, CancellationTokenSource? selection, Exception? failure,
        TaskCompletionSource completion)
    {
        try
        {
            try { await predecessor; } catch { /* Preserve terminal retirement failures separately. */ }
            selection?.Dispose();
            await ClearNativeAsync();
            if (failure is not null) { throw failure; }
            completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }

    /// <summary>Attempts session shutdown independently of preparation failure, retaining all failed owners.</summary>
    private async Task DisposeCoreAsync(Task pending, CancellationTokenSource? selection, Exception? failure,
        TaskCompletionSource completion)
    {
        try { await pending; } catch (Exception error) { failure = Combine(failure, error); }
        selection?.Dispose();
        try { await _media.DisposeAsync(); _nativeRetired = true; }
        catch (Exception error) { _retirementFailure ??= error; failure = Combine(failure, error); }
        if (_nativeRetired)
        {
            _media.Failed -= OnFailed;
            Current = null;
        }
        if (_retirementFailure is { } retained) { failure = Combine(failure, retained); }
        if (failure is not null) { completion.TrySetException(failure); return; }
        completion.TrySetResult();
    }

    /// <summary>Preserves both independent cleanup failures instead of replacing the first failure.</summary>
    private static Exception Combine(Exception? previous, Exception next) =>
        previous is null ? next : new AggregateException(previous, next);

    /// <summary>Blocks replacement after actual retirement failure without starting cleanup again.</summary>
    private void ThrowRetirementFailure()
    {
        if (_retirementFailure is { } failure) { throw new InvalidOperationException("FLC prerequisites remain retained after failed retirement.", failure); }
    }

    /// <summary>Forwards only current-player failures supplied by Shared on the owning dispatcher.</summary>
    private void OnFailed(object? sender, string message) { if (!_disposed) { Failed?.Invoke(this, message); } }

    /// <summary>Rejects foreign-thread mutation of native controls and selection ownership.</summary>
    private void VerifyAccess()
    {
        if (!_view.DispatcherQueue.HasThreadAccess) { throw new InvalidOperationException("FLC preview ownership requires its dispatcher."); }
    }
}
