using System.Globalization;
using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     Whether the terrain ring can be planned for a world at all (FO76-TERRLOD T2, T9): every level of the world's
///     <c>.lod</c> grid must map to a BTD level under <see cref="TerrainLodPatchKey.BtdLevelForNode" /> (the map H2,
///     Inferred, owner call 8.4, O-1: L4 to L32; L64 to L512 are valid grid levels a BTD cannot draw), and the terrain
///     file must be a Fallout 76 one, not Starfield-style. Without this check a grid with such a level makes
///     <see cref="TerrainLodRingPlan.Build" /> throw for the first selected node of that level. Every retail Fallout 76
///     grid has levels 4 to 32 and passes. The distant terrain renderer refuses a world with it; the command line
///     (<c>world lod --terrain</c>) keeps its own copy of the same two checks, written by package A.
/// </summary>
internal static class TerrainLodWorldSupport
{
    /// <summary>The reason the ring cannot be planned for this grid and terrain file, or null when it can.</summary>
    /// <param name="settings">The world's <c>.lod</c> grid.</param>
    /// <param name="starfieldTerrainFile">True when the BTD is Starfield-style (<c>BtdFile.IsStarfield</c>).</param>
    /// <returns>The refusal, or null.</returns>
    public static string? Refusal(ObjectLodSettings settings, bool starfieldTerrainFile)
    {
        if (!ObjectLodSettings.IsNodeLevel(settings.MinLevel) || !ObjectLodSettings.IsNodeLevel(settings.MaxLevel) ||
            settings.MinLevel > settings.MaxLevel)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the .lod grid's levels {settings.MinLevel} to {settings.MaxLevel} are not node levels from {ObjectLodSettings.SmallestLevel} to {ObjectLodSettings.LargestLevel}");
        }

        for (var level = settings.MinLevel; level <= settings.MaxLevel; level *= 2)
        {
            try
            {
                _ = TerrainLodPatchKey.BtdLevelForNode(level);
            }
            catch (ArgumentOutOfRangeException)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"the .lod grid's levels {settings.MinLevel} to {settings.MaxLevel} include L{level}, which the block-size map T2 (BTD level log2(L) - 1, Inferred) cannot draw: a BTD stores levels 0 to {TerrainLodPatchKey.CoarsestBtdLevel}");
            }
        }

        return starfieldTerrainFile
            ? "the terrain file is Starfield-style; the terrain ring is planned for Fallout 76 terrain files only (T9)"
            : null;
    }
}
