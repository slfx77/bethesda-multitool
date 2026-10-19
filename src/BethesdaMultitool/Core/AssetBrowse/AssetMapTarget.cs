using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the Assets pane's Open in Map Viewer command opens for one file (assets preview rework D1), decided by name
///     alone: no byte is read, so clicking down a folder of levels never stalls.
/// </summary>
/// <remarks>
///     <para>
///         A node has a target only while Explore routes Maps to the Assets pane (a classic or asset-only source), never for
///         a folder or an actor. When the source has a world adapter, the target is the catalog entry the adapter maps the
///         file to (<see cref="ClassicWorldSource.EntryForAsset" />, with the leaf's layer source): once a catalog is
///         known, only an entry it lists (offering no view when the entry offers none, with the adapter's reason); before
///         that, an exact adapter's entry provisionally (<see cref="ClassicWorldSource.AssetEntriesAreExact" />), and no
///         entry for an adapter that names files its catalog may not list (Oblivion PSP's pack entries). Without a world
///         adapter, a file the classic 2D map pane draws is a <see cref="AssetMapTargetKind.Classic2D" /> target.
///     </para>
///     <para>
///         Plugins never have one: they have no world adapter, and Data &gt; Maps shows their worldspaces.
///     </para>
/// </remarks>
/// <param name="Kind">What the command opens.</param>
/// <param name="EntryId">The world catalog entry, or null for a <see cref="AssetMapTargetKind.Classic2D" /> target.</param>
/// <param name="OffersView">Whether the command opens a view; false for a listed entry that offers none.</param>
/// <param name="UnavailableReason">Why a listed entry offers no view, as its adapter states it; null otherwise or unstated.</param>
/// <param name="Provisional">True while no catalog is known and the target rests on the adapter's mapping alone.</param>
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
    /// <param name="classic2DOpens">Whether the classic 2D map pane draws a file (used without a world adapter).</param>
    /// <returns>The target, or null for none.</returns>
    /// <exception cref="ArgumentNullException">The node or the 2D predicate is null.</exception>
    internal static AssetMapTarget? Resolve(AssetNode node, bool mapsRouteOwned, ClassicWorldSource? world,
        WorldCatalog? catalog, Func<AssetNode, bool> classic2DOpens)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(classic2DOpens);
        if (!mapsRouteOwned || node.Kind is AssetNodeKind.Folder or AssetNodeKind.Actor)
        {
            return null;
        }

        if (world is null)
        {
            return classic2DOpens(node)
                ? new AssetMapTarget(AssetMapTargetKind.Classic2D, null, true, null, false)
                : null;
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
