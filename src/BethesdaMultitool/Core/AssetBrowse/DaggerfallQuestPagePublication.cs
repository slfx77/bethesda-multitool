using BethesdaMultitool.Core.Formats.Classic;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Inspection;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The leaf, opening and policy a host's quest page is for, and whether its run is in flight. A host keeps the one
///     it shows and compares a finished run's request with it by reference.
/// </summary>
internal sealed class DaggerfallQuestPageRequest
{
    /// <summary>A request for one quest leaf of one opening, prepared with one policy.</summary>
    /// <param name="snapshot">The pane's current opening.</param>
    /// <param name="node">The quest leaf of that opening's fixed tree.</param>
    /// <param name="policy">Which links the host opens.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal DaggerfallQuestPageRequest(BrowserSnapshot snapshot, AssetNode node, DaggerfallQuestLinkPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(policy);
        Snapshot = snapshot;
        Node = node;
        Policy = policy;
    }

    /// <summary>The opening the page belongs to.</summary>
    internal BrowserSnapshot Snapshot { get; }

    /// <summary>The quest leaf.</summary>
    internal AssetNode Node { get; }

    /// <summary>Which links the page's document keeps navigable.</summary>
    internal DaggerfallQuestLinkPolicy Policy { get; }

    /// <summary>Whether the request's run is still in flight.</summary>
    internal bool Preparing { get; set; }

    /// <summary>Whether this is the request for exactly this opening, leaf and policy.</summary>
    /// <param name="snapshot">The opening.</param>
    /// <param name="node">The quest leaf.</param>
    /// <param name="policy">The policy.</param>
    /// <returns>Whether all three are this request's.</returns>
    internal bool IsFor(BrowserSnapshot snapshot, AssetNode node, DaggerfallQuestLinkPolicy policy) =>
        ReferenceEquals(Snapshot, snapshot) && ReferenceEquals(Node, node) && Policy == policy;
}

/// <summary>
///     What a host does with a finished preparation run (<see cref="DaggerfallQuestPagePublication.Decide" />).
/// </summary>
internal enum DaggerfallQuestPublication
{
    /// <summary>
    ///     Nothing: the run was superseded, a later run or a cancel came since, or the host shows another request now.
    ///     The page is left as it is, so a late result never touches a newer page.
    /// </summary>
    Ignore,

    /// <summary>
    ///     The page is cleared: the request's opening is no longer the one the page may act for, or the run's preview
    ///     service began retiring (nothing it returned is shown, its retirement's cancellation included).
    /// </summary>
    Clear,

    /// <summary>The prepared quest document is shown.</summary>
    Page,

    /// <summary>
    ///     The status document of a preparation that produced no quest (Busy, Unavailable, ...) is shown.
    /// </summary>
    Status,

    /// <summary>The fault is shown, and logged once.</summary>
    Failure,

    /// <summary>
    ///     The page says its source is no longer open: a prepared preview stamped for another opening, or one without a
    ///     document (unreachable while the service belongs to the request's opening).
    /// </summary>
    Stale
}

/// <summary>
///     What a followed link of a shown quest page does in its host
///     (<see cref="DaggerfallQuestPagePublication.Follow" />).
/// </summary>
/// <param name="Action">
///     <see cref="DaggerfallQuestLinkAction.Ignore" /> for a link that is not the shown page's, else what the host
///     does.
/// </param>
/// <param name="Target">What the link opens; null exactly when it is ignored.</param>
internal sealed record DaggerfallQuestFollowedLink(DaggerfallQuestLinkAction Action, DaggerfallQuestLinkTarget? Target)
{
    /// <summary>A link that is not the shown page's: nothing happens.</summary>
    internal static DaggerfallQuestFollowedLink Ignored { get; } = new(DaggerfallQuestLinkAction.Ignore, null);
}

/// <summary>
///     Every decision a quest page host makes about its own page, from copied state and the exact openings: which
///     opening the page may act for, whether a show leaves it alone, what a finished run publishes (success and failure
///     through the same gate, the quest view readiness contract) and what a followed link does. The App hosts only act
///     on the answers. Nothing here reads a byte.
/// </summary>
internal static class DaggerfallQuestPagePublication
{
    /// <summary>
    ///     The opening a host's page may act for: the pane's current opening while it is also Explore's (the quest
    ///     preview owner's current one), else none. Explore forgets its opening as it begins retiring it, so from then
    ///     on a page of the closing source neither publishes nor follows a link, even before its pane drains it.
    /// </summary>
    /// <param name="pane">The pane's current opening, or null.</param>
    /// <param name="explore">The quest preview owner's current opening, or null.</param>
    /// <returns>The opening, or null.</returns>
    internal static BrowserSnapshot? CurrentOf(BrowserSnapshot? pane, BrowserSnapshot? explore) =>
        pane is not null && ReferenceEquals(pane, explore) ? pane : null;

    /// <summary>Whether a request's opening is exactly the current one and has not retired.</summary>
    /// <param name="requested">The opening the request was made for.</param>
    /// <param name="current">The opening the page may act for now (<see cref="CurrentOf" />), or null.</param>
    /// <returns>Whether the request's opening is live.</returns>
    /// <exception cref="ArgumentNullException">The requested opening is null.</exception>
    internal static bool IsLive(BrowserSnapshot requested, BrowserSnapshot? current)
    {
        ArgumentNullException.ThrowIfNull(requested);
        return ReferenceEquals(requested, current) && !requested.CancellationToken.IsCancellationRequested;
    }

    /// <summary>
    ///     Whether showing a request leaves the page alone: the same request is still in flight, or its prepared page
    ///     is presented. A request that ended on a status document (Busy says to select the quest again) or on nothing
    ///     is prepared again.
    /// </summary>
    /// <param name="shown">The request the host shows, or null.</param>
    /// <param name="presented">Whether the host presents that request's prepared page.</param>
    /// <param name="snapshot">The opening asked for.</param>
    /// <param name="node">The quest leaf asked for.</param>
    /// <param name="policy">The policy asked for.</param>
    /// <returns>Whether the show changes nothing.</returns>
    internal static bool LeavesAlone(DaggerfallQuestPageRequest? shown, bool presented, BrowserSnapshot snapshot,
        AssetNode node, DaggerfallQuestLinkPolicy policy) =>
        shown is not null && shown.IsFor(snapshot, node, policy) && (shown.Preparing || presented);

    /// <summary>
    ///     What a host does with a finished run, success and failure alike: nothing for a superseded run, one that is
    ///     no longer the latest, or a request the host no longer shows; a cleared page when the run's preview service
    ///     began retiring or the request's opening is no longer the current, live one; else the prepared page when the
    ///     preview belongs to that opening, the status document of a preparation that produced no quest, the fault, or
    ///     the stale message.
    /// </summary>
    /// <remarks>
    ///     A source replacement that fails after Explore began retiring the quest previews attaches the same opening
    ///     again, never its retiring service. A run that retirement canceled is then a failure (not its own
    ///     cancellation) of a live opening, so only the service check keeps that cancellation from being shown and
    ///     logged as a fault, and the service's Retired refusal from saying that the source is closing.
    /// </remarks>
    /// <param name="result">The run's result.</param>
    /// <param name="latest">
    ///     Whether the run is still its preparation's latest (<see cref="DaggerfallQuestPreparation.IsLatest" />).
    /// </param>
    /// <param name="shown">Whether the host still shows the run's request.</param>
    /// <param name="serviceCurrent">
    ///     Whether the preview service the run used is still Explore's for its opening
    ///     (<see cref="DaggerfallQuestPreviewOwner.IsCurrent" />).
    /// </param>
    /// <param name="requested">The opening the request was made for.</param>
    /// <param name="current">The opening the page may act for now (<see cref="CurrentOf" />), or null.</param>
    /// <returns>The publication.</returns>
    /// <exception cref="ArgumentNullException">The result or the requested opening is null.</exception>
    internal static DaggerfallQuestPublication Decide(DaggerfallQuestPreparationResult result, bool latest, bool shown,
        bool serviceCurrent, BrowserSnapshot requested, BrowserSnapshot? current)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(requested);
        if (result.Superseded || !latest || !shown)
            return DaggerfallQuestPublication.Ignore;
        if (!serviceCurrent || !IsLive(requested, current))
            return DaggerfallQuestPublication.Clear;
        return result switch
        {
            { Preview: { Status: DaggerfallQuestPreparationStatus.Prepared, Document: not null } preview }
                when DaggerfallQuestLinkRouting.BelongsTo(preview, requested) => DaggerfallQuestPublication.Page,
            { Preview.Status: not DaggerfallQuestPreparationStatus.Prepared } => DaggerfallQuestPublication.Status,
            { Failure: not null } => DaggerfallQuestPublication.Failure,
            _ => DaggerfallQuestPublication.Stale
        };
    }

    /// <summary>
    ///     What a followed link does: nothing unless it is a link of the prepared page the host shows (a status page
    ///     has none, and another document's occurrence is never this page's); the stale message once the page's opening
    ///     is no longer the current, live one; else what the host does with the link's kind
    ///     (<see cref="DaggerfallQuestLinkRouting.Classify" />). Every answer but the ignored one carries the link's
    ///     target.
    /// </summary>
    /// <param name="host">The pane hosting the page.</param>
    /// <param name="presented">The prepared preview the host presents, or null.</param>
    /// <param name="occurrence">The followed occurrence.</param>
    /// <param name="requested">The opening the shown request was made for.</param>
    /// <param name="current">The opening the page may act for now (<see cref="CurrentOf" />), or null.</param>
    /// <returns>What the link does.</returns>
    /// <exception cref="ArgumentNullException">The occurrence or the requested opening is null.</exception>
    internal static DaggerfallQuestFollowedLink Follow(DaggerfallQuestPageHostKind host,
        DaggerfallQuestPreview? presented, InspectionTarget occurrence, BrowserSnapshot requested,
        BrowserSnapshot? current)
    {
        ArgumentNullException.ThrowIfNull(occurrence);
        ArgumentNullException.ThrowIfNull(requested);
        if (presented is not { Document: { } document, Quest: not null } ||
            !ReferenceEquals(occurrence.Domain, document.Document.Domain))
            return DaggerfallQuestFollowedLink.Ignored;
        var link = document.TargetOf(occurrence);
        var action = IsLive(requested, current)
            ? DaggerfallQuestLinkRouting.Classify(host, link)
            : DaggerfallQuestLinkAction.Stale;
        return new DaggerfallQuestFollowedLink(action, link);
    }
}
