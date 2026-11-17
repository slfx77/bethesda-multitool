using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool;

/// <summary>
///     Lends the Actors tab's record source to the Assets pane (plan slice A9): the opened plugin's path, and once the tab's
///     list exists, an <see cref="AssetActorSource" /> holding that list, the tab's tile route and its viewer route. Explore
///     relays both to the Assets pane, whose plugin node then lists the same actors in the same order, draws their tiles
///     through the same cache and producer, and previews one through the same scene composition.
///     <para>
///         The source is published where the tab publishes its list (with meshes or without) and retired where the tab
///         releases its actor service, before the release: the service's deferred disposal waits for the retirement too,
///         so a scene the Assets pane is composing finishes first. A dump publishes nothing: its actors come from runtime
///         memory, not from a plugin the asset tree lists.
///     </para>
/// </summary>
public sealed partial class SingleFileTab
{
    private AssetActorSource? _assetActorSource;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213", Justification =
        "Borrowed event-source alias of _actorGallery; this partial unsubscribes while DisposeActorGalleryAsync owns its retirement.")]
    private ActorThumbnailGalleryController? _assetActorGallery;

    /// <summary>Raised when the actor source lent to the Assets pane is published, replaced or retired.</summary>
    internal event EventHandler? AssetActorSourceChanged;

    /// <summary>
    ///     The plugin whose actors the Actors tab lists: the opened ESM or ESP once its records are loaded; null for a dump,
    ///     a save, a classic install or nothing.
    /// </summary>
    internal string? AssetActorPluginPath =>
        _session.FileType == AnalysisFileType.EsmFile && _session.HasEsmRecords ? _session.FilePath : null;

    /// <summary>The source lent to the Assets pane, or null before the Actors tab's list exists.</summary>
    internal AssetActorSource? AssetActorSource => _assetActorSource;

    /// <summary>
    ///     Builds the Actors tab's list for the Assets pane the way selecting the Actors tab does: the same single-flight
    ///     populate, which publishes the source when it finishes. Nothing happens when the list exists or no plugin is open.
    /// </summary>
    /// <returns>Completes when the populate has finished; it never faults (the task runner logs failures).</returns>
    internal Task RequestAssetActorsAsync()
    {
        return AssetActorPluginPath is null || _session.NpcBrowserPopulated
            ? Task.CompletedTask
            : _tasks.RunExclusiveAsync("populate-npcs", PopulateNpcBrowserAsync);
    }

    /// <summary>
    ///     Publishes the Actors tab's freshly loaded list to the Assets pane, with the tab's tile route and viewer route when
    ///     an actor service exists.
    /// </summary>
    /// <param name="actors">The list the tab loaded (every NPC and creature of its record source).</param>
    /// <param name="service">The tab's actor service, or null when the list was built without meshes.</param>
    private void PublishAssetActors(IReadOnlyList<NpcListItem> actors, NpcBrowserService? service)
    {
        _ = RetireAssetActorSource();
        if (AssetActorPluginPath is not { } plugin)
        {
            return;
        }

        var gallery = _actorGallery;
        var raceNames = new ActorRaceNames(() => _session.EffectiveRecords);
        _assetActorSource = new AssetActorSource(plugin, actors, raceNames.Resolve, gallery?.TileRoute,
            service is null ? null : actor => PrepareAssetActorScene(service, gallery, actor),
            gallery is null ? null : gallery.RequestThumbnailScale);
        _assetActorGallery = gallery;
        if (gallery is not null)
        {
            gallery.TileRouteChanged += OnAssetActorTileRouteChanged;
        }
        AssetActorSourceChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Changes only artwork authority on the already published actor source.</summary>
    private void OnAssetActorTileRouteChanged(object? sender, EventArgs args)
    {
        if (ReferenceEquals(sender, _assetActorGallery))
        {
            _assetActorSource?.UpdateTiles(_assetActorGallery?.TileRoute);
        }
    }

    /// <summary>Withdraws the source from the Assets pane; called before the actor service is released.</summary>
    /// <returns>The source's retirement (scene builds in flight), or a completed task when none was lent.</returns>
    private Task RetireAssetActorSource()
    {
        var source = _assetActorSource;
        if (source is null)
        {
            return Task.CompletedTask;
        }

        _assetActorSource = null;
        if (_assetActorGallery is { } gallery)
        {
            gallery.TileRouteChanged -= OnAssetActorTileRouteChanged;
            _assetActorGallery = null;
        }
        var retirement = source.RetireAsync();
        AssetActorSourceChanged?.Invoke(this, EventArgs.Empty);
        return retirement;
    }

    /// <summary>
    ///     The Actors tab's viewer route for one actor of the Assets pane: read on the UI thread, the tab's display options
    ///     as they stand (Armor on by default) without a generated inventory, which belongs to the actor the tab inspects
    ///     and never to another; composed on a worker behind a tile hold, as the tab's own 3D load is.
    /// </summary>
    /// <param name="service">The tab's actor service.</param>
    /// <param name="gallery">The tab's thumbnail view, whose scheduler the composition holds; null when none exists.</param>
    /// <param name="actor">The actor to compose.</param>
    /// <returns>The work that composes the scene.</returns>
    private Func<CancellationToken, BethesdaViewerScene?> PrepareAssetActorScene(NpcBrowserService service,
        ActorThumbnailGalleryController? gallery, NpcListItem actor)
    {
        var options = BuildNpcRenderOptions() with { Generation = null };
        return token =>
        {
            using (gallery?.HoldForForeground())
            {
                return NpcBrowserWorkflowService.BuildViewerScene(service, actor, options, token);
            }
        };
    }
}
