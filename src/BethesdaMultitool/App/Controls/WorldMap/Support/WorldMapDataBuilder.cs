using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     Pure data-building helpers for cell grid lookups and cell browser list items.
///     Extracted from WorldMapControl to keep computation separate from UI.
/// </summary>
internal static class WorldMapDataBuilder
{
    /// <summary>
    ///     Builds a lookup dictionary from grid coordinates to cell records.
    /// </summary>
    internal static Dictionary<(int x, int y), CellRecord> BuildCellGridLookup(List<CellRecord> cells)
    {
        var lookup = new Dictionary<(int x, int y), CellRecord>();
        foreach (var cell in cells)
        {
            if (!cell.GridX.HasValue || !cell.GridY.HasValue)
            {
                continue;
            }

            var key = (cell.GridX.Value, cell.GridY.Value);
            if (!lookup.TryGetValue(key, out var existing) || PreferGridLookupCell(cell, existing))
            {
                lookup[key] = cell;
            }
        }

        return lookup;
    }

    private static bool PreferGridLookupCell(CellRecord candidate, CellRecord existing)
    {
        if (candidate.PlacedObjects.Count != existing.PlacedObjects.Count)
        {
            return candidate.PlacedObjects.Count > existing.PlacedObjects.Count;
        }

        if (candidate.IsVirtual != existing.IsVirtual)
        {
            return !candidate.IsVirtual;
        }

        if (candidate.IsUnresolvedBucket != existing.IsUnresolvedBucket)
        {
            return !candidate.IsUnresolvedBucket;
        }

        var candidateTerrain = TerrainRank(candidate);
        var existingTerrain = TerrainRank(existing);
        if (candidateTerrain != existingTerrain)
        {
            return candidateTerrain > existingTerrain;
        }

        return candidate.FormId < existing.FormId;
    }

    // One structural terrain predicate for the map layer — the grid-lookup tiebreak and the
    // occupied-cell framing must agree on what "this cell has data" means. Authored terrain outranks
    // the engine's flat default plane, which outranks none.
    private static int TerrainRank(CellRecord cell)
    {
        if (WorldMapViewportMath.HasAuthoredTerrain(cell))
        {
            return 2;
        }

        return WorldMapViewportMath.HasTerrainData(cell) ? 1 : 0;
    }
}
