using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Worlds;

namespace BethesdaMultitool;

/// <summary>
///     The Assets pane's one Open in Map Viewer command (assets preview rework D3), behind the map card's button, the
///     status row's compact button (an Arena level outside an installed game, which keeps its 3D preview), Ctrl+Shift+M
///     and the gallery's item menu: it resolves a file's target (<see cref="AssetMapTarget" />), tells the Map Viewer what
///     to open, and asks Explore to show it.
/// </summary>
/// <remarks>
///     <para>
///         A world catalog entry is recorded as an explicit request on the Maps world viewer (3D first, its map when the
///         scene cannot show, <see cref="ClassicWorldMapPane.OpenEntry" />); a file of a source without a world adapter is
///         loaded into the classic 2D map pane as a selection would. Either way the pane then raises its map view request,
///         and Explore switches to Maps. The command reads no byte and has no busy state.
///     </para>
///     <para>
///         Resolving a file that maps to an entry while no catalog is known starts the source's one background catalog
///         load (<see cref="ClassicWorldMapPane.EnsureCatalog" />), whose arrival re-resolves the previewed file.
///     </para>
///     <para>
///         Without a world adapter (a source opened outside an installed game) the command keeps what the classic 2D map
///         pane's last finished load of each file found (<see cref="AssetLevel2DOpenStates" />, recorded by the pane): such
///         a file is a card until that load says the pane cannot show it, and from then on keeps its own preview. A
///         collaborator of the pane, not one of its partial parts; use on the UI thread.
///     </para>
/// </remarks>
internal sealed class AssetMapCommand
{
    private readonly AssetLevel2DOpenStates _level2D = new();
    private readonly Action<AssetMapViewRequest> _mapViewRequested;
    private readonly Func<AssetTreeSelection?> _selection;
    private readonly Action<AssetNode> _showLevel2D;
    private readonly Func<BrowserSnapshot?> _snapshot;
    private readonly ClassicWorldMapPane _worldMaps;

    /// <summary>Connects the command to the pane's Maps viewer and source owners; resolves nothing yet.</summary>
    /// <param name="worldMaps">The Maps world viewer, which knows the attached source's world and catalog.</param>
    /// <param name="selection">The pane's current-source selection owner, or null while none is attached.</param>
    /// <param name="snapshot">The pane's current source opening, or null while none is attached.</param>
    /// <param name="showLevel2D">Loads a file into the classic 2D map pane, as a selection does.</param>
    /// <param name="mapViewRequested">Raises the pane's request that Explore show the Map Viewer.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetMapCommand(ClassicWorldMapPane worldMaps, Func<AssetTreeSelection?> selection,
        Func<BrowserSnapshot?> snapshot, Action<AssetNode> showLevel2D, Action<AssetMapViewRequest> mapViewRequested)
    {
        ArgumentNullException.ThrowIfNull(worldMaps);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(showLevel2D);
        ArgumentNullException.ThrowIfNull(mapViewRequested);
        _worldMaps = worldMaps;
        _selection = selection;
        _snapshot = snapshot;
        _showLevel2D = showLevel2D;
        _mapViewRequested = mapViewRequested;
    }

    /// <summary>Whether Explore routes Maps to the Assets pane (a classic or asset-only source); nothing has a target otherwise.</summary>
    internal bool MapsRouteOwned { get; private set; }

    /// <summary>Records whether Explore routes Maps to the Assets pane.</summary>
    /// <param name="owned">The value of <c>ExploreViewPolicy.UsesClassicMaps</c> for the current source.</param>
    /// <returns>Whether the value changed, so the previewed file's target must be resolved again.</returns>
    internal bool SetMapsRouteOwned(bool owned)
    {
        if (MapsRouteOwned == owned)
        {
            return false;
        }

        MapsRouteOwned = owned;
        return true;
    }

    /// <summary>
    ///     A file's target now; a file that maps to an entry while no catalog is known starts the source's background
    ///     catalog load once.
    /// </summary>
    /// <param name="node">The file.</param>
    /// <returns>The target, or null for none.</returns>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal AssetMapTarget? Resolve(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var world = _worldMaps.Source;
        var catalog = _worldMaps.Catalog;
        if (MapsRouteOwned && world is not null && catalog is null && node.Kind != AssetNodeKind.Folder &&
            world.EntryForAsset(node.VirtualPath, node.Source) is not null)
        {
            _worldMaps.EnsureCatalog();
        }

        return AssetMapTarget.Resolve(node, MapsRouteOwned, world, catalog, _level2D.StateOf);
    }

    /// <summary>
    ///     Records a finished load of the classic 2D map pane (a selection's, or this command's own), which decides the
    ///     target of a file of a source without a world adapter; resolve the previewed file again afterwards.
    /// </summary>
    /// <param name="node">The loaded file.</param>
    /// <param name="opened">Whether the pane shows it.</param>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal void RecordLevel2D(AssetNode node, bool opened)
    {
        _level2D.Record(node, opened);
    }

    /// <summary>Forgets every recorded 2D load, when the source closes.</summary>
    internal void ClearLevel2D()
    {
        _level2D.Clear();
    }

    /// <summary>
    ///     Opens a current file's map: resolves its target again, tells the Map Viewer what to open, then raises the map
    ///     view request. Nothing happens for a file without a target, a target that offers no view, or a retired source.
    /// </summary>
    /// <param name="node">The file (the previewed one, or a gallery tile's, which is neither selected nor previewed).</param>
    /// <returns>Whether the command acted.</returns>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal bool Invoke(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (_selection() is not { } selection || _snapshot() is not { } snapshot ||
            AssetMapViewRequest.TryCreate(selection, snapshot, node, Resolve(node)) is not { } request)
        {
            return false;
        }

        if (request.Target.Kind == AssetMapTargetKind.WorldEntry)
        {
            if (request.Target.EntryId is not { } entryId || !_worldMaps.OpenEntry(entryId, WorldViewerMode.Scene3D))
            {
                return false;
            }
        }
        else
        {
            _showLevel2D(node);
        }

        _mapViewRequested(request);
        return true;
    }
}
