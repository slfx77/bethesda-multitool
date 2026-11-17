using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     A record document's unified Back and Forward history. Each entry carries the source generation it was made
///     under; an entry of an older source is dropped, never restored (its location points into a tree that is gone).
/// </summary>
/// <typeparam name="TLocation">The document's location type (the app's UnifiedNavLocation).</typeparam>
/// <remarks>
///     Used on the owning UI thread only. The rules are those the tab's two stacks had before this type: the back
///     list keeps at most <see cref="Limit" /> entries (the oldest goes first), a push clears the forward list, and a
///     Back or Forward move keeps the current location on the other list without a limit. A link navigation pushes its
///     origin only when it commits, but while it waits the history answers as the old stacks did after their push at
///     the click: the waiting request's origin is held as the pending origin, Back is possible and returns to it,
///     Forward is not (the click had cleared it). The pending origin counts only while its request is the latest
///     request under the current source (<see cref="RecordNavigationAuthority.Latest" />).
/// </remarks>
internal sealed class RecordNavigationHistory<TLocation> where TLocation : class
{
    /// <summary>The most entries a push keeps on the back list.</summary>
    internal const int Limit = 100;

    private readonly List<Entry> _back = [];
    private readonly List<Entry> _forward = [];
    private TLocation? _pendingOrigin;
    private RecordNavigationTicket _pendingTicket;

    /// <summary>Entries on the back list, stale ones included until a move drops them.</summary>
    internal int BackCount => _back.Count;

    /// <summary>Entries on the forward list, stale ones included until a move drops them.</summary>
    internal int ForwardCount => _forward.Count;

    /// <summary>Records the location a navigation leaves; clears the forward list.</summary>
    /// <param name="location">The location captured when the navigation started.</param>
    /// <param name="sourceGeneration">The source generation the location belongs to.</param>
    internal void Push(TLocation location, long sourceGeneration)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (_back.Count >= Limit)
        {
            _back.RemoveAt(0);
        }

        _back.Add(new Entry(location, sourceGeneration));
        _forward.Clear();
    }

    /// <summary>Takes the newest back entry of the current source; keeps the current location for Forward.</summary>
    /// <param name="current">The location shown now, or null when it cannot be recorded.</param>
    /// <param name="sourceGeneration">The current source generation.</param>
    /// <param name="target">The location to restore.</param>
    /// <returns>False, with nothing recorded, when no entry of the current source is left.</returns>
    internal bool TryBack(TLocation? current, long sourceGeneration, [NotNullWhen(true)] out TLocation? target) =>
        TryMove(_back, _forward, current, sourceGeneration, out target);

    /// <summary>Takes the newest forward entry of the current source; keeps the current location for Back.</summary>
    /// <param name="current">The location shown now, or null when it cannot be recorded.</param>
    /// <param name="sourceGeneration">The current source generation.</param>
    /// <param name="target">The location to restore.</param>
    /// <returns>False, with nothing recorded, when no entry of the current source is left.</returns>
    internal bool TryForward(TLocation? current, long sourceGeneration, [NotNullWhen(true)] out TLocation? target) =>
        TryMove(_forward, _back, current, sourceGeneration, out target);

    /// <summary>
    ///     Forgets both lists and the pending origin (a source replacement, a reset, a load-order change).
    /// </summary>
    internal void Clear()
    {
        _back.Clear();
        _forward.Clear();
        _pendingOrigin = null;
    }

    /// <summary>
    ///     Holds the origin of a link navigation that has started and not committed; a newer request's origin
    ///     replaces it (one entry, never two).
    /// </summary>
    /// <param name="origin">The location the click left, captured at the click.</param>
    /// <param name="ticket">The request's ticket.</param>
    internal void BeginPending(TLocation origin, RecordNavigationTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(origin);
        _pendingOrigin = origin;
        _pendingTicket = ticket;
    }

    /// <summary>Forgets the pending origin when it is still the given request's.</summary>
    /// <param name="ticket">The request's ticket.</param>
    /// <returns>True when the request's pending origin was forgotten here.</returns>
    internal bool EndPending(RecordNavigationTicket ticket)
    {
        if (_pendingOrigin is null || _pendingTicket != ticket)
        {
            return false;
        }

        _pendingOrigin = null;
        return true;
    }

    /// <summary>
    ///     Whether Back has somewhere to go: an entry, or the origin of the latest request still waiting.
    /// </summary>
    /// <param name="latest">The authority's latest ticket.</param>
    /// <returns>The Back button's enabled state.</returns>
    internal bool CanGoBack(RecordNavigationTicket latest) => _back.Count > 0 || IsPending(latest);

    /// <summary>
    ///     Whether Forward has somewhere to go: an entry, and no waiting link (its click cleared Forward).
    /// </summary>
    /// <param name="latest">The authority's latest ticket.</param>
    /// <returns>The Forward button's enabled state.</returns>
    internal bool CanGoForward(RecordNavigationTicket latest) => _forward.Count > 0 && !IsPending(latest);

    /// <summary>
    ///     Back while the latest request waits: returns its origin and leaves the stacks as the old click and Back
    ///     left them: the back list as before the click (nothing pushed, nothing popped), the forward list cleared and
    ///     then holding <paramref name="current" /> when it is not null.
    /// </summary>
    /// <param name="current">The location shown now, or null when it cannot be recorded.</param>
    /// <param name="latest">The authority's latest ticket.</param>
    /// <param name="origin">The waiting request's origin, to restore.</param>
    /// <returns>False, with nothing changed, when no request of the latest ticket is waiting.</returns>
    internal bool TryReturnToPending(TLocation? current, RecordNavigationTicket latest,
        [NotNullWhen(true)] out TLocation? origin)
    {
        if (_pendingOrigin is not { } pending || _pendingTicket != latest)
        {
            origin = null;
            return false;
        }

        _pendingOrigin = null;
        _forward.Clear();
        if (current is not null)
        {
            _forward.Add(new Entry(current, latest.SourceGeneration));
        }

        origin = pending;
        return true;
    }

    private bool IsPending(RecordNavigationTicket latest) => _pendingOrigin is not null && _pendingTicket == latest;

    private static bool TryMove(List<Entry> from, List<Entry> to, TLocation? current, long sourceGeneration,
        [NotNullWhen(true)] out TLocation? target)
    {
        // Entries are added in time order and generations only grow, so a stale top means every entry below it
        // is stale too: drop them all.
        while (from.Count > 0 && from[^1].SourceGeneration != sourceGeneration)
        {
            from.RemoveAt(from.Count - 1);
        }

        if (from.Count == 0)
        {
            target = null;
            return false;
        }

        if (current is not null)
        {
            to.Add(new Entry(current, sourceGeneration));
        }

        target = from[^1].Location;
        from.RemoveAt(from.Count - 1);
        return true;
    }

    private readonly record struct Entry(TLocation Location, long SourceGeneration);
}
