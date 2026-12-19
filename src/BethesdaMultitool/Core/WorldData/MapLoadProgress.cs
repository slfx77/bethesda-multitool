namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Loading and completion messages for both map views. The UI samples the current demand for ground cells
///     and placed models from existing counters. The workers neither wait for publication nor build display text.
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
    // In 3D both terrain and reference work can outlive the last numeric count (e.g. texture uploads).
    // The 2D view has its own completion checks and has no scene monitor.
    private bool? SceneSettled { get; init; }

    /// <summary>Summarizes one live frame. Pass null for hidden layers, and for near terrain on clipmap frames.</summary>
    /// <param name="terrain">The near-ground renderer's current demand, including terminal cells.</param>
    /// <param name="references">The published reference pass, or null when models are off.</param>
    /// <param name="settled">Whether the scene monitor has observed consecutive stable samples.</param>
    internal static MapLoadProgress FromLiveFrame(WorldRenderStats? terrain, WorldRenderStats? references, bool settled)
    {
        // The HUD's loaded worldspace and the clipmap's patch counts are not the cell demand for this view.
        var cells = terrain is { TerrainDemandIncomplete: false } ? terrain.VisibleCandidates : 0;
        var loaded = Math.Clamp(cells - (terrain?.TerrainCellsPending ?? 0), 0, cells);
        var total = references is null ? 0 : Math.Max(0, references.ReferenceCandidates - references.ReferenceCulled);
        var drawn = references?.ReferenceDrawn ?? 0;
        var counted = references is { ReferencePassAbandoned: false } && drawn <= total && (total > 0 || settled);
        return new MapLoadProgress(loaded, cells, references is not null, counted,
            counted ? drawn : 0, counted ? total : 0, settled)
        {
            SceneSettled = settled && terrain is not { TerrainDemandIncomplete: true }
        };
    }

    private bool CountsCells => CellsInView > 0;

    private bool CellsDone => !CountsCells || CellsLoaded >= CellsInView;

    /// <summary>Every counted part is in: each ground cell in view is done, and the overlay has settled.</summary>
    public bool IsLoaded => SceneSettled is not false && CellsDone && (!ModelsShown || (ModelsCounted && ModelsSettled));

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
                _ when SceneSettled == true => ("Status_MapLoaded", Array.Empty<object>()),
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
