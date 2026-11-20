namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>What Explore > Assets' Up one level does from the level shown.</summary>
internal enum ExploreUpAction
{
    /// <summary>
    ///     Nothing is above: the root of what the person opened. The app never opens a folder above it (a parent
    ///     lists everything under it, a drive or a Downloads folder; above a game's folder the resolver places the
    ///     same Data folder again).
    /// </summary>
    None,

    /// <summary>Select the parent folder in the tree, as a click on it would.</summary>
    SelectParent,

    /// <summary>
    ///     Leave the container for the folder whose tree listed it, the container selected (the trail's newest step,
    ///     <see cref="ExploreArchiveTrail.Current" />).
    /// </summary>
    LeaveContainer
}

/// <summary>What Up one level offers, decided by <see cref="ExploreLevels.Offer" />.</summary>
/// <param name="Up">What it does.</param>
/// <param name="UpNode">For <see cref="ExploreUpAction.SelectParent" />, the folder it selects; else null.</param>
/// <param name="UpName">The name of the place it goes to, or null when it does nothing.</param>
internal sealed record ExploreLevelOffer(ExploreUpAction Up, AssetNode? UpNode, string? UpName)
{
    /// <summary>Whether Up one level can act.</summary>
    internal bool UpEnabled => Up != ExploreUpAction.None;
}

/// <summary>
///     The levels of Explore > Assets: the level shown (the folder the gallery shows, or a plugin whose actors it
///     shows) and where Up one level goes from it. Plain values only, so the window's button follows what is tested
///     here.
/// </summary>
internal static class ExploreLevels
{
    /// <summary>
    ///     The level for a tree selection, used only while the gallery shows no folder yet: a folder is its own level,
    ///     any other node's level is its parent (the gallery's own rule for a leaf), nothing selected is the root.
    /// </summary>
    /// <param name="root">The tree's root.</param>
    /// <param name="selected">The selected node, or null.</param>
    /// <returns>The level.</returns>
    internal static AssetNode Level(AssetNode root, AssetNode? selected)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (selected is null)
        {
            return root;
        }

        return selected.Kind == AssetNodeKind.Folder ? selected : selected.Parent ?? root;
    }

    /// <summary>
    ///     What Up one level offers. With no tree shown (the presentation is not ready or failed) it leaves the
    ///     container when there is a folder to go back to, and is hidden otherwise (null). With a tree: the level's
    ///     parent folder; at the tree's root, the folder the container was opened from (<paramref name="holding" />);
    ///     else nothing.
    /// </summary>
    /// <param name="root">The current tree's root, or null when no tree is shown.</param>
    /// <param name="level">The level shown (the gallery's folder), or null for the root.</param>
    /// <param name="holding">The way back out of the current container, or null outside one.</param>
    /// <returns>The offer, or null to hide the button.</returns>
    internal static ExploreLevelOffer? Offer(AssetNode? root, AssetNode? level, ExploreArchiveTrail.Step? holding)
    {
        if (root is null)
        {
            return holding is null ? null : Leave(holding);
        }

        if ((level ?? root).Parent is { } parent)
        {
            return new ExploreLevelOffer(ExploreUpAction.SelectParent, parent, parent.Name);
        }

        return holding is null ? new ExploreLevelOffer(ExploreUpAction.None, null, null) : Leave(holding);
    }

    /// <summary>The offer to leave the container for the folder that holds it.</summary>
    /// <param name="holding">The way back.</param>
    /// <returns>The offer.</returns>
    private static ExploreLevelOffer Leave(ExploreArchiveTrail.Step holding) =>
        new(ExploreUpAction.LeaveContainer, null, holding.BackName);
}
