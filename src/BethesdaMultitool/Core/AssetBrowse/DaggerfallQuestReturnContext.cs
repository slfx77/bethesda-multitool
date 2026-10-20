using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The Explore pane hosting a Daggerfall quest page.</summary>
internal enum DaggerfallQuestPageHostKind
{
    /// <summary>Explore &gt; Data &gt; Records, for a DQST record.</summary>
    Data,

    /// <summary>Explore &gt; Assets, for a .QBN or .QRC leaf.</summary>
    Assets
}

/// <summary>What the Data pane shows for a DQST record.</summary>
internal enum DaggerfallQuestPageMode
{
    /// <summary>The quest page.</summary>
    Quest,

    /// <summary>The record's property list.</summary>
    Fields
}

/// <summary>
///     Where a quest page was scrolled: the vertical offset of its list (approximate when the page is rebuilt, until
///     Shared offers row anchors, the quest view design's Q5) and the link occurrence followed, kept for that anchor
///     API.
/// </summary>
/// <param name="VerticalOffset">The list's vertical scroll offset, in device-independent pixels.</param>
/// <param name="Occurrence">The followed link's occurrence index, or null.</param>
internal readonly record struct DaggerfallQuestPageAnchor(double VerticalOffset, int? Occurrence);

/// <summary>What a pane showed of a quest: its mode and where its page was scrolled.</summary>
/// <param name="Mode">Quest or Fields (the Assets pane always shows the quest).</param>
/// <param name="Anchor">The page's scroll position.</param>
internal sealed record DaggerfallQuestPageState(DaggerfallQuestPageMode Mode, DaggerfallQuestPageAnchor Anchor);

/// <summary>
///     The quest page a map or movie link left: the exact source opening, the host, the quest and its leaf, the DQST
///     record (Data host; 0 for Assets), the mode and the anchor. A borrowed marker: it holds no lease and is never
///     valid for another opening, even one with an identical tree.
/// </summary>
/// <param name="Snapshot">The opening the page belonged to.</param>
/// <param name="Host">The pane that hosted the page.</param>
/// <param name="QuestName">The quest's name, for the return command's caption.</param>
/// <param name="SelectedPath">The quest leaf's virtual path.</param>
/// <param name="RecordFormId">The DQST record's FormID (Data host), or 0.</param>
/// <param name="State">The page's mode and scroll position.</param>
internal sealed record DaggerfallQuestReturnContext(BrowserSnapshot Snapshot, DaggerfallQuestPageHostKind Host,
    string QuestName, string SelectedPath, uint RecordFormId, DaggerfallQuestPageState State)
{
    /// <summary>
    ///     Whether the context may still be followed: its opening is exactly the current one and has not retired.
    /// </summary>
    /// <param name="current">Explore's current opening, or null.</param>
    /// <returns>Whether the context is valid.</returns>
    internal bool IsValidFor(BrowserSnapshot? current) => current is not null && ReferenceEquals(Snapshot, current) &&
                                                          !current.CancellationToken.IsCancellationRequested;
}

/// <summary>
///     A quest page state waiting for its DQST record in Explore &gt; Data: for exactly the history entry's node, or
///     (the way back from Maps or Assets, which selects the record again) for the DQST record with that FormID, which a
///     record of any other type never matches.
/// </summary>
/// <param name="Node">The history entry's node, or null for a FormID restore.</param>
/// <param name="FormId">The DQST record's FormID (a FormID restore), or 0.</param>
/// <param name="State">The page's mode and scroll position.</param>
internal sealed record DaggerfallQuestPendingRestore(object? Node, uint FormId, DaggerfallQuestPageState State)
{
    /// <summary>A history entry's restore, for exactly its node.</summary>
    /// <param name="node">The node the history selects.</param>
    /// <param name="state">The node's recorded state.</param>
    /// <returns>The restore.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static DaggerfallQuestPendingRestore ForNode(object node, DaggerfallQuestPageState state)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(state);
        return new DaggerfallQuestPendingRestore(node, 0, state);
    }

    /// <summary>The way back's restore, for the DQST record with this FormID.</summary>
    /// <param name="formId">The DQST record's FormID.</param>
    /// <param name="state">The page's state when the link was followed.</param>
    /// <returns>The restore.</returns>
    /// <exception cref="ArgumentNullException">The state is null.</exception>
    internal static DaggerfallQuestPendingRestore ForRecord(uint formId, DaggerfallQuestPageState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new DaggerfallQuestPendingRestore(null, formId, state);
    }

    /// <summary>Whether a selected node is the one this restore waits for.</summary>
    /// <param name="node">The selected node.</param>
    /// <param name="record">The node's data object.</param>
    /// <returns>Whether the restore applies to it.</returns>
    internal bool Matches(object node, object? record) => Node is not null
        ? ReferenceEquals(Node, node)
        : record is GenericEsmRecord candidate && candidate.FormId == FormId &&
          DaggerfallQuestAssetLocator.QuestNameOf(record) is not null;
}

/// <summary>
///     Explore's one pending way back to a quest page: set by a relay that opened, taken by the return command, and
///     dropped when a newer relay replaces it, when its opening is no longer current, or when the source is replaced.
///     Use on the UI thread.
/// </summary>
internal sealed class DaggerfallQuestReturnSlot
{
    private DaggerfallQuestReturnContext? _context;

    /// <summary>Keeps a relay's return context, replacing any earlier one.</summary>
    /// <param name="context">The context.</param>
    /// <exception cref="ArgumentNullException">The context is null.</exception>
    internal void Set(DaggerfallQuestReturnContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
    }

    /// <summary>The pending context when it is valid for the current opening; a stale one is dropped.</summary>
    /// <param name="current">Explore's current opening, or null.</param>
    /// <returns>The context, or null.</returns>
    internal DaggerfallQuestReturnContext? Peek(BrowserSnapshot? current)
    {
        if (_context is { } context && !context.IsValidFor(current))
            _context = null;
        return _context;
    }

    /// <summary>
    ///     Takes the pending context when it is valid for the current opening; the slot is empty afterwards.
    /// </summary>
    /// <param name="current">Explore's current opening, or null.</param>
    /// <returns>The context, or null.</returns>
    internal DaggerfallQuestReturnContext? TryTake(BrowserSnapshot? current)
    {
        var context = Peek(current);
        _context = null;
        return context;
    }

    /// <summary>Drops the pending context.</summary>
    internal void Clear() => _context = null;
}
