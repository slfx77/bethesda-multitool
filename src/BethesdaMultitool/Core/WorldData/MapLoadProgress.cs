namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     What the 2D map's status line says while the map loads and once it has (design-claude, on the owner's ruling
///     of December 19): the ground cells in view that are drawn, of those to draw, and the placed objects the
///     Rendered models overlay drew, of those its cull kept. Built from counters the map already keeps, a few times a
///     second on the UI thread; nothing on the loading side waits for it or builds text.
/// </summary>
/// <param name="CellsLoaded">Ground cells in view that are drawn, or that the stream found nothing to draw for.</param>
/// <param name="CellsInView">Ground cells in view; 0 when the layer draws no cells one by one.</param>
/// <param name="ModelsShown">The Rendered models overlay is on and can draw.</param>
/// <param name="ModelsCounted">The overlay has shown a pass for this view, so the model counts are its.</param>
/// <param name="ModelsDrawn">Placed objects the last pass shown drew.</param>
/// <param name="ModelsToShow">Placed objects the last pass shown kept after its cull.</param>
/// <param name="ModelsSettled">The overlay has nothing left to stream and no pass running or asked for.</param>
internal readonly record struct MapLoadProgress(
    int CellsLoaded,
    int CellsInView,
    bool ModelsShown,
    bool ModelsCounted,
    int ModelsDrawn,
    int ModelsToShow,
    bool ModelsSettled)
{
    private bool CountsCells => CellsInView > 0;

    private bool CellsDone => !CountsCells || CellsLoaded >= CellsInView;

    /// <summary>Every counted part is in: each ground cell in view is done, and the overlay has settled.</summary>
    public bool IsLoaded => CellsDone && (!ModelsShown || (ModelsCounted && ModelsSettled));

    /// <summary>
    ///     The status line as a resource key and its arguments, or null when nothing is counted. A model the game's
    ///     files do not hold is never drawn, so a settled overlay can stay short of its total: the final line states
    ///     what was drawn.
    /// </summary>
    /// <returns>The key and arguments for the status line, or null.</returns>
    public (string Key, object[] Arguments)? ToStatus()
    {
        if (IsLoaded)
        {
            return (CountsCells, ModelsShown) switch
            {
                (true, true) => ("Status_MapLoadedCellsModels", new object[] { CellsInView, ModelsDrawn }),
                (true, false) => ("Status_MapLoadedCells", new object[] { CellsInView }),
                (false, true) => ("Status_MapLoadedModels", new object[] { ModelsDrawn }),
                _ => null
            };
        }

        var cellsLoaded = Math.Clamp(CellsLoaded, 0, CellsInView);
        var countsModels = ModelsShown && ModelsCounted;
        return (CountsCells, countsModels) switch
        {
            (true, true) => ("Status_MapLoadingCellsModels",
                new object[] { cellsLoaded, CellsInView, ModelsDrawn, ModelsToShow }),
            (true, false) => ("Status_MapLoadingCells", new object[] { cellsLoaded, CellsInView }),
            (false, true) => ("Status_MapLoadingModels", new object[] { ModelsDrawn, ModelsToShow }),
            _ => ("Status_MapLoading", Array.Empty<object>())
        };
    }
}
