namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the classic 2D Maps pane says about a file of a source with no world adapter (a source opened outside an
///     installed game), as <see cref="AssetLevel2DOpenStates" /> keeps it. The Assets pane shows the Map Viewer card for a
///     file the pane shows and keeps the file's own preview for one it cannot show (the owner's rule of 2026-10-27).
/// </summary>
internal enum AssetLevel2DOpenState
{
    /// <summary>
    ///     Not a file the pane draws by its name (<see cref="AssetLevel2DSource.CanOpen" />), or a folder or an actor.
    /// </summary>
    NotAMap,

    /// <summary>A file the pane draws by its name whose load has not finished: its card is provisional.</summary>
    Unknown,

    /// <summary>The pane's last finished load opened the file and drew its first layer: the Map Viewer shows it.</summary>
    Opens,

    /// <summary>
    ///     The pane's last finished load could not open the file, found no layer to draw, or failed drawing the first one:
    ///     the Map Viewer cannot show it, so the file keeps its own preview.
    /// </summary>
    Refused
}
