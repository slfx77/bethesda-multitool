namespace BethesdaMultitool.Core.Ui;

/// <summary>How one record navigation ended.</summary>
internal enum RecordNavigationOutcome
{
    /// <summary>A newer request or another source took the authority before this one published.</summary>
    Superseded,

    /// <summary>The record is a dialogue record and the Dialogue tab opened it.</summary>
    RoutedToDialogue,

    /// <summary>The FormID names several placements; the occurrence list is shown.</summary>
    Ambiguous,

    /// <summary>The record is not in the record browser; the record title says so (today's message).</summary>
    Unavailable,

    /// <summary>A reference that must name an existing record named none; the requester shows its own notice.</summary>
    Unresolved,

    /// <summary>The record panel shows the record, but the tree could not place it (no tree, parent or row).</summary>
    PanelOnly,

    /// <summary>The record is selected through the search filter (deep in a large type group).</summary>
    Jumped,

    /// <summary>The record is selected and scrolled to in the tree.</summary>
    Revealed
}

/// <summary>One link navigation request.</summary>
/// <param name="FormId">The record to show.</param>
/// <param name="Origin">
///     The location the click leaves, captured when the click happened; null pushes no history.
/// </param>
/// <param name="RequireExistingRecord">
///     True for a reference whose record may not exist (Dialogue Views): the request leaves the current tab and the
///     history alone until the record is found, and reports <see cref="RecordNavigationOutcome.Unresolved" /> when it
///     is not.
/// </param>
/// <typeparam name="TLocation">The document's history location type.</typeparam>
internal sealed record RecordLinkRequest<TLocation>(uint FormId, TLocation? Origin, bool RequireExistingRecord)
    where TLocation : class;

/// <summary>The record document's steps of a link navigation, each a call into the existing app code.</summary>
/// <typeparam name="TRecord">The record browser node type.</typeparam>
internal interface IRecordLinkHost<TRecord> where TRecord : class
{
    /// <summary>Whether the Dialogue tab owns this FormID (the decision of TryNavigateToDialogueRecord).</summary>
    bool RoutesToDialogue(uint formId);

    /// <summary>Opens the FormID in the Dialogue tab (synchronous; may defer its own work with a ticket).</summary>
    void RouteToDialogue(uint formId);

    /// <summary>Selects the Records tab when it is not selected.</summary>
    void SelectRecordsTab();

    /// <summary>The records are browsable but the record tree has not been built.</summary>
    bool TreeMissing { get; }

    /// <summary>Stage 1: waits for the semantic records (EnsureSemanticParseAsync).</summary>
    Task PrepareRecordsAsync();

    /// <summary>Whether stage 1 left semantic records to build the tree from.</summary>
    bool RecordsPrepared { get; }

    /// <summary>Stage 2: builds the record tree (PopulateDataBrowserAsync, single flight).</summary>
    Task PopulateTreeAsync();

    /// <summary>Whether the FormID index is published.</summary>
    bool IndexReady { get; }

    /// <summary>Stage 3: the background index build in flight, or null.</summary>
    Task? IndexBuild { get; }

    /// <summary>Shows the index wait (the progress bar and status of the Records placeholder).</summary>
    void BeginIndexWait();

    /// <summary>Ends the index wait display; called only while the request's source is current.</summary>
    void EndIndexWait();

    /// <summary>
    ///     Builds the index on the calling thread when no build published one (does nothing without a tree).
    /// </summary>
    void BuildIndexNow();

    /// <summary>Whether the FormID names several placements.</summary>
    bool IsAmbiguous(uint formId);

    /// <summary>The record's node in the index, or null.</summary>
    TRecord? Find(uint formId);

    /// <summary>Shows the occurrence list of an ambiguous FormID.</summary>
    void ShowOccurrences(uint formId);

    /// <summary>Shows that the record is not available in Records (today's title text).</summary>
    void ShowUnavailable(uint formId);

    /// <summary>Shows the requester's own notice for a reference that names no existing record.</summary>
    void ShowUnresolved(uint formId);
}

/// <summary>
///     The sequence of a record link navigation: dialogue route, Records tab, the three waiting stages (semantic
///     records, tree, index), the lookup, the history push and the reveal. The push happens at the commit point,
///     immediately before the first publication of the result, so a request that loses its authority or fails in a
///     stage leaves the history and the selection as they were.
/// </summary>
internal static class RecordLinkNavigation
{
    /// <summary>Runs one link navigation under a new ticket.</summary>
    /// <param name="host">The document's steps.</param>
    /// <param name="authority">The document's authority; a new ticket is taken here.</param>
    /// <param name="history">
    ///     The document's history; holds the origin as pending while the request waits and receives it at the commit
    ///     point only.
    /// </param>
    /// <param name="request">The FormID, the origin and the existence requirement.</param>
    /// <param name="historyChanged">
    ///     Called when the history's answers change: the pending origin set, the push, or the pending origin dropped
    ///     without a push (the app refreshes its Back and Forward buttons).
    /// </param>
    /// <param name="reveal">The reveal stage (RecordTreeReveal over the app's tree), given the same ticket.</param>
    /// <typeparam name="TRecord">The record browser node type.</typeparam>
    /// <typeparam name="TLocation">The history location type.</typeparam>
    /// <returns>How the navigation ended. A stage's exception propagates unchanged, with nothing pushed.</returns>
    internal static async Task<RecordNavigationOutcome> NavigateAsync<TRecord, TLocation>(
        IRecordLinkHost<TRecord> host,
        RecordNavigationAuthority authority,
        RecordNavigationHistory<TLocation> history,
        RecordLinkRequest<TLocation> request,
        Action historyChanged,
        Func<TRecord, RecordNavigationTicket, Task<RecordNavigationOutcome>> reveal)
        where TRecord : class
        where TLocation : class
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(authority);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(historyChanged);
        ArgumentNullException.ThrowIfNull(reveal);

        var ticket = authority.Begin();
        if (request.Origin is { } pendingOrigin)
        {
            // While this request waits, the history answers as the old push at the click did: Back returns to the
            // origin, Forward is off. Nothing enters the stacks before the commit.
            history.BeginPending(pendingOrigin, ticket);
            historyChanged();
        }

        try
        {
            return await RunAsync(host, authority, history, request, historyChanged, reveal, ticket);
        }
        finally
        {
            // Retired, unresolved or failed without a commit: the buttons follow the history as it now stands.
            if (history.EndPending(ticket))
            {
                historyChanged();
            }
        }
    }

    private static async Task<RecordNavigationOutcome> RunAsync<TRecord, TLocation>(
        IRecordLinkHost<TRecord> host,
        RecordNavigationAuthority authority,
        RecordNavigationHistory<TLocation> history,
        RecordLinkRequest<TLocation> request,
        Action historyChanged,
        Func<TRecord, RecordNavigationTicket, Task<RecordNavigationOutcome>> reveal,
        RecordNavigationTicket ticket)
        where TRecord : class
        where TLocation : class
    {
        var formId = request.FormId;

        // Dialogue records route synchronously, exactly as before: the push, then the Dialogue tab.
        if (host.RoutesToDialogue(formId))
        {
            Commit();
            host.RouteToDialogue(formId);
            return RecordNavigationOutcome.RoutedToDialogue;
        }

        // Switch first so the Records placeholder's progress is visible, unless the record must be found first.
        if (!request.RequireExistingRecord)
        {
            host.SelectRecordsTab();
        }

        if (host.TreeMissing)
        {
            await host.PrepareRecordsAsync();
            if (!authority.MayPublish(ticket))
            {
                return RecordNavigationOutcome.Superseded;
            }

            if (host.RecordsPrepared)
            {
                await host.PopulateTreeAsync();
                if (!authority.MayPublish(ticket))
                {
                    return RecordNavigationOutcome.Superseded;
                }
            }
        }

        if (!host.IndexReady)
        {
            if (host.IndexBuild is { } build)
            {
                host.BeginIndexWait();
                try
                {
                    await build;
                }
                finally
                {
                    // Another source owns the placeholder now; this request never touches it again.
                    if (authority.IsSourceCurrent(ticket))
                    {
                        host.EndIndexWait();
                    }
                }

                if (!authority.MayPublish(ticket))
                {
                    return RecordNavigationOutcome.Superseded;
                }
            }

            if (!host.IndexReady)
            {
                host.BuildIndexNow();
            }
        }

        if (host.IsAmbiguous(formId))
        {
            Enter();
            host.ShowOccurrences(formId);
            return RecordNavigationOutcome.Ambiguous;
        }

        if (host.Find(formId) is not { } record)
        {
            if (request.RequireExistingRecord)
            {
                host.ShowUnresolved(formId);
                return RecordNavigationOutcome.Unresolved;
            }

            Commit();
            host.ShowUnavailable(formId);
            return RecordNavigationOutcome.Unavailable;
        }

        Enter();
        return await reveal(record, ticket);

        // A required record selects Records only once it is known to exist; then the push, as for any link.
        void Enter()
        {
            if (request.RequireExistingRecord)
            {
                host.SelectRecordsTab();
            }

            Commit();
        }

        void Commit()
        {
            if (request.Origin is { } origin)
            {
                history.EndPending(ticket);
                history.Push(origin, ticket.SourceGeneration);
                historyChanged();
            }
        }
    }
}
