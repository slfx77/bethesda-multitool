using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The cells a 2D map export covers (owner report of December 18, 2026): every gridded cell of the worldspace, or
///     with "Trim cells without landscape" only the cells whose ground comes from a LAND record's heights. A gridded cell
///     with no such heights draws the engine's flat default grid (<see cref="LandHeightmapOrigin" />'s EngineDefault
///     origins) or nothing; final New Vegas has hundreds of them north of the Mojave, and they set the export's
///     rectangle and so lower the largest long edge it allows. Trimming never leaves a worldspace without an export:
///     where no cell has landscape, every gridded cell stays.
/// </summary>
internal static class WorldMapExportCells
{
    /// <summary>Whether the cell's ground comes from a LAND record's heights (its own or, by the worldspace's rule, another's).</summary>
    /// <param name="cell">The cell.</param>
    /// <returns>True when its heightmap's origin is a record.</returns>
    internal static bool HasLandscape(CellRecord cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return cell.Heightmap is { Origin: LandHeightmapOrigin.Record };
    }

    /// <summary>The inclusive cell rectangle an export covers.</summary>
    /// <param name="cells">The worldspace's cells; cells without a grid position are ignored.</param>
    /// <param name="trimWithoutLandscape">Whether cells without landscape are left out of the rectangle.</param>
    /// <param name="bounds">The rectangle when the method returns true.</param>
    /// <param name="error">Why the rectangle cannot be exported; empty when it can, or when no cell has a grid position.</param>
    /// <returns>Whether there is a rectangle to export.</returns>
    internal static bool TryGetGridBounds(
        IEnumerable<CellRecord> cells,
        bool trimWithoutLandscape,
        out WorldMapExportGridBounds bounds,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var gridded = cells.Where(static cell => cell.GridX.HasValue && cell.GridY.HasValue).ToList();
        var chosen = trimWithoutLandscape ? gridded.Where(HasLandscape).ToList() : gridded;
        if (chosen.Count == 0)
        {
            chosen = gridded;
        }

        if (chosen.Count == 0)
        {
            bounds = default;
            error = string.Empty;
            return false;
        }

        return WorldMapExportPlan.TryCreateGridBounds(
            chosen.Min(static cell => cell.GridX!.Value), chosen.Max(static cell => cell.GridX!.Value),
            chosen.Min(static cell => cell.GridY!.Value), chosen.Max(static cell => cell.GridY!.Value),
            out bounds, out error);
    }
}
