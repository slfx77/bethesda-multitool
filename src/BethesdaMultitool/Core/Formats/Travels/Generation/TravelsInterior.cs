using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>One cell of a map's own grid (x east, y south, from the map's north-west corner).</summary>
/// <param name="X">The column.</param>
/// <param name="Y">The row.</param>
internal readonly record struct TravelsCell(int X, int Y);

/// <summary>
///     One room the wall generator accepted: its corners and the point it lists for the corridor pass, the six values
///     the engine keeps for the room, in the engine's order.
/// </summary>
/// <param name="X0">The west column.</param>
/// <param name="Y0">The north row.</param>
/// <param name="X1">The east column.</param>
/// <param name="Y1">The south row.</param>
/// <param name="PointX">The column of the room's point.</param>
/// <param name="PointY">The row of the room's point.</param>
internal readonly record struct TravelsRoom(int X0, int Y0, int X1, int Y1, int PointX, int PointY)
{
    /// <summary>The columns the room spans.</summary>
    public int Width => X1 - X0 + 1;

    /// <summary>The rows the room spans.</summary>
    public int Height => Y1 - Y0 + 1;
}

/// <summary>How an interior was built, or why it was not.</summary>
/// <param name="RuleId">The rule set that built it (a profile's or a hub rule's id).</param>
/// <param name="Seed">The seed of the map's Random (id times the game's constant), or null for the hub.</param>
/// <param name="DrawCount">The draws the wall path consumed; at a refusal, the draws made until then.</param>
/// <param name="Attempts">The room attempts made; at a refusal, the attempts made until then.</param>
/// <param name="Refusal">Why the port builds no grid for the map, or null.</param>
internal sealed record TravelsInteriorProvenance(
    string RuleId,
    long? Seed,
    int DrawCount,
    int Attempts,
    string? Refusal);

/// <summary>
///     One map's interior as the engine generates it: the grid right after the wall generator (a dungeon) or as the map
///     constructor builds it in a new session (the hub), or a refusal.
/// </summary>
/// <remarks>
///     <para>
///         <b>Generated, not read.</b> No data file holds a cell of either game. Only the walls, the special cell and the
///         hub's people are generated here; monsters, chests and items are not. A refused interior has no grid, no rooms
///         and no special cell, and its <see cref="TravelsInteriorProvenance.Refusal" /> says why.
///     </para>
/// </remarks>
/// <param name="MapId">The 1-based map id.</param>
/// <param name="Grid">The cells, or null when the map is refused.</param>
/// <param name="Rooms">The accepted rooms in acceptance order; empty for the hub and for a refused map.</param>
/// <param name="Special">The special cell, or null when no room qualifies, for the hub and for a refused map.</param>
/// <param name="Provenance">How it was built.</param>
internal sealed record TravelsInterior(
    int MapId,
    TravelsInteriorGrid? Grid,
    ImmutableArray<TravelsRoom> Rooms,
    TravelsCell? Special,
    TravelsInteriorProvenance Provenance)
{
    /// <summary>Whether a grid was generated (the map is not refused).</summary>
    [MemberNotNullWhen(true, nameof(Grid))]
    public bool IsGenerated => Grid is not null;
}
