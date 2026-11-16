// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Owns the accepted actor HKX choice independently of a pending native preview.</summary>
/// <remarks>Used on the owning UI context. Source reads run through the existing actor loader; this
/// authority neither owns their source nor starts workers. A default choice is a real transaction.</remarks>
internal sealed class NpcHavokPreviewSelection
{
    private Request? _current;
    private BethesdaViewerScene? _prepared;
    private object? _source;
    private uint _formId;
    private bool _isCreature;

    /// <summary>The last native-ready choice for this source and actor; null uses source defaults.</summary>
    internal BethesdaViewerHavokSelection? Accepted { get; private set; }

    /// <summary>Captures one immutable choice and its exact source/actor authority.</summary>
    internal sealed class Request
    {
        internal Request(object source, uint formId, bool isCreature,
            BethesdaViewerHavokSelection? choice, bool changesSelection)
        {
            Source = source;
            FormId = formId;
            IsCreature = isCreature;
            Choice = choice;
            ChangesSelection = changesSelection;
        }

        internal object Source { get; }
        internal uint FormId { get; }
        internal bool IsCreature { get; }
        internal BethesdaViewerHavokSelection? Choice { get; }
        internal bool ChangesSelection { get; }
    }

    /// <summary>Registers explicit intent before any preceding load is drained.</summary>
    /// <param name="source">The retained actor service, compared by identity rather than path.</param>
    /// <param name="formId">The selected actor's exact record identity.</param>
    /// <param name="isCreature">The actor family belonging to that identity.</param>
    /// <param name="choice">The exact pair, or null to return to the source default.</param>
    /// <returns>The ticket required to prepare and admit this choice.</returns>
    internal Request BeginSelection(object source, uint formId, bool isCreature,
        BethesdaViewerHavokSelection? choice) => Begin(source, formId, isCreature, choice, true);

    /// <summary>Registers an ordinary reload using only the accepted choice.</summary>
    /// <param name="source">The current retained actor service.</param>
    /// <param name="formId">The selected record identity.</param>
    /// <param name="isCreature">The selected actor family.</param>
    /// <returns>A new ticket that supersedes pending choices without adopting them.</returns>
    internal Request BeginReload(object source, uint formId, bool isCreature) =>
        Begin(source, formId, isCreature,
            Owns(source, formId, isCreature) ? Accepted : null, false);

    /// <summary>Checks both latest intent and the actual source/actor currently displayed by the caller.</summary>
    /// <param name="request">The ticket captured before asynchronous work.</param>
    /// <param name="source">The current retained source.</param>
    /// <param name="formId">The current actor identity.</param>
    /// <param name="isCreature">The current actor family.</param>
    /// <returns>Whether this exact request still has publication authority.</returns>
    internal bool IsCurrent(Request request, object source, uint formId, bool isCreature) =>
        ReferenceEquals(_current, request) && ReferenceEquals(request.Source, source) &&
        request.FormId == formId && request.IsCreature == isCreature;

    /// <summary>Stages a nonnull scene without publishing or changing the accepted paths.</summary>
    /// <param name="request">The current immutable request.</param>
    /// <param name="prepare">The existing source-owned composition operation.</param>
    /// <param name="cancellationToken">Cancellation observed both before and after source retirement.</param>
    /// <returns>The current prepared scene, or null for no scene or a superseded request.</returns>
    internal async Task<BethesdaViewerScene?> PrepareAsync(Request request,
        Func<CancellationToken, Task<BethesdaViewerScene?>> prepare, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(prepare);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_current, request))
        {
            return null;
        }

        var scene = await prepare(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(_current, request))
        {
            return null;
        }

        _prepared = scene;
        return scene;
    }

    /// <summary>Admits only the exact staged scene after its first successful native presentation.</summary>
    /// <param name="request">The still-current request.</param>
    /// <param name="scene">The scene whose native outcome was acknowledged.</param>
    /// <param name="nativeReady">Whether that outcome was Ready rather than validation or submission failure.</param>
    /// <returns>Whether the accepted choice changed to this request.</returns>
    internal bool TryCommit(Request request, BethesdaViewerScene? scene, bool nativeReady)
    {
        if (!nativeReady || scene is null || !ReferenceEquals(_current, request) ||
            !ReferenceEquals(_prepared, scene))
        {
            return false;
        }

        Accepted = request.Choice;
        _prepared = null;
        return true;
    }

    /// <summary>Releases a candidate without changing accepted paths or invalidating later current-ticket guards.</summary>
    /// <param name="request">The completed, rejected or canceled request; stale cleanup is harmless.</param>
    internal void Discard(Request request)
    {
        if (ReferenceEquals(_current, request))
        {
            _prepared = null;
        }
    }

    /// <summary>Retires every ticket and accepted choice when the actor or source owner changes.</summary>
    internal void Reset()
    {
        _current = null;
        _prepared = null;
        _source = null;
        Accepted = null;
    }

    private Request Begin(object source, uint formId, bool isCreature,
        BethesdaViewerHavokSelection? choice, bool changesSelection)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!Owns(source, formId, isCreature))
        {
            Reset();
            _source = source;
            _formId = formId;
            _isCreature = isCreature;
        }

        _prepared = null;
        _current = new Request(source, formId, isCreature, choice, changesSelection);
        return _current;
    }

    private bool Owns(object source, uint formId, bool isCreature) =>
        ReferenceEquals(_source, source) && _formId == formId && _isCreature == isCreature;
}
