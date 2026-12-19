using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The cells a 2D or 3D map export covers (owner reports of December 18 and 19, 2026): by default only the rectangle
///     of the cells whose ground comes from a LAND record's heights, and with "Include cells with no heightmap" every
///     gridded cell of the worldspace. A gridded cell with no such heights draws the engine's flat default grid
///     (<see cref="LandHeightmapOrigin" />'s EngineDefault origins) or nothing; final New Vegas has hundreds of them north
///     of the Mojave (one holds water), and they set the export's rectangle and so shrink the picture at a given scale.
///     Trimming never leaves a worldspace without an export: where no cell has landscape, every gridded cell stays.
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

    /// <summary>
    ///     The gridded cells inside the rectangle an export covers, a cell without landscape inside it included: the 3D
    ///     export takes its world bounds, its placed objects' height range and the cells its tiles test from them.
    /// </summary>
    /// <param name="cells">The worldspace's cells; cells without a grid position are left out.</param>
    /// <param name="trimWithoutLandscape">Whether the rectangle spans only the cells with landscape.</param>
    /// <returns>The covered cells; every gridded cell when no rectangle can be made of them.</returns>
    internal static List<CellRecord> Covered(IEnumerable<CellRecord> cells, bool trimWithoutLandscape)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var gridded = cells.Where(static cell => cell.GridX.HasValue && cell.GridY.HasValue).ToList();
        if (!trimWithoutLandscape || !TryGetGridBounds(gridded, trimWithoutLandscape: true, out var bounds, out _))
        {
            return gridded;
        }

        return gridded.Where(cell => cell.GridX >= bounds.MinGridX && cell.GridX <= bounds.MaxGridX &&
                                     cell.GridY >= bounds.MinGridY && cell.GridY <= bounds.MaxGridY).ToList();
    }
}
