namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     One draw of a terrain LOD patch (FO76-TERRLOD T6, revision 2 S1): a maximal run of in-BTD cells that are consecutive
///     in the cell-major index buffer (<see cref="TerrainLodIndexBuffers" />) and share one fold class, built by
///     <see cref="TerrainLodRingPlan.BuildRuns" />. BMT's own drawing choice, not a claim about the game.
/// </summary>
/// <param name="Start">The first index of the run in the level's cell-major index buffer.</param>
/// <param name="Count">The number of indices the run draws (a whole number of cells).</param>
/// <param name="Folded">
///     True when the run's cells are folded (T5): admitted, with a full-resolution mesh the near renderer holds. The
///     renderer binds the folded per-mode block (the fold rectangle and floor); false binds the unfolded block (an empty
///     rectangle), so the cells draw their own heights.
/// </param>
/// <param name="SouthwestNortheast">
///     True only for a folded fold-rectangle corner cell (the SW or the NE one, revision 2a, R2-M1): the run is drawn from
///     the level's south-west to north-east buffer (<see cref="TerrainLodIndexBuffers.BuildCellMajor" /> with
///     <c>southwestNortheast</c> true), so every triangle of the cell keeps a vertex strictly inside the fold rectangle.
///     Every other run is drawn from the south-east to north-west buffer.
/// </param>
internal readonly record struct TerrainLodRun(int Start, int Count, bool Folded, bool SouthwestNortheast);
