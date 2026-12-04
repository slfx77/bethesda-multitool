using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Inspection;

namespace BethesdaMultitool;

/// <summary>What a pane's quest page can reach outside itself.</summary>
/// <param name="CurrentSnapshot">The pane's current source opening, or null.</param>
/// <param name="Relay">Explore's relay for place and movie links (<c>ExploreTab.RelayQuestLink</c>).</param>
/// <param name="NavigateRecord">Record navigation through the pane's unified history (Data only), or null.</param>
internal sealed record DaggerfallQuestPageNavigation(Func<BrowserSnapshot?> CurrentSnapshot,
    Func<DaggerfallQuestRelayRequest, DaggerfallQuestRelayOutcome> Relay, Action<uint>? NavigateRecord);

/// <summary>
///     One pane's Daggerfall quest page: prepares the selected quest leaf through Explore's shared preview service
///     (<see cref="DaggerfallQuestPreviewOwner" />), publishes only the newest result for the pane's current opening
///     (<see cref="DaggerfallQuestPreparation" />), and turns a followed link into this pane's navigation. A
///     collaborator of its pane, not one of its partial parts. Use on the UI thread.
/// </summary>
/// <remarks>
///     <para>
///         Every decision is a Core call, tested there: whether a show leaves the page alone, what a finished run
///         publishes and what a followed link does (<see cref="DaggerfallQuestPagePublication" />), the reuse of a page
///         that was only hidden (<see cref="DaggerfallQuestPreparation.TryReuse" />), what each kind of link does in
///         this pane (<see cref="DaggerfallQuestLinkRouting.Classify" />) and what the page says about the links its
///         policy refused (<see cref="DaggerfallQuestPageStatus.RefusedLinks" />). The page is created on first use, so
///         a source without quests never pays for it.
///     </para>
///     <para>
///         Lifetimes: hiding cancels the run in flight and keeps the last page hidden for an exact return; closing the
///         pane's source cancels and drains every run, refusing new ones meanwhile, before the source goes
///         (<see cref="ClearAsync" />); disposal drains and retires the page. The host holds no lease: the service's
///         operations own theirs. The page acts only for the opening that is both the pane's and Explore's current one
///         (<see cref="DaggerfallQuestPagePublication.CurrentOf" />), so once Explore begins retiring an opening its
///         page publishes nothing more and its links say they are stale. A run publishes only while its preview service
///         is still Explore's (<see cref="DaggerfallQuestPreviewOwner.IsCurrent" />): a replacement that fails after
///         that retirement began attaches the opening again, and a page whose run the retirement canceled is cleared,
///         not shown as a fault.
///     </para>
/// </remarks>
internal sealed class DaggerfallQuestPageHost : IAsyncDisposable
{
    private readonly DaggerfallQuestPageHostKind _kind;
    private readonly ContentControl _slot;
    private readonly DaggerfallQuestPreviewOwner _previews;
    private readonly DaggerfallQuestPageNavigation _navigation;
    private readonly DaggerfallQuestPreparation _preparation = new();
    private readonly object _identity = new();
    private DaggerfallQuestPage? _page;
    private DaggerfallQuestPageRequest? _request;
    private DaggerfallQuestPreview? _presented;
    private PendingAnchor? _pendingAnchor;
    private DaggerfallQuestPageMode _mode;
    private uint _recordFormId;
    private Task? _disposal;
    private bool _disposed;

    /// <summary>Connects the host to its pane's slot and to Explore; creates nothing yet.</summary>
    /// <param name="kind">The pane.</param>
    /// <param name="slot">The pane's content slot for the page.</param>
    /// <param name="previews">Explore's preview services.</param>
    /// <param name="navigation">What the page can reach outside itself.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal DaggerfallQuestPageHost(DaggerfallQuestPageHostKind kind, ContentControl slot,
        DaggerfallQuestPreviewOwner previews, DaggerfallQuestPageNavigation navigation)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(previews);
        ArgumentNullException.ThrowIfNull(navigation);
        _kind = kind;
        _slot = slot;
        _previews = previews;
        _navigation = navigation;
    }

    /// <summary>
    ///     Shows a quest leaf's page: the same request already visible or in flight is left alone, a page that was only
    ///     hidden is shown again as it was, anything else is prepared (the page shows nothing navigable meanwhile).
    /// </summary>
    /// <param name="snapshot">The pane's current opening.</param>
    /// <param name="node">The quest leaf of that opening's fixed tree.</param>
    /// <param name="policy">Which links this pane opens.</param>
    /// <param name="recordFormId">The DQST record's FormID (Data), or 0.</param>
    /// <param name="mode">The pane's mode, kept for the return context.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal void Show(BrowserSnapshot snapshot, AssetNode node, DaggerfallQuestLinkPolicy policy, uint recordFormId,
        DaggerfallQuestPageMode mode)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(policy);
        if (_disposed)
        {
            return;
        }

        _mode = mode;
        _recordFormId = recordFormId;
        if (_pendingAnchor is { } anchor && !ReferenceEquals(anchor.Node, node))
        {
            _pendingAnchor = null;
        }

        if (DaggerfallQuestPagePublication.LeavesAlone(_request, _presented is not null, snapshot, node, policy))
        {
            ApplyPendingAnchor();
            return;
        }

        var page = RealizePage();
        _slot.Visibility = Visibility.Visible;
        page.SetActive(true);
        if (_preparation.TryReuse(snapshot, node, policy, out var reused))
        {
            _preparation.Cancel();
            _request = new DaggerfallQuestPageRequest(snapshot, node, policy);
            _presented = reused;
            ApplyPendingAnchor();
            return;
        }

        _preparation.Forget();
        _presented = null;
        page.Clear();
        if (_previews.For(snapshot) is not { } service)
        {
            ShowMessage(snapshot, node.Name, DaggerfallQuestPageStatus.NoSource());
            return;
        }

        var request = new DaggerfallQuestPageRequest(snapshot, node, policy) { Preparing = true };
        _request = request;
        page.SetStatus(DaggerfallQuestPageStatus.Preparing(node.Name));
        _ = PrepareAndPresentAsync(service, request);
    }

    /// <summary>Shows a page that only says something (no source, no quest files, an ambiguous quest).</summary>
    /// <param name="snapshot">The pane's current opening, or null.</param>
    /// <param name="title">The raw title: the quest's or the file's name.</param>
    /// <param name="message">What the page says.</param>
    /// <exception cref="ArgumentNullException">The title or message is null.</exception>
    internal void ShowMessage(BrowserSnapshot? snapshot, string title, DocumentText message)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(message);
        if (_disposed)
        {
            return;
        }

        _preparation.Cancel();
        _preparation.Forget();
        _request = null;
        _presented = null;
        _pendingAnchor = null;
        var page = RealizePage();
        _slot.Visibility = Visibility.Visible;
        page.SetActive(true);
        // A message has no links, so it needs no source lifetime of its own; closing the pane's source clears it.
        page.Present(DaggerfallQuestPageStatus.MessageDocument(title, message, _identity, snapshot?.Generation ?? 0),
            CancellationToken.None);
        page.SetStatus(null);
        page.SetNote(null);
        page.SetFaces(null);
    }

    /// <summary>
    ///     Hides the page: cancels the run in flight and keeps the last page, hidden, for an exact return.
    /// </summary>
    internal void Hide()
    {
        if (_disposed)
        {
            return;
        }

        _preparation.Cancel();
        _request = null;
        _presented = null;
        _page?.SetActive(false);
        _slot.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     Forgets the page before the pane's source goes: cancels the run in flight and waits for every run, the
    ///     preparation refusing new ones until its drain completes
    ///     (<see cref="DaggerfallQuestPreparation.ClearAsync" />), so every run this host started before then, for a
    ///     page shown during the drain too, has returned when this completes; the forget that follows cancels anything
    ///     asked for after the drain. On a source replacement no run can start for the closing opening at all: Explore
    ///     began retiring it first (<see cref="DaggerfallQuestPreviewOwner.BeginRetire" />). A no-op after disposal.
    /// </summary>
    /// <returns>The drain.</returns>
    internal async Task ClearAsync()
    {
        if (_disposed)
        {
            return;
        }

        Forget();
        await _preparation.ClearAsync();
        if (_disposed)
        {
            return;
        }

        // Anything shown while draining belonged to the closing source too.
        Forget();
        _page?.Clear();
        _slot.Visibility = Visibility.Collapsed;
    }

    /// <summary>Where the page is scrolled now (the top before any page exists).</summary>
    /// <returns>The anchor.</returns>
    internal DaggerfallQuestPageAnchor CaptureAnchor()
    {
        return _page?.CaptureAnchor(null) ?? new DaggerfallQuestPageAnchor(0, null);
    }

    /// <summary>
    ///     Asks for a scroll position on a quest leaf's page: applied now when the page already shows that leaf, else
    ///     kept until it is published (and dropped when another leaf is shown first).
    /// </summary>
    /// <param name="node">The quest leaf.</param>
    /// <param name="anchor">The scroll position.</param>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal void RequestAnchor(AssetNode node, DaggerfallQuestPageAnchor anchor)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (_disposed)
        {
            return;
        }

        _pendingAnchor = new PendingAnchor(node, anchor);
        ApplyPendingAnchor();
    }

    /// <summary>Drains the run in flight and retires the page; repeated calls share one disposal.</summary>
    /// <returns>The disposal.</returns>
    public ValueTask DisposeAsync()
    {
        _disposal ??= DisposeCoreAsync();
        return new ValueTask(_disposal);
    }

    private async Task DisposeCoreAsync()
    {
        _disposed = true;
        _request = null;
        _presented = null;
        _pendingAnchor = null;
        await _preparation.DisposeAsync();
        if (_page is { } page)
        {
            page.ReferenceInvoked -= OnReferenceInvoked;
            page.Dispose();
            _page = null;
        }

        _slot.Content = null;
    }

    private DaggerfallQuestPage RealizePage()
    {
        if (_page is { } existing)
        {
            return existing;
        }

        var page = new DaggerfallQuestPage(
            _kind == DaggerfallQuestPageHostKind.Data ? "Records.Quest" : "Assets.Quest");
        page.ReferenceInvoked += OnReferenceInvoked;
        _page = page;
        _slot.Content = page;
        return page;
    }

    private void Forget()
    {
        _preparation.Cancel();
        _preparation.Forget();
        _request = null;
        _presented = null;
        _pendingAnchor = null;
    }

    /// <summary>The opening the page may act for: the pane's while it is also Explore's.</summary>
    private BrowserSnapshot? CurrentOpening() =>
        DaggerfallQuestPagePublication.CurrentOf(_navigation.CurrentSnapshot(), _previews.Current);

    /// <summary>
    ///     Runs the preparation and, back on the UI thread, acts on what its result publishes
    ///     (<see cref="DaggerfallQuestPagePublication.Decide" />): success and failure pass the same gate.
    /// </summary>
    private async Task PrepareAndPresentAsync(DaggerfallQuestPreviewSource service, DaggerfallQuestPageRequest request)
    {
        try
        {
            var result = await _preparation.RunAsync(service, request.Node, request.Policy);
            if (_disposed || _page is not { } page)
            {
                return;
            }

            var publication = DaggerfallQuestPagePublication.Decide(result, _preparation.IsLatest(result.Version),
                ReferenceEquals(_request, request), _previews.IsCurrent(service), request.Snapshot, CurrentOpening());
            if (publication == DaggerfallQuestPublication.Ignore)
            {
                return;
            }

            request.Preparing = false;
            Publish(page, request, result, publication);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!_disposed)
            {
                Logger.Instance.Warn("[Quest] The quest page could not publish {0}: {1}", request.Node.Name,
                    failure.Message);
            }
        }
    }

    /// <summary>
    ///     Acts on a run's publication: clears the page, or shows the quest with its faces, its status, its fault or
    ///     why not.
    /// </summary>
    private void Publish(DaggerfallQuestPage page, DaggerfallQuestPageRequest request,
        DaggerfallQuestPreparationResult result, DaggerfallQuestPublication publication)
    {
        var snapshot = request.Snapshot;
        if (publication == DaggerfallQuestPublication.Clear)
        {
            Forget();
            page.Clear();
            return;
        }

        if (publication == DaggerfallQuestPublication.Page && result.Preview is { Document: { } document } preview)
        {
            _preparation.Publish(snapshot, request.Node, request.Policy, preview);
            _presented = preview;
            page.Present(document.Document, snapshot.CancellationToken);
            page.SetStatus(DaggerfallQuestPageStatus.StatusLine(preview));
            page.SetNote(DaggerfallQuestPageStatus.RefusedLinks(document.Refused, request.Policy));
            page.SetFaces(preview.Faces);
            ApplyPendingAnchor();
            return;
        }

        _preparation.Forget();
        _presented = null;
        page.Present(StatusPage(request, result, publication), snapshot.CancellationToken);
        page.SetStatus(null);
        page.SetNote(null);
        page.SetFaces(null);
    }

    /// <summary>
    ///     The document of a run that produced no quest page: its status (a reason the page shows without its local
    ///     paths logged whole), its fault (logged once), or the stale message for a prepared preview stamped for
    ///     another opening (unreachable: the service belongs to this one).
    /// </summary>
    private StructuredDocument StatusPage(DaggerfallQuestPageRequest request, DaggerfallQuestPreparationResult result,
        DaggerfallQuestPublication publication)
    {
        var name = request.Node.Name;
        var generation = request.Snapshot.Generation;
        if (publication == DaggerfallQuestPublication.Status && result.Preview is { } other)
        {
            foreach (var reason in DaggerfallQuestPageStatus.ShortenedReasons(other))
            {
                Logger.Instance.Info("[Quest] {0}: shown without its local paths: {1}", name, reason);
            }

            return DaggerfallQuestPageStatus.StatusDocument(other, _identity);
        }

        if (publication == DaggerfallQuestPublication.Failure && result.Failure is { } failure)
        {
            Logger.Instance.Warn("[Quest] {0}: {1}", name, failure.Message);
            return DaggerfallQuestPageStatus.FailureDocument(name, failure, _identity, generation);
        }

        return DaggerfallQuestPageStatus.MessageDocument(name, DaggerfallQuestPageStatus.LinkStale(), _identity,
            generation);
    }

    private void ApplyPendingAnchor()
    {
        if (_pendingAnchor is not { } pending || _page is not { } page || _presented is null ||
            !ReferenceEquals(_request?.Node, pending.Node))
        {
            return;
        }

        _pendingAnchor = null;
        page.RestoreAnchor(pending.Anchor);
    }

    /// <summary>
    ///     A followed link, as Core decides it (<see cref="DaggerfallQuestPagePublication.Follow" />): a record opens
    ///     through the pane's history (Data), a place or a movie is relayed to Explore with the way back, and a link of
    ///     a retired opening or one this pane does not open says so on the page.
    /// </summary>
    private void OnReferenceInvoked(InspectionTarget occurrence)
    {
        if (_disposed || _page is not { } page || _request is not { } request)
        {
            return;
        }

        var followed = DaggerfallQuestPagePublication.Follow(_kind, _presented, occurrence, request.Snapshot,
            CurrentOpening());
        if (followed.Target is not { } link)
        {
            return;
        }

        switch (followed.Action)
        {
            case DaggerfallQuestLinkAction.Stale:
                page.SetStatus(DaggerfallQuestPageStatus.LinkStale());
                break;
            case DaggerfallQuestLinkAction.NavigateRecord when _navigation.NavigateRecord is { } navigate:
                navigate(link.FormId);
                break;
            case DaggerfallQuestLinkAction.Relay when _presented is { Quest: { } quest } preview:
                {
                    // Captured before the relay, which may hide this page (a movie revealed in the same pane).
                    var state = new DaggerfallQuestPageState(_mode, page.CaptureAnchor(occurrence.OccurrenceIndex));
                    var context = new DaggerfallQuestReturnContext(request.Snapshot, _kind, quest.Name,
                        preview.SelectedPath, _recordFormId, state);
                    var outcome = _navigation.Relay(new DaggerfallQuestRelayRequest(context, link));
                    if (outcome.Status != DaggerfallQuestRelayStatus.Opened && outcome.Message is { } message &&
                        !_disposed)
                    {
                        page.SetStatus(message);
                    }

                    break;
                }
            default:
                page.SetStatus(DaggerfallQuestPageStatus.LinkNotAvailable());
                break;
        }
    }

    /// <summary>Reports a record link that no longer resolves while preserving the current quest page.</summary>
    internal void ReportUnavailableConversation() =>
        _page?.SetStatus(DocumentText.Resource("Dialogue_Daggerfall_EntryUnavailable"));

    /// <summary>A scroll position asked for on a leaf's page.</summary>
    private sealed record PendingAnchor(AssetNode Node, DaggerfallQuestPageAnchor Anchor);
}
