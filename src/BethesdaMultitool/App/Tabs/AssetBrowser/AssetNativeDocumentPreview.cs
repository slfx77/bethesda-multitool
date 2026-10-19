using BethesdaMultitool.Core.AssetBrowse;
using Microsoft.UI.Xaml;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Direct3D12;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;
using Slfx77.Multitool.WinUI.Workflows;

namespace BethesdaMultitool;

/// <summary>
///     The Assets pane's one native document preview (BoS level plan, slice S6): one Shared <see cref="NativeScenePresenter" />
///     over the pane's native scene view, which every adapter that hands over a normalized document borrows in turn
///     (Shadowkey's pack slots; Brotherhood of Steel levels open in the Map Viewer instead since the assets preview rework).
/// </summary>
/// <remarks>
///     <para>
///         It owns what the Shadowkey wiring used to own alone. The request chain: every request first drains its predecessor
///         and clears the native view, so at most one document is being prepared and one presented, and a new selection
///         cancels the old one before it starts. Each request's cancellation is linked to the exact source opening it reads.
///         The camera: a caller that recomposes the same document captures it (<see cref="CaptureCameraState" />) and hands it
///         to <see cref="ShowAsync" />. Activity: the presenter runs only while the pane is presented and the preview column
///         is expanded. Retirement: a source close drains every request and clears the view before the source lease may go
///         (<see cref="ClearSourceAsync" />); disposal drains and then disposes the presenter, which returns the window's
///         borrowed graphics (<see cref="RetireAsync" />, <see cref="IsRetired" />).
///     </para>
///     <para>
///         The adapters keep their own identity checks: a request's work receives its revision and token and confirms both
///         (<see cref="IsCurrent" />) after every await before it touches its controls. Use on the view's dispatcher.
///     </para>
///     <para>
///         Diagnostics: an adopted document's diagnostics go to the log, never to the pane: one entry per adoption, written
///         after the presenter adopted it and not repeated for an identical adoption (<see cref="NativeDocumentDiagnosticLog" />).
///     </para>
/// </remarks>
internal sealed class AssetNativeDocumentPreview : IAsyncDisposable
{
    private readonly Func<bool> _admissionClosed;
    private readonly NativeDocumentDiagnosticLog _diagnosticLog = new();
    private readonly NativeScenePresenter _presenter;
    private readonly NativeScenePreview _view;
    private readonly IWindowWorkflowServices _window;
    private CancellationTokenSource? _cancellation;
    private Task _work = Task.CompletedTask;
    private long _revision;
    private bool _active;
    private bool _collapsed;
    private bool _disposed;

    /// <summary>Binds the window's graphics to the pane's native view without opening a device yet.</summary>
    /// <param name="view">The pane's retained native preview.</param>
    /// <param name="graphics">Window graphics, kept until <see cref="IsRetired" />.</param>
    /// <param name="window">The same window's localization, picker and diagnostic services.</param>
    /// <param name="admissionClosed">
    ///     True while the pane is closing its source or retiring: no request is admitted, and none publishes.
    /// </param>
    /// <param name="active">Whether the pane is presented now.</param>
    /// <param name="collapsed">Whether the preview column is collapsed now.</param>
    internal AssetNativeDocumentPreview(NativeScenePreview view, Direct3D12Graphics graphics,
        IWindowWorkflowServices window, Func<bool> admissionClosed, bool active, bool collapsed)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(graphics);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(admissionClosed);
        _view = view;
        _window = window;
        _admissionClosed = admissionClosed;
        _active = active;
        _collapsed = collapsed;
        _presenter = new NativeScenePresenter(view, graphics, window);
        _presenter.PresentationFailed += OnPresentationFailed;
        _presenter.SetPresentationActive(_active && !_collapsed);
    }

    /// <summary>The current adopted document's rendering failed: its identity, source, native request and failure.</summary>
    /// <remarks>Raised on the dispatcher only while that exact adoption is current and the preview admits requests.</remarks>
    internal event Action<object, BrowserSnapshot?, long, Exception>? PresentationFailed;

    /// <summary>True once the presenter is disposed, which returns the borrowed window graphics.</summary>
    internal bool IsRetired { get; private set; }

    /// <summary>Whether a request revision is still the newest and the preview still admits requests.</summary>
    /// <param name="revision">The revision <see cref="Queue" /> returned or handed to the work.</param>
    /// <returns>True while that request may publish.</returns>
    internal bool IsCurrent(long revision) => !_disposed && !_admissionClosed() && revision == _revision;

    /// <summary>Runs or pauses the presenter as the pane is presented or hidden.</summary>
    /// <param name="active">Whether the pane is presented.</param>
    internal void SetActive(bool active)
    {
        _active = active;
        ApplyActivity();
    }

    /// <summary>Runs or pauses the presenter as the preview column expands or collapses.</summary>
    /// <param name="collapsed">Whether the preview column is collapsed.</param>
    internal void SetCollapsed(bool collapsed)
    {
        _collapsed = collapsed;
        ApplyActivity();
    }

    /// <summary>Reapplies the pane's activity to the presenter, as after an adoption.</summary>
    internal void ApplyActivity()
    {
        if (!_disposed) _presenter.SetPresentationActive(_active && !_collapsed);
    }

    /// <summary>
    ///     Publishes one tracked request before any callback: it cancels the predecessor, waits for it, clears the native
    ///     view, then runs <paramref name="work" /> with its revision and token.
    /// </summary>
    /// <param name="snapshot">The source opening whose retirement cancels the request, or null for a clear.</param>
    /// <param name="work">The preparation and adoption, run on the dispatcher.</param>
    /// <param name="showFailure">Shows a failure of this request while it is still current; the failure is also reported.</param>
    /// <returns>The request's revision, or zero when the preview admits no request.</returns>
    internal long Queue(BrowserSnapshot? snapshot, Func<long, CancellationToken, Task> work, Action<Exception> showFailure)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(showFailure);
        if (_disposed || _admissionClosed()) return 0;
        var previous = _work;
        var previousCancellation = _cancellation;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(snapshot?.CancellationToken ?? CancellationToken.None);
        _cancellation = cancellation;
        var revision = ++_revision;
        _work = RunAsync(previous, previousCancellation, revision, work, showFailure, cancellation.Token);
        try { previousCancellation?.Cancel(); }
        catch (Exception failure) { Report(failure); }
        return revision;
    }

    /// <summary>Queues a request that only clears the native view (a selection the preview does not show).</summary>
    internal void QueueClear() => _ = Queue(null, static (_, _) => Task.CompletedTask, static _ => { });

    /// <summary>
    ///     Adopts one prepared document, with a camera captured from the same document or fresh framing, and once the
    ///     presenter adopted it writes its diagnostics to the log (one entry, none for a repeated adoption).
    /// </summary>
    /// <param name="prepare">The adapter's admission, run under the presenter's request authority.</param>
    /// <param name="snapshot">The exact source the document was read from; the presenter leases it while it draws.</param>
    /// <param name="retainedCamera">A camera captured from the same document before the request, or null.</param>
    /// <param name="token">The request's token.</param>
    /// <returns>Whether the presenter adopted the document; activity is applied by the caller after its own checks.</returns>
    internal async Task<bool> ShowAsync(Func<CancellationToken, Task<NativeScenePresentation?>> prepare,
        BrowserSnapshot snapshot, NativeSceneCameraState? retainedCamera, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(prepare);
        _view.Visibility = Visibility.Visible;
        NativeScenePresentation? prepared = null;
        var adopted = await _presenter.TryShowAsync(async cancellation =>
            {
                prepared = await prepare(cancellation);
                return prepared;
            }, snapshot, preserveCamera: retainedCamera is not null, eyeHeight: null, retainedCamera: retainedCamera,
            cancellationToken: token);
        if (adopted && prepared is { } presentation &&
            _diagnosticLog.TryTake(presentation.Document, presentation.SceneIndex, out var entry, out var level))
        {
            Core.Diagnostics.Logger.Instance.Log(level, entry);
        }

        return adopted;
    }

    /// <summary>Clears the presented document (a decline or a failed adoption).</summary>
    /// <returns>The native clear.</returns>
    internal Task ClearAsync() => _presenter.ClearAsync();

    /// <summary>Whether an adoption is still the presenter's current one (its identity, source and native request).</summary>
    /// <param name="identity">The adapter identity supplied with the adopted document.</param>
    /// <param name="snapshot">The presenter's borrowed source.</param>
    /// <param name="request">The native request identity.</param>
    /// <returns>True while that exact adoption is presented.</returns>
    internal bool IsCurrentPresentation(object identity, BrowserSnapshot? snapshot, long request) =>
        !_disposed && _presenter.IsCurrent(identity, snapshot, request);

    /// <summary>Captures the current document's camera before a request replaces it.</summary>
    /// <returns>The camera and its mode, or null when nothing is bound.</returns>
    internal NativeSceneCameraState? CaptureCameraState() => _presenter.CaptureCameraState();

    /// <summary>Reports a failure to the window's diagnostics without letting a reporting failure break the chain.</summary>
    /// <param name="failure">The request, cleanup or presentation failure.</param>
    internal void Report(Exception failure)
    {
        try { _window.ReportFailure(nameof(AssetBrowserTab), failure); }
        catch (Exception reportingFailure)
        {
            Core.Diagnostics.Logger.Instance.Warn("[AssetBrowser] Native document preview failure: {0}; reporting: {1}",
                failure.Message, reportingFailure.Message);
        }
    }

    /// <summary>
    ///     Revokes every request and drains it before the source lease is released: cancels, lets the caller revoke its
    ///     selections, waits for the chain, clears the native view.
    /// </summary>
    /// <param name="revoke">The caller's selection reset, run after cancellation and before the drain.</param>
    /// <returns>Successful native clearing, or a failure that keeps the source owner retained.</returns>
    internal async Task ClearSourceAsync(Action revoke)
    {
        ArgumentNullException.ThrowIfNull(revoke);
        ++_revision;
        var cancellation = _cancellation;
        var pending = _work;
        if (cancellation is not null) await cancellation.CancelAsync();
        revoke();
        // The next source's first adoption is logged even when it repeats this source's last one.
        _diagnosticLog.Forget();
        await pending;
        await _presenter.ClearAsync();
        cancellation?.Dispose();
        if (ReferenceEquals(cancellation, _cancellation)) _cancellation = null;
    }

    /// <summary>Drains every request, then disposes the presenter, which retires its controls, source and graphics borrows.</summary>
    /// <param name="revoke">The caller's selection reset, run after cancellation and before the drain.</param>
    /// <returns>Retirement; a failure stays observable by the window's close gate.</returns>
    /// <exception cref="AggregateException">A stage failed; <see cref="IsRetired" /> says whether the presenter retired.</exception>
    internal async Task RetireAsync(Action revoke)
    {
        ArgumentNullException.ThrowIfNull(revoke);
        _disposed = true;
        ++_revision;
        List<Exception> failures = [];
        try { if (_cancellation is { } cancellation) await cancellation.CancelAsync(); }
        catch (Exception failure) { failures.Add(failure); }
        try { revoke(); }
        catch (Exception failure) { failures.Add(failure); }
        try { await _work; }
        catch (Exception failure) { failures.Add(failure); }
        // The serialized chain is settled even when its last task faulted; no caller work remains.
        _work = Task.CompletedTask;
        _presenter.PresentationFailed -= OnPresentationFailed;
        try
        {
            await _presenter.DisposeAsync();
            IsRetired = true;
        }
        catch (Exception failure) { failures.Add(failure); }
        try { _cancellation?.Dispose(); }
        catch (Exception failure) { failures.Add(failure); }
        _cancellation = null;
        if (failures.Count != 0) throw new AggregateException("Native document preview retirement failed.", failures);
    }

    /// <summary>
    ///     Retires the preview with no selection to revoke, as <see cref="RetireAsync" /> does; once retirement has
    ///     begun it returns at once, since the window's close gate observes that first retirement.
    /// </summary>
    /// <returns>The retirement, or a completed task when retirement has already begun.</returns>
    public ValueTask DisposeAsync() =>
        _disposed ? ValueTask.CompletedTask : new ValueTask(RetireAsync(static () => { }));

    /// <summary>Observes every request, clears stale native state, and reports failures without poisoning later requests.</summary>
    /// <param name="previous">The preceding request.</param>
    /// <param name="previousCancellation">Its canceled lifetime, disposed only after it completes.</param>
    /// <param name="revision">This request's revision.</param>
    /// <param name="work">Preparation and adoption, run only after the preceding view cleared.</param>
    /// <param name="showFailure">Shows a failure while this request is current.</param>
    /// <param name="token">The source and selection lifetime, kept after a successful adoption.</param>
    /// <returns>The tracked request, cleanup included.</returns>
    private async Task RunAsync(Task previous, CancellationTokenSource? previousCancellation, long revision,
        Func<long, CancellationToken, Task> work, Action<Exception> showFailure, CancellationToken token)
    {
        await Task.Yield();
        try { await previous; }
        catch (Exception failure) { Report(failure); }
        try { previousCancellation?.Dispose(); }
        catch (Exception failure) { Report(failure); }
        try
        {
            await _presenter.ClearAsync();
            token.ThrowIfCancellationRequested();
            if (_disposed || revision != _revision) return;
            await work(revision, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || revision != _revision || _disposed)
        {
            await ClearAfterFailureAsync();
        }
        catch (Exception failure)
        {
            try { if (IsCurrent(revision)) showFailure(failure); }
            catch (Exception displayFailure) { Report(displayFailure); }
            Report(failure);
            await ClearAfterFailureAsync();
        }
    }

    /// <summary>Attempts immediate native cleanup after a failed request; source close and disposal still verify it.</summary>
    /// <returns>The observed cleanup attempt.</returns>
    private async Task ClearAfterFailureAsync()
    {
        try { await _presenter.ClearAsync(); }
        catch (Exception failure) { Report(failure); }
    }

    /// <summary>Forwards a rendering failure only for the exact current adoption.</summary>
    /// <param name="identity">The adapter identity supplied with the adopted document.</param>
    /// <param name="snapshot">The presenter's borrowed source.</param>
    /// <param name="request">The native request identity.</param>
    /// <param name="failure">The presentation failure.</param>
    private void OnPresentationFailed(object identity, BrowserSnapshot? snapshot, long request, Exception failure)
    {
        if (_disposed || _admissionClosed() || !_presenter.IsCurrent(identity, snapshot, request)) return;
        PresentationFailed?.Invoke(identity, snapshot, request, failure);
    }
}
