namespace BethesdaMultitool.Core.Resources;

/// <summary>
///     Decides when the radius policy asks the reference and terrain caches to trim inactive residents. A trim is
///     requested on a Shed rising edge, a growth-hold rising edge or a radius step, and passed on at the first
///     observation whose demand census is complete. A trim the reference demand CANCELLED before it completed (coverage
///     lost, an overflow latched, a refusal while a protection set was full) is requested again at the first
///     observation where the census is complete, no overflow is latched, and Shed or the hold still holds; a complete
///     observation where neither holds forgets it, and it is never replayed later. A trim that completed is not
///     requested again by this rule (FO76-REFS-MOTION FB-2). Pure, so the decision runs headless; the view holds the
///     wiring only.
/// </summary>
internal sealed class InactiveTrimRequestPolicy
{
    private bool _requested;
    private bool _wasShedding;
    private bool _wasHeld;
    private bool _cancelled;
    // -1: no count seen yet, so the next observed count is a baseline, not a cancellation.
    private long _seenCancellations = -1;

    /// <summary>Gets whether a trim is requested and not yet passed on.</summary>
    internal bool Requested => _requested;

    /// <summary>Gets whether a cancelled trim waits to be requested again.</summary>
    internal bool CancelledPending => _cancelled;

    /// <summary>Requests a trim after the radius policy stepped the radius down.</summary>
    internal void Request() => _requested = true;

    /// <summary>Consumes one live frame and returns whether the caches should start a trim now.</summary>
    /// <param name="shedding">Whether either heap's pressure zone is Shed or worse this frame.</param>
    /// <param name="admissionHeld">Whether prepared current demand is held by the live growth hold.</param>
    /// <param name="demandComplete">Whether this frame's demand census is complete at the drawn radius.</param>
    /// <param name="overflowLatched">Whether a census or protection overflow is latched (C.8: it authorizes no
    /// trim).</param>
    /// <param name="trimCancellations">The reference demand's monotonic count of cancelled trims, or null when the
    /// frame drew no references (no change).</param>
    /// <returns>True when the trim is passed on this frame.</returns>
    internal bool Observe(bool shedding, bool admissionHeld, bool demandComplete, bool overflowLatched,
        long? trimCancellations)
    {
        _requested |= shedding && !_wasShedding;
        // Give existing inactive residents a chance to retire before sustained Watch can
        // reduce coverage. Held queued payloads are not themselves a pending retirement.
        _requested |= admissionHeld && !_wasHeld;
        _wasShedding = shedding;
        _wasHeld = admissionHeld;
        if (trimCancellations is { } count)
        {
            if (_seenCancellations >= 0 && count != _seenCancellations)
            {
                _cancelled = true;
            }
            _seenCancellations = count;
        }
        // Decided at a complete observation only: the hold is defined only against a complete census, so on the
        // stand-in it is unknown, not ended.
        if (_cancelled && demandComplete)
        {
            if (!shedding && !admissionHeld)
            {
                // The condition that asked for the trim has ended: forgotten, not replayed later.
                _cancelled = false;
            }
            else if (!overflowLatched)
            {
                _cancelled = false;
                _requested = true;
            }
        }
        if (!demandComplete || !_requested)
        {
            return false;
        }
        _requested = false;
        return true;
    }

    /// <summary>Starts a new world: nothing requested, no edge remembered, the next count is a new baseline.</summary>
    internal void Reset()
    {
        _requested = false;
        _wasShedding = false;
        _wasHeld = false;
        _cancelled = false;
        _seenCancellations = -1;
    }
}
