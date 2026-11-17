using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Orchestration;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The Actors tab's record source, lent by the Data pane to the Assets pane (plan slice A9): the plugin it was opened
///     for, its actor rows in the tab's order, and the two routes that read its actor service, which are the tab's own.
///     <list type="bullet">
///         <item>
///             <see cref="Tiles" />: the tab's tile route, so a tile drawn for one pane shows in the other and none is
///             composed twice (<see cref="ActorTileRoute" />). Null when the tab draws no tiles for the source (it could
///             not be stated) or there is no actor service (a plugin whose archives hold no meshes).
///         </item>
///         <item>
///             <see cref="PrepareScene" />: the tab's viewer route, the scene its 3D view loads for an actor, with the tab's
///             display options as they stand. Null without an actor service.
///         </item>
///     </list>
///     <para>
///         The Data pane retires the source before it releases the actor service (<see cref="RetireAsync" />): no scene
///         build may start after that, and the retirement completes once the builds in flight have returned, so the
///         service is released only after the Assets pane has stopped using it. The tiles drain through the tile route,
///         which the tab's tile loader retires.
///     </para>
/// </summary>
internal sealed class AssetActorSource
{
    private readonly Func<NpcListItem, Func<CancellationToken, BethesdaViewerScene?>>? _prepareScene;
    private readonly Action<double>? _requestThumbnailScale;
    private readonly UserDrain _users = new();

    /// <summary>Lends one record source's actors.</summary>
    /// <param name="pluginPath">The full path of the plugin the Data pane opened.</param>
    /// <param name="actors">The Actors tab's rows; copied, so a later list does not change this source.</param>
    /// <param name="raceName">Resolves a race FormID to its display name; read on the UI thread.</param>
    /// <param name="tiles">The tab's tile route, or null when it draws no tiles for this source.</param>
    /// <param name="prepareScene">
    ///     Called on the UI thread with an actor; reads the tab's display options and returns the work that composes the
    ///     actor's viewer scene on a worker. Null when there is no actor service.
    /// </param>
    /// <param name="requestThumbnailScale">
    ///     Requests the lender's thumbnail scale on the UI thread, including while its own gallery is hidden.
    /// </param>
    internal AssetActorSource(string pluginPath, IEnumerable<NpcListItem> actors, Func<uint, string?> raceName,
        ActorTileRoute? tiles, Func<NpcListItem, Func<CancellationToken, BethesdaViewerScene?>>? prepareScene,
        Action<double>? requestThumbnailScale = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginPath);
        ArgumentNullException.ThrowIfNull(actors);
        ArgumentNullException.ThrowIfNull(raceName);
        PluginPath = pluginPath;
        Actors = Array.AsReadOnly(actors.ToArray());
        RaceName = raceName;
        Tiles = tiles;
        _prepareScene = prepareScene;
        _requestThumbnailScale = requestThumbnailScale;
    }

    /// <summary>The full path of the plugin the record source was opened for.</summary>
    internal string PluginPath { get; }

    /// <summary>Every NPC and creature the Actors tab lists for the source.</summary>
    internal IReadOnlyList<NpcListItem> Actors { get; }

    /// <summary>Resolves a race FormID to its display name for a caption; read on the UI thread.</summary>
    internal Func<uint, string?> RaceName { get; }

    /// <summary>The Actors tab's tile route for the source, or null when no tile can be drawn for it.</summary>
    internal ActorTileRoute? Tiles { get; private set; }

    /// <summary>Raised synchronously on the UI thread after the lender withdraws or replaces only the tile route.</summary>
    internal event EventHandler? TilesChanged;

    /// <summary>Whether an actor's viewer scene can be composed: the source has an actor service and has not retired.</summary>
    internal bool CanPreview => _prepareScene is not null && !_users.IsRetired;

    /// <summary>Whether the Data pane has retired the source.</summary>
    internal bool IsRetired => _users.IsRetired;

    /// <summary>The scene builds in flight.</summary>
    internal int ScenesInFlight => _users.Users;

    /// <summary>
    ///     Requests artwork at the Assets gallery's current scale without changing actor rows or preview authority.
    ///     Call on the UI thread; requests after source retirement are ignored.
    /// </summary>
    /// <param name="scale">The positive, finite display scale.</param>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not positive and finite.</exception>
    internal void RequestThumbnailScale(double scale)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The thumbnail scale must be positive and finite.");
        }

        if (!IsRetired)
        {
            _requestThumbnailScale?.Invoke(scale);
        }
    }

    /// <summary>
    ///     Withdraws or replaces artwork on the UI thread without retiring scene authority or any route. The lender
    ///     supplies a route for this actor service and owns its retirement. Publication precedes synchronous notification:
    ///     an observer failure propagates but does not restore the previous route, and observers may reenter or retire
    ///     this source. Repeating the current route does not notify again.
    /// </summary>
    /// <param name="route">The lender's active tile route, or null while its old route drains.</param>
    /// <exception cref="InvalidOperationException">The source or the supplied route has retired.</exception>
    internal void UpdateTiles(ActorTileRoute? route)
    {
        if (IsRetired || route is { IsRetired: true })
        {
            throw new InvalidOperationException("A retired actor source or tile route cannot publish thumbnails.");
        }

        if (ReferenceEquals(Tiles, route))
        {
            return;
        }

        Tiles = route;
        TilesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    ///     Prepares one actor's viewer scene through the Actors tab's viewer route. Call on the UI thread: the tab's display
    ///     options are read now. The returned work runs on a worker and is refused once the source has retired.
    /// </summary>
    /// <param name="actor">One of <see cref="Actors" />.</param>
    /// <returns>The work, or null when the source cannot compose scenes (see <see cref="CanPreview" />).</returns>
    internal Func<CancellationToken, BethesdaViewerScene?>? PrepareScene(NpcListItem actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (_prepareScene is not { } prepare || _users.IsRetired)
        {
            return null;
        }

        var compose = prepare(actor);
        return token =>
        {
            if (!_users.TryEnter())
            {
                throw new OperationCanceledException("The actor source retired before the scene was composed.");
            }

            try
            {
                token.ThrowIfCancellationRequested();
                return compose(token);
            }
            finally
            {
                _users.Exit();
            }
        };
    }

    /// <summary>Refuses new scene builds and completes once the builds in flight have returned; it never faults.</summary>
    /// <returns>The retirement, the same task on every call.</returns>
    internal Task RetireAsync()
    {
        return _users.RetireAsync();
    }
}
