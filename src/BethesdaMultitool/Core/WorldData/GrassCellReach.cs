using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Whether any grass of a cell can lie within a grass reach. The test is the cell's square, grown by the distance
///     a grass origin can stand outside it, against a circle around the viewer. The drawn cull keeps a grass placement
///     only when its origin lies within the grass hard end (<c>GrassDistanceCullPolicy.Passes</c>), so a cell this
///     rejects has no grass the cull could keep, and <see cref="WorldRenderCache" /> bakes it without its grass.
/// </summary>
internal static class GrassCellReach
{
    /// <summary>
    ///     Room for rounding, in world units. Outside Oblivion a grass origin never leaves its cell's square: the
    ///     scatter drops a candidate whose position, after quantization, is off the cell's own land.
    /// </summary>
    internal const float RoundingMargin = 1f;

    /// <summary>
    ///     The farthest a grass origin of this game can stand outside its cell's square. Oblivion moves a candidate
    ///     by up to its grass record's position range in each axis, floors it, and keeps one that lands on a neighbor
    ///     cell's land, so the margin there is the largest position range of any grass record, and one unit for the
    ///     floor.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="grasses">The game's grass records, or null.</param>
    /// <returns>The margin in world units; infinite when a record's range is, which makes every cell want its
    /// grass.</returns>
    internal static float OutsideCellMargin(BethesdaGame game, IReadOnlyDictionary<uint, GrassRecord>? grasses)
    {
        var margin = RoundingMargin;
        if (game != BethesdaGame.Oblivion || grasses is null)
        {
            return margin;
        }

        foreach (var grass in grasses.Values)
        {
            // A range that is not a number places nothing: the candidate's position is not a number either.
            if (grass.Data is { } data && !float.IsNaN(data.PositionRange))
            {
                margin = MathF.Max(margin, MathF.Abs(data.PositionRange) + 1f + RoundingMargin);
            }
        }

        return margin;
    }

    /// <summary>Tests whether a point of the grown cell square lies within the reach.</summary>
    /// <param name="gridX">The cell's grid X.</param>
    /// <param name="gridY">The cell's grid Y.</param>
    /// <param name="cellSize">The cell's side in world units.</param>
    /// <param name="margin">How far a grass origin can stand outside the square.</param>
    /// <param name="centerX">The viewer's X.</param>
    /// <param name="centerY">The viewer's Y.</param>
    /// <param name="reachSquared">The squared horizontal reach; positive infinity reaches every cell.</param>
    /// <returns>False only when every point of the grown square is beyond the reach.</returns>
    internal static bool MayReach(int gridX, int gridY, float cellSize, float margin, float centerX, float centerY,
        float reachSquared)
    {
        var minX = (gridX * cellSize) - margin;
        var maxX = ((gridX + 1) * cellSize) + margin;
        var minY = (gridY * cellSize) - margin;
        var maxY = ((gridY + 1) * cellSize) + margin;
        var dx = MathF.Max(0f, MathF.Max(minX - centerX, centerX - maxX));
        var dy = MathF.Max(0f, MathF.Max(minY - centerY, centerY - maxY));
        // Written as "not beyond" so a value that is not a number keeps the grass.
        return !((dx * dx) + (dy * dy) > reachSquared);
    }
}
