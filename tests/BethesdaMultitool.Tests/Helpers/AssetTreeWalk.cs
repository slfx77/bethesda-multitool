using BethesdaMultitool.Core.AssetBrowse;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Walks an Assets tree for the tests that check every file it shows (the classic world asset mapping, design 11.2):
///     the tree builder gives only folders children, so every other node is a file leaf.
/// </summary>
internal static class AssetTreeWalk
{
    /// <summary>Every leaf under a node, depth first.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The leaves.</returns>
    internal static IEnumerable<AssetNode> Leaves(AssetNode node)
    {
        foreach (var child in node.Children)
        {
            if (child.Kind == AssetNodeKind.Folder)
            {
                foreach (var leaf in Leaves(child))
                {
                    yield return leaf;
                }
            }
            else
            {
                yield return child;
            }
        }
    }
}
