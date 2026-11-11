namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>What the Assets pane's Open in Map Viewer command opens for a file (<see cref="AssetMapTarget" />).</summary>
internal enum AssetMapTargetKind
{
    /// <summary>An entry of the attached source's world catalog, shown in Explore &gt; Maps by the world viewer.</summary>
    WorldEntry,

    /// <summary>
    ///     A file the classic 2D map pane opens, for a source with no world adapter (one opened outside an installed game):
    ///     provisional until the pane's load of the file finishes; a file that load could not open has no target.
    /// </summary>
    Classic2D
}
