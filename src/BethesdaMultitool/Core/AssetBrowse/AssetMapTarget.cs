using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the Assets pane's Open in Map Viewer command opens for one file (assets preview rework D1), decided without a
///     read: by name, by the world catalog once one is known and, outside an installed game, by what the classic 2D map
///     pane's last load of the file found. So clicking down a folder of levels never stalls.
/// </summary>
/// <remarks>
///     <para>
///         A node has a target only while Explore routes Maps to the Assets pane (a classic or asset-only source), never for
///         a folder or an actor. When the source has a world adapter, the target is the catalog entry the adapter maps the
///         file to (<see cref="ClassicWorldSource.EntryForAsset" />, with the leaf's layer source): once a catalog is
///         known, only an entry it lists (offering no view when the entry offers none, with the adapter's reason); before
///         that, an exact adapter's entry provisionally (<see cref="ClassicWorldSource.AssetEntriesAreExact" />), and no
///         entry for an adapter that names files its catalog may not list (Oblivion PSP's pack entries).
///     </para>
///     <para>
///         Without a world adapter (a source opened outside an installed game has no profile, so no adapter), a file the
///         classic 2D map pane draws by its name is a <see cref="AssetMapTargetKind.Classic2D" /> target: provisional
///         until the pane's load of the file finishes, final once that load opened it, and none once it could not, so the
///         file keeps its own preview (<see cref="AssetLevel2DOpenStates" />; the owner's rule of 2026-10-27).
///     </para>
///     <para>
///         Plugins never have one: they have no world adapter, and Data &gt; Maps shows their worldspaces.
///     </para>
/// </remarks>
/// <param name="Kind">What the command opens.</param>
/// <param name="EntryId">The world catalog entry, or null for a <see cref="AssetMapTargetKind.Classic2D" /> target.</param>
/// <param name="OffersView">Whether the command opens a view; false for a listed entry that offers none.</param>
/// <param name="UnavailableReason">Why a listed entry offers no view, as its adapter states it; null otherwise or unstated.</param>
/// <param name="Provisional">
///     True while the target rests on a prediction: a world entry while no catalog is known (the adapter's mapping alone),
///     a <see cref="AssetMapTargetKind.Classic2D" /> target until the classic 2D pane's load of the file finishes.
/// </param>
internal sealed record AssetMapTarget(
    AssetMapTargetKind Kind,
    string? EntryId,
    bool OffersView,
    string? UnavailableReason,
    bool Provisional)
{
    /// <summary>Resolves a node's target by the rule in the type's remarks; reads no byte.</summary>
    /// <param name="node">The node.</param>
    /// <param name="mapsRouteOwned">Whether Explore routes Maps to the Assets pane for this source.</param>
    /// <param name="world">The attached source's world, or null when its game has no world adapter.</param>
    /// <param name="catalog">The world's loaded catalog, or null when none is known yet.</param>
    /// <param name="classic2D">
    ///     What the classic 2D map pane says about a file (<see cref="AssetLevel2DOpenStates.StateOf" />), asked only
    ///     without a world adapter.
    /// </param>
    /// <returns>The target, or null for none.</returns>
    /// <exception cref="ArgumentNullException">The node or the 2D state is null.</exception>
    internal static AssetMapTarget? Resolve(AssetNode node, bool mapsRouteOwned, ClassicWorldSource? world,
        WorldCatalog? catalog, Func<AssetNode, AssetLevel2DOpenState> classic2D)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(classic2D);
        if (!mapsRouteOwned || node.Kind is AssetNodeKind.Folder or AssetNodeKind.Actor)
        {
            return null;
        }

        if (world is null)
        {
            return classic2D(node) switch
            {
                AssetLevel2DOpenState.Unknown => new AssetMapTarget(AssetMapTargetKind.Classic2D, null, true, null, true),
                AssetLevel2DOpenState.Opens => new AssetMapTarget(AssetMapTargetKind.Classic2D, null, true, null, false),
                _ => null
            };
        }

        if (world.EntryForAsset(node.VirtualPath, node.Source) is not { } entryId)
        {
            return null;
        }

        // A catalog another source generation published says nothing about this one.
        var known = catalog?.SourceGeneration == world.CurrentGeneration ? catalog : null;
        if (known is null)
        {
            return world.AssetEntriesAreExact
                ? new AssetMapTarget(AssetMapTargetKind.WorldEntry, entryId, true, null, true)
                : null;
        }

        if (!known.TryGetEntry(entryId, out var entry))
        {
            return null;
        }

        var offersView = entry.Capabilities != WorldCapabilities.None;
        return new AssetMapTarget(AssetMapTargetKind.WorldEntry, entryId, offersView,
            offersView ? null : entry.UnavailableReason, false);
    }
}
