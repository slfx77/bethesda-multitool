using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Explore's one quest preview service per current source opening, shared by the Data and Assets quest pages so the
///     install's reference index is built once (<see cref="DaggerfallQuestPreviewSource" /> caches it per opening). A
///     service whose disposal failed is retained and retried at the next retirement and at disposal, as the service's
///     contract requires; it is never dropped.
/// </summary>
/// <remarks>
///     <para>
///         The opcode table is the 1.07 one with the install's COUNT.DAT (<see cref="Build" />), the choice the DQST
///         records make (<c>DaggerfallRecordSource.PopulateQuests</c>, through
///         <c>DaggerfallQbnOpcodes.ForDataRoot</c>); the page's facts name the table it used.
///     </para>
///     <para>
///         A retirement starts before the panes drain their pages (<see cref="BeginRetire" />): the service stops
///         admitting work and cancels its shared index build at once, so a page waiting on that build drains promptly;
///         <see cref="RetireAsync" /> completes it after the panes closed. Each service gets one disposal attempt per
///         retirement. A service whose retirement began is never current again (<see cref="IsCurrent" />), even
///         when a replacement that failed attaches its opening again, so a page publishes nothing that service
///         returned.
///     </para>
///     <para>
///         Single-threaded by contract: only Explore and its panes call it, on the window's UI thread, its awaits
///         resume on the caller's context, and nothing it calls re-enters it. It holds no lease: each service's
///         operations own theirs.
///     </para>
/// </remarks>
internal sealed class DaggerfallQuestPreviewOwner : IAsyncDisposable
{
    /// <summary>The opcode table every service of this owner reads programs with.</summary>
    internal const DaggerfallQbnBuild Build = DaggerfallQbnBuild.Release107;

    private readonly List<DaggerfallQuestPreviewSource> _retained = [];
    private readonly Dictionary<DaggerfallQuestPreviewSource, Task> _begun = [];
    private DaggerfallQuestPreviewSource? _service;
    private bool _closed;

    /// <summary>The current source opening, or null between a retirement's start and the next attachment.</summary>
    internal BrowserSnapshot? Current { get; private set; }

    /// <summary>How many services wait for a disposal retry.</summary>
    internal int RetainedCount => _retained.Count;

    /// <summary>Records the opening Explore just published; creates nothing yet.</summary>
    /// <param name="snapshot">The new current opening.</param>
    /// <exception cref="ArgumentNullException">The snapshot is null.</exception>
    /// <exception cref="ObjectDisposedException">The owner was disposed.</exception>
    /// <exception cref="InvalidOperationException">The previous opening was not retired.</exception>
    internal void Attach(BrowserSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ObjectDisposedException.ThrowIf(_closed, this);
        if (Current is not null)
            throw new InvalidOperationException(
                "Retire the previous opening's quest previews before attaching another.");
        Current = snapshot;
    }

    /// <summary>
    ///     The opening's preview service, created on first use: only for the current, live opening of a
    ///     Daggerfall-profiled Bethesda source; null for anything else.
    /// </summary>
    /// <param name="snapshot">The opening a page belongs to.</param>
    /// <returns>The service, or null.</returns>
    internal DaggerfallQuestPreviewSource? For(BrowserSnapshot? snapshot)
    {
        if (_closed || snapshot is null || !ReferenceEquals(snapshot, Current) ||
            snapshot.CancellationToken.IsCancellationRequested ||
            snapshot.Source is not BethesdaBrowseSource { Session.Profile.Game: BethesdaGame.Daggerfall })
            return null;
        _service ??= new DaggerfallQuestPreviewSource(snapshot, Build);
        return _service;
    }

    /// <summary>
    ///     Whether a service is the one this owner holds for its current opening: from its creation
    ///     (<see cref="For" />) until its retirement begins (<see cref="BeginRetire" />), and never again, even when a
    ///     replacement that failed attaches the same opening again (that opening's next page gets a new service). A
    ///     page publishes nothing from a service that is not current
    ///     (<see cref="DaggerfallQuestPagePublication.Decide" />). Reads state only.
    /// </summary>
    /// <param name="service">The service a page's run used.</param>
    /// <returns>Whether it is the current opening's service.</returns>
    /// <exception cref="ArgumentNullException">The service is null.</exception>
    internal bool IsCurrent(DaggerfallQuestPreviewSource service)
    {
        ArgumentNullException.ThrowIfNull(service);
        return ReferenceEquals(service, _service);
    }

    /// <summary>
    ///     Starts retiring the current opening before its panes drain their quest pages: forgets the opening, so no
    ///     service or page is prepared for it until it is attached again, and starts its service's disposal, which
    ///     closes the service's admission and cancels its shared index build at once
    ///     (<see cref="DaggerfallQuestPreviewSource.DisposeAsync" />). That disposal is the next
    ///     <see cref="RetireAsync" />'s attempt for the service, which is never current again
    ///     (<see cref="IsCurrent" />). Never throws.
    /// </summary>
    internal void BeginRetire()
    {
        Current = null;
        if (_service is not { } service)
            return;
        _service = null;
        _retained.Add(service);
        _begun[service] = service.DisposeAsync().AsTask();
    }

    /// <summary>
    ///     Completes a retirement: forgets the current opening and disposes its service unless
    ///     <see cref="BeginRetire" /> already started that, then retries every service whose disposal failed before;
    ///     each service gets one attempt, and one that still did not retire stays retained. Never throws, so a source
    ///     replacement is never blocked by an old service's cleanup.
    /// </summary>
    /// <returns>
    ///     The disposal failure (one, or an <see cref="AggregateException" />), or null when every service retired.
    /// </returns>
    internal async Task<Exception?> RetireAsync()
    {
        BeginRetire();
        List<Exception>? failures = null;
        foreach (var retained in _retained.ToArray())
        {
            try
            {
                // This retirement's attempt: the disposal BeginRetire started, else a retry of an earlier failure.
                await (_begun.Remove(retained, out var begun) ? begun : retained.DisposeAsync().AsTask());
            }
            catch (Exception failure)
            {
                (failures ??= []).Add(failure);
            }

            if (retained.IsRetired)
                _retained.Remove(retained);
        }

        return failures switch
        {
            null => null,
            [var single] => single,
            _ => new AggregateException("Quest preview services kept their sources.", failures)
        };
    }

    /// <summary>Refuses new services and retires every one.</summary>
    /// <returns>The disposal.</returns>
    /// <exception cref="AggregateException">A service still kept its source after the retry.</exception>
    public async ValueTask DisposeAsync()
    {
        _closed = true;
        var failure = await RetireAsync();
        if (_retained.Count > 0)
            throw new AggregateException("A quest preview service kept its source after disposal.",
                failure ?? new InvalidOperationException("A quest preview service did not retire."));
    }
}
