using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Asks Explore to show the Map Viewer for one current file of the Assets pane (Open in Map Viewer).</summary>
/// <remarks>
///     The workspace rechecks the exact snapshot before it navigates. The request owns no lease, reads nothing, and
///     carries the target it was made for; the Map Viewer was already told which entry or file to open.
/// </remarks>
internal sealed record AssetMapViewRequest
{
    private AssetMapViewRequest(BrowserSnapshot snapshot, AssetNode node, AssetMapTarget target)
    {
        Snapshot = snapshot;
        Node = node;
        Target = target;
    }

    /// <summary>The exact opening which supplied the file.</summary>
    internal BrowserSnapshot Snapshot { get; }

    /// <summary>The original immutable tree node, not a recreated same-path selection.</summary>
    internal AssetNode Node { get; }

    /// <summary>What the Map Viewer opens for the file.</summary>
    internal AssetMapTarget Target { get; }

    /// <summary>A request for a current file whose target opens a view; null for anything else.</summary>
    /// <param name="selection">The existing fixed-tree selection owner.</param>
    /// <param name="snapshot">The snapshot currently published by the browser.</param>
    /// <param name="node">The original file node.</param>
    /// <param name="target">The node's target, or null.</param>
    /// <returns>The request, or null for no target, a target that offers no view, or a retired or foreign node.</returns>
    /// <exception cref="ArgumentNullException">The selection, snapshot or node is null.</exception>
    internal static AssetMapViewRequest? TryCreate(AssetTreeSelection selection, BrowserSnapshot snapshot, AssetNode node,
        AssetMapTarget? target)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        return target is { OffersView: true } && node.Kind != AssetNodeKind.Folder &&
               selection.ContainsCurrentNode(snapshot, node)
            ? new AssetMapViewRequest(snapshot, node, target)
            : null;
    }
}
