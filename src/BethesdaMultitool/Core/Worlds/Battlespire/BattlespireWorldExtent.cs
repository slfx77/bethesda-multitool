using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>One position a level places something at, in the world frame (<see cref="BattlespireWorldFrame" />).</summary>
/// <param name="Point">The map point.</param>
/// <param name="Height">The height in world units, positive up.</param>
internal readonly record struct BattlespireWorldPosition(MapPoint Point, double Height);

/// <summary>
///     Where a level places things: every OBJD placement, LITD light and FLAD flat at its POSI, and the extents the catalog's
///     framing and the scene's bounds are taken from. Positions are origins, not extents: a placed mesh reaches past its
///     POSI by a size the level does not store, so every extent here keeps a margin (<see cref="Margin" />).
/// </summary>
internal static class BattlespireWorldExtent
{
    /// <summary>The smallest margin kept around the positions: 512 world units (a presentation choice).</summary>
    public const double MinimumMargin = 512;

    /// <summary>Every position the level places something at, in chunk order (OBJD, LITD, FLAD).</summary>
    /// <param name="file">The parsed level.</param>
    /// <returns>The positions.</returns>
    public static IEnumerable<BattlespireWorldPosition> Positions(Bs6File file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return EnumeratePositions(file);
    }

    /// <summary>
    ///     The margin kept on every side of the positions: a tenth of their larger horizontal extent, at least
    ///     <see cref="MinimumMargin" />.
    /// </summary>
    /// <param name="width">The positions' extent along map x.</param>
    /// <param name="height">The positions' extent along map y.</param>
    /// <returns>The margin in world units.</returns>
    public static double Margin(double width, double height)
    {
        return Math.Max(MinimumMargin, Math.Max(width, height) / 10);
    }

    /// <summary>
    ///     The map rectangle the level's positions span, widened on every side by <see cref="Margin" />: the rectangle an
    ///     entry frames when it opens. Null for a level that places nothing.
    /// </summary>
    /// <param name="file">The parsed level.</param>
    /// <returns>The rectangle, or null.</returns>
    public static MapRectangle? Content(Bs6File file)
    {
        ArgumentNullException.ThrowIfNull(file);
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        foreach (var position in EnumeratePositions(file))
        {
            minX = Math.Min(minX, position.Point.X);
            minY = Math.Min(minY, position.Point.Y);
            maxX = Math.Max(maxX, position.Point.X);
            maxY = Math.Max(maxY, position.Point.Y);
        }

        if (!double.IsFinite(minX))
        {
            return null;
        }

        var margin = Margin(maxX - minX, maxY - minY);
        return new MapRectangle(minX - margin, minY - margin, maxX - minX + 2 * margin, maxY - minY + 2 * margin);
    }

    private static IEnumerable<BattlespireWorldPosition> EnumeratePositions(Bs6File file)
    {
        foreach (var row in file.Objects)
        {
            yield return At(row.Position);
        }

        foreach (var row in file.Lights)
        {
            yield return At(row.Position);
        }

        foreach (var row in file.Flats)
        {
            yield return At(row.Position);
        }
    }

    private static BattlespireWorldPosition At(Bs6Vector position)
    {
        return new BattlespireWorldPosition(BattlespireWorldFrame.FromPosition(position),
            BattlespireWorldFrame.Height(position));
    }
}
