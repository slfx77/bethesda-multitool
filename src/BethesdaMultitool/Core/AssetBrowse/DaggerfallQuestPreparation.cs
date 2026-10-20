using System.Diagnostics.CodeAnalysis;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The result of one quest page preparation run: the preview the service returned, or the failure it raised, or
///     <see cref="Superseded" /> when a newer selection, a hidden page or the source's close canceled the run first.
/// </summary>
/// <param name="Version">
///     The run's version; only the latest one may publish (<see cref="DaggerfallQuestPreparation.IsLatest" />).
/// </param>
/// <param name="Preview">The service's result, or null after a failure or a supersession.</param>
/// <param name="Failure">The fault the service raised (an unrelated cancellation included), or null.</param>
/// <param name="Superseded">Whether the run's own token canceled it.</param>
internal sealed record DaggerfallQuestPreparationResult(long Version, DaggerfallQuestPreview? Preview,
    Exception? Failure, bool Superseded);

/// <summary>
///     One quest page's latest-only preparation over the preview service's admission
///     (<see cref="DaggerfallQuestPreviewSource" />): each run cancels the previous one, waits for a settlement when
///     the service is busy and then retries admission (at most <see cref="MaximumBusyWaits" /> times), and the host
///     publishes only the run that is still the latest. The last published prepared preview is kept so a page that was
///     only hidden can be shown again without a second read (<see cref="TryReuse" />).
/// </summary>
/// <remarks>
///     <para>
///         Every result, success and failure alike, goes through the same latest-only gate (the quest view readiness
///         contract: cancellation, latest selection and the current document gate both publications). A
///         retained-cleanup or retired service returns at once: it never causes an automatic Busy spin (the Q4a
///         design).
///     </para>
///     <para>
///         State is guarded by a private lock, and no callback, cancellation or disposal runs under it. A run's
///         cancellation source is disposed exactly once, by whoever takes the run out of <c>_current</c>: whoever
///         cancels it (cancel, then dispose, outside the lock) or the run itself when it completes while still
///         current. Its token is captured when the run is created and never read from the source again; a later user
///         of that token (the service's linked tokens, <c>Task.Run</c>, <c>WaitAsync</c>) sees it already canceled.
///     </para>
///     <para>
///         A clear (<see cref="ClearAsync" />) cancels the current run and refuses new runs until every run started
///         so far has returned, so when it completes no run of this preparation reads the source.
///     </para>
///     <para>Holds no lease: the service's operations own theirs. A result is copied data.</para>
/// </remarks>
internal sealed class DaggerfallQuestPreparation : IAsyncDisposable
{
    /// <summary>
    ///     How many settlements a run waits for while the service stays busy before it returns the Busy result: a
    ///     settlement records a state change, not available capacity.
    /// </summary>
    internal const int MaximumBusyWaits = 4;

    private readonly Lock _gate = new();
    private readonly HashSet<Task> _running = [];
    private Run? _current;
    private long _latestVersion;
    private int _clearing;
    private bool _disposed;
    private Published? _published;

    /// <summary>
    ///     Starts preparing a quest leaf through the service, canceling the previous run; never faults (a fault is the
    ///     result's <see cref="DaggerfallQuestPreparationResult.Failure" />). While a clear drains
    ///     (<see cref="ClearAsync" />) the run is refused: it returns superseded at once and reads nothing.
    /// </summary>
    /// <param name="service">The current opening's preview service.</param>
    /// <param name="node">The quest leaf of that opening's fixed tree.</param>
    /// <param name="policy">Which links the host can open.</param>
    /// <returns>The run's result.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ObjectDisposedException">The preparation was disposed.</exception>
    internal Task<DaggerfallQuestPreparationResult> RunAsync(DaggerfallQuestPreviewSource service, AssetNode node,
        DaggerfallQuestLinkPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(policy);
        Run run;
        Run? previous;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_clearing > 0)
            {
                // Refused while a clear drains, and canceled at once (never the latest): the drain covers every run.
                var refused = ++_latestVersion;
                _latestVersion++;
                return Task.FromResult(new DaggerfallQuestPreparationResult(refused, null, null, true));
            }

            run = new Run(++_latestVersion);
            previous = _current;
            _current = run;
            _running.Add(run.Completion.Task);
        }

        previous?.CancelAndDispose();
        _ = RunCoreAsync(run, service, node, policy);
        return run.Completion.Task;
    }

    /// <summary>Whether a run is still the latest: no later run started and nothing canceled it since.</summary>
    /// <param name="version">The run's <see cref="DaggerfallQuestPreparationResult.Version" />.</param>
    /// <returns>Whether the run may publish.</returns>
    internal bool IsLatest(long version)
    {
        lock (_gate)
            return version == _latestVersion;
    }

    /// <summary>Cancels the current run, if any; afterwards no pending run is the latest.</summary>
    internal void Cancel()
    {
        Run? previous;
        lock (_gate)
        {
            previous = _current;
            _current = null;
            _latestVersion++;
        }

        previous?.CancelAndDispose();
    }

    /// <summary>
    ///     Records the page a host published: a prepared preview of a quest leaf, for one opening and policy. Any other
    ///     status forgets what was recorded, since the page no longer shows it.
    /// </summary>
    /// <param name="snapshot">The opening the preview belongs to.</param>
    /// <param name="node">The quest leaf.</param>
    /// <param name="policy">The policy the preview was lowered with.</param>
    /// <param name="preview">The published preview.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal void Publish(BrowserSnapshot snapshot, AssetNode node, DaggerfallQuestLinkPolicy policy,
        DaggerfallQuestPreview preview)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(preview);
        lock (_gate)
            _published = preview.Status == DaggerfallQuestPreparationStatus.Prepared
                ? new Published(snapshot, node, policy, preview)
                : null;
    }

    /// <summary>
    ///     The published preview when it is the page for exactly this opening, leaf and policy and the opening has not
    ///     retired: the page was only hidden, so its rows and scroll position are the same native objects.
    /// </summary>
    /// <param name="snapshot">The opening.</param>
    /// <param name="node">The quest leaf.</param>
    /// <param name="policy">The policy.</param>
    /// <param name="preview">The published preview, or null.</param>
    /// <returns>Whether the published page can be shown again.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal bool TryReuse(BrowserSnapshot snapshot, AssetNode node, DaggerfallQuestLinkPolicy policy,
        [NotNullWhen(true)] out DaggerfallQuestPreview? preview)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(policy);
        lock (_gate)
        {
            if (_published is { } published && ReferenceEquals(published.Snapshot, snapshot) &&
                ReferenceEquals(published.Node, node) && published.Policy == policy &&
                !snapshot.CancellationToken.IsCancellationRequested)
            {
                preview = published.Preview;
                return true;
            }
        }

        preview = null;
        return false;
    }

    /// <summary>Forgets the published page; the next show of it prepares again.</summary>
    internal void Forget()
    {
        lock (_gate)
            _published = null;
    }

    /// <summary>Completes after every run started so far has returned its result (never faults).</summary>
    /// <returns>The drain.</returns>
    internal Task DrainAsync()
    {
        Task[] running;
        lock (_gate)
            running = [.. _running];
        return Task.WhenAll(running);
    }

    /// <summary>
    ///     Cancels the current run and waits for every run started so far to return, refusing new runs meanwhile (each
    ///     returns superseded at once and reads nothing), then forgets the published page: when it completes, no run of
    ///     this preparation reads the source. A page asked for during the clear is the host's to ask for again.
    /// </summary>
    /// <returns>The clear; it never faults, and overlapping clears each wait for their own drain.</returns>
    internal async Task ClearAsync()
    {
        Run? current;
        lock (_gate)
        {
            _clearing++;
            current = _current;
            _current = null;
            _latestVersion++;
        }

        current?.CancelAndDispose();
        try
        {
            await DrainAsync().ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
                _clearing--;
        }

        Forget();
    }

    /// <summary>Refuses new runs, cancels the current one, waits for every run's result and forgets the page.</summary>
    /// <returns>The disposal; repeated calls drain again.</returns>
    public async ValueTask DisposeAsync()
    {
        Run? current;
        lock (_gate)
        {
            _disposed = true;
            current = _current;
            _current = null;
            _latestVersion++;
        }

        current?.CancelAndDispose();
        await DrainAsync().ConfigureAwait(false);
        Forget();
    }

    private async Task RunCoreAsync(Run run, DaggerfallQuestPreviewSource service, AssetNode node,
        DaggerfallQuestLinkPolicy policy)
    {
        DaggerfallQuestPreparationResult result;
        try
        {
            var preview = await service.PrepareAsync(node, policy, run.Token).ConfigureAwait(false);
            for (var waits = 0;
                 preview.Status == DaggerfallQuestPreparationStatus.Busy && waits < MaximumBusyWaits;
                 waits++)
            {
                // A superseded run abandons only its own wait (the service's signal is shared), then never readmits.
                await service.WaitForSettlementAsync(preview.SettlementVersion, run.Token).ConfigureAwait(false);
                preview = await service.PrepareAsync(node, policy, run.Token).ConfigureAwait(false);
            }

            result = new DaggerfallQuestPreparationResult(run.Version, preview, null, false);
        }
        catch (OperationCanceledException) when (run.Token.IsCancellationRequested)
        {
            result = new DaggerfallQuestPreparationResult(run.Version, null, null, true);
        }
        catch (Exception failure)
        {
            // The service keeps an unrelated cancellation as a fault; so does the result.
            result = new DaggerfallQuestPreparationResult(run.Version, null, failure, false);
        }

        // The result is published first (its continuations run asynchronously), so a drain that saw the run waits for
        // it.
        run.Completion.TrySetResult(result);
        var dispose = false;
        lock (_gate)
        {
            _running.Remove(run.Completion.Task);
            if (ReferenceEquals(_current, run))
            {
                _current = null;
                dispose = true;
            }
        }

        if (dispose)
            run.Dispose();
    }

    /// <summary>The page a host published.</summary>
    private sealed record Published(BrowserSnapshot Snapshot, AssetNode Node, DaggerfallQuestLinkPolicy Policy,
        DaggerfallQuestPreview Preview);

    /// <summary>One run: its version, its cancellation (token captured at construction) and its result.</summary>
    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource _cancellation = new();

        internal Run(long version)
        {
            Version = version;
            Token = _cancellation.Token;
        }

        internal long Version { get; }

        internal CancellationToken Token { get; }

        internal TaskCompletionSource<DaggerfallQuestPreparationResult> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Cancels and then disposes; called once, by whoever took the run out of the current slot.</summary>
        internal void CancelAndDispose()
        {
            _cancellation.Cancel();
            _cancellation.Dispose();
        }

        public void Dispose() => _cancellation.Dispose();
    }
}
