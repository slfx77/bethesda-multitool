namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     Whether the Fallout 76 ground's five grids (the clipmap) can be drawn from a world's terrain file at all
///     (FO76-TERRLOD T9): the file must be a Fallout 76 one, not Starfield-style. The clipmap renderer refuses such a
///     world at load and logs this reason, and the near ground then draws in every frame. The <c>.lod</c> grid's own
///     limits are not checked here: the clipmap reads only the grid's origin and fifth field, and
///     <c>TerrainClipmapLayout</c> refuses a fifth field it cannot use itself. The command line
///     (<c>world lod --terrain</c>) keeps its own Starfield line.
/// </summary>
internal static class TerrainLodWorldSupport
{
    /// <summary>The reason the grids cannot be drawn from this terrain file, or null when they can.</summary>
    /// <param name="starfieldTerrainFile">True when the BTD is Starfield-style (<c>BtdFile.IsStarfield</c>).</param>
    /// <returns>The refusal, or null.</returns>
    public static string? Refusal(bool starfieldTerrainFile)
    {
        return starfieldTerrainFile
            ? "the terrain file is Starfield-style; the five grids are drawn from Fallout 76 terrain files only (T9)"
            : null;
    }
}
