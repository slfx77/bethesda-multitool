namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     One navigation request of a record document, fixed when it starts: the source generation it was issued under
///     and its place in the document's request order. A value, never mutated.
/// </summary>
/// <param name="SourceGeneration">The document's source generation when the request started.</param>
/// <param name="Sequence">The request's number in the document's order (the first request is 1).</param>
internal readonly record struct RecordNavigationTicket(long SourceGeneration, long Sequence);

/// <summary>
///     Publication authority for the navigations of one record document (Explore &gt; Data and the recovery
///     document): FormID links, Back and Forward, the quest page's way back, Dialogue Views references and the
///     cross-tab views. A continuation may publish only while its ticket is the latest request under the current
///     source; every continuation asks after each wait and immediately before each publication.
/// </summary>
/// <remarks>
///     Used on the owning UI thread only. No clock, no timer, no static state. A source replacement, a reset and a
///     load-order change call <see cref="RenewSource" />; a newer request (<see cref="Begin" />) or a direct user
///     selection (<see cref="Supersede" />) retires every older ticket of the same document. The source generation is
///     also the record tree populates' own guard (a populate begun under an older source publishes nothing).
/// </remarks>
internal sealed class RecordNavigationAuthority
{
    private long _sourceGeneration;
    private long _sequence;

    /// <summary>The current source generation; stamped on history entries and read by the tree populates.</summary>
    internal long SourceGeneration => _sourceGeneration;

    /// <summary>
    ///     The ticket of the latest request (sequence 0 before the first request, which never publishes).
    /// </summary>
    internal RecordNavigationTicket Latest => new(_sourceGeneration, _sequence);

    /// <summary>Starts a request; every older ticket of this document loses its authority.</summary>
    /// <returns>The new request's ticket.</returns>
    internal RecordNavigationTicket Begin()
    {
        _sequence++;
        return Latest;
    }

    /// <summary>Retires every older ticket without starting a request (a direct selection by the user).</summary>
    internal void Supersede() => _sequence++;

    /// <summary>
    ///     Retires every ticket issued under the current source; called before the source starts to change.
    /// </summary>
    internal void RenewSource() => _sourceGeneration++;

    /// <summary>
    ///     Whether the ticket was issued under the current source (a newer request does not change this).
    /// </summary>
    /// <param name="ticket">The ticket captured when the request started.</param>
    /// <returns>True when no source replacement, reset or load-order change happened since.</returns>
    internal bool IsSourceCurrent(RecordNavigationTicket ticket) =>
        ticket.Sequence != 0 && ticket.SourceGeneration == _sourceGeneration;

    /// <summary>Whether the request may still publish: same source and no newer request.</summary>
    /// <param name="ticket">The ticket captured when the request started.</param>
    /// <returns>True only for the latest request under the current source.</returns>
    internal bool MayPublish(RecordNavigationTicket ticket) =>
        IsSourceCurrent(ticket) && ticket.Sequence == _sequence;
}
