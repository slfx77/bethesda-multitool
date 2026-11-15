using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The View rows in game units for one world (design PERF-P3A 4.8): the arithmetic of step P3a, which the window
///     reads from step P3b on. Pure. The resolver stays game-relative (no cell size); the cell size comes from the open
///     world, which only the caller knows.
///     <para>
///         D, the draw distance: a game word (GameLow, GameBest) is the game's file value
///         (<see cref="GameDetailValues.DrawDistance" />), or <see cref="GameDetailValues.OursFullDetailCells" /> cells
///         where the game has none; a number is that many cells. L, the LOD distance: Game is
///         <see cref="GameDetailValues.OursFullDetailCells" /> cells where the game has a Draw distance value at either
///         level, else D; Never is D; a number is that many cells. R, full detail, is min(L, D). Step P7 changes the
///         Game rule for a game whose far models are all drawn; step P4's memory cap and step P3b's view clamp act on R
///         later, not here.
///     </para>
/// </summary>
internal sealed record DetailDistances
{
    /// <summary>D: the draw distance in game units.</summary>
    public required float DrawDistanceUnits { get; init; }

    /// <summary>R: full models out to here, min(LOD distance, D); LOD distance Never gives D.</summary>
    public required float FullDetailUnits { get; init; }

    /// <summary>
    ///     L: the LOD distance in game units (Game: 16 cells where the game has a draw distance value, else D; a
    ///     number: that many cells); null for Never. R is min(L, D). The Performance card shows it (design PERF-P3B
    ///     4.8).
    /// </summary>
    public required float? LodDistanceUnits { get; init; }

    /// <summary>Cell LODs applies, is on, and R &lt; D (the far models would draw between R and D).</summary>
    public required bool DrawsCellLods { get; init; }

    /// <summary>
    ///     The row whose value is the view's full-detail edge: <see cref="ViewerDetailPresets.LodDistanceRow" /> when
    ///     R &lt; D, else <see cref="ViewerDetailPresets.DrawDistanceRow" />.
    /// </summary>
    public required string ViewEdgeRow { get; init; }

    /// <summary>False when D changes nothing on screen (R &lt; D and no far models): the card's "Not drawn".</summary>
    public bool DrawDistanceShown => FullDetailUnits >= DrawDistanceUnits || DrawsCellLods;

    /// <summary>
    ///     The View rows of <paramref name="resolved" /> in game units, for a world whose cells are
    ///     <paramref name="cellSize" /> units wide.
    /// </summary>
    /// <param name="resolved">The resolved values (<see cref="ViewerDetailResolver" />).</param>
    /// <param name="cellSize">
    ///     The open world's exterior cell size in game units (WorldViewData's), never a per-game default: Morrowind's
    ///     is 8,192.
    /// </param>
    /// <returns>
    ///     The distances; null when Draw distance does not apply (view Unset or Orthographic, or a game outside
    ///     Morrowind to Starfield).
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="cellSize" /> is not finite or not above zero.
    /// </exception>
    internal static DetailDistances? For(ResolvedViewerDetail resolved, float cellSize)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        if (!float.IsFinite(cellSize) || cellSize <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(cellSize), cellSize,
                "The cell size must be finite and above zero.");
        }

        if (!resolved.DrawDistance.Applies)
        {
            return null;
        }

        var game = resolved.Game;
        var oursUnits = GameDetailValues.OursFullDetailCells * cellSize;
        var drawDistance = resolved.DrawDistance.Value;
        var drawUnits = drawDistance.Kind switch
        {
            DetailValueKind.GameLow or DetailValueKind.GameBest =>
                GameDetailValues.DrawDistance(game, drawDistance.Kind)?.Units ?? oursUnits,
            DetailValueKind.Number => drawDistance.Number * cellSize,
            _ => throw new ArgumentOutOfRangeException(nameof(resolved), drawDistance.Kind,
                "Draw distance is the game's Low or best value or a number of cells.")
        };

        var lodDistance = resolved.LodDistance.Value;
        var lodUnits = lodDistance.Kind switch
        {
            DetailValueKind.Game => HasDrawDistanceValue(game) ? oursUnits : drawUnits,
            DetailValueKind.Never => drawUnits,
            DetailValueKind.Number => lodDistance.Number * cellSize,
            _ => throw new ArgumentOutOfRangeException(nameof(resolved), lodDistance.Kind,
                "LOD distance is the game's value, Never or a number of cells.")
        };

        var fullDetailUnits = Math.Min(lodUnits, drawUnits);
        var lodEdge = fullDetailUnits < drawUnits;
        return new DetailDistances
        {
            DrawDistanceUnits = drawUnits,
            FullDetailUnits = fullDetailUnits,
            LodDistanceUnits = lodDistance.Kind == DetailValueKind.Never ? null : lodUnits,
            DrawsCellLods = resolved.CellLods is { Applies: true, Value: true } && lodEdge,
            ViewEdgeRow = lodEdge ? ViewerDetailPresets.LodDistanceRow : ViewerDetailPresets.DrawDistanceRow
        };
    }

    /// <summary>
    ///     Whether the game has a Draw distance value at either level (Oblivion to Fallout 76; not Morrowind or
    ///     Starfield).
    /// </summary>
    private static bool HasDrawDistanceValue(BethesdaGame game)
    {
        return GameDetailValues.DrawDistance(game, DetailValueKind.GameLow) is not null ||
               GameDetailValues.DrawDistance(game, DetailValueKind.GameBest) is not null;
    }
}
