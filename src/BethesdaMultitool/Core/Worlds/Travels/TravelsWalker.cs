using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>A move of the Stormhold and Dawnstar walk: the game's actions 1 to 4 and its two sidesteps.</summary>
internal enum TravelsWalkAction
{
    /// <summary>Action 1: one cell ahead (UP, key 2).</summary>
    Forward = 1,

    /// <summary>Action 2: one cell behind, the facing kept (DOWN, key 8).</summary>
    Back = 2,

    /// <summary>Action 3: a quarter turn clockwise, N to E (RIGHT).</summary>
    TurnRight = 3,

    /// <summary>Action 4: a quarter turn counterclockwise, N to W (LEFT).</summary>
    TurnLeft = 4,

    /// <summary>Key 4: action 4, then 1, then 3 (this app's number).</summary>
    SidestepLeft = 5,

    /// <summary>Key 6: action 3, then 1, then 4 (this app's number).</summary>
    SidestepRight = 6
}

/// <summary>Why a move did not move the walk.</summary>
internal enum TravelsWalkRefusal
{
    /// <summary>Accepted.</summary>
    None,

    /// <summary>The target cell has bit 1.</summary>
    Rock,

    /// <summary>The target cell has bit 32 while the objects are shown.</summary>
    Person,

    /// <summary>The target cell has bit 2 while the objects are shown.</summary>
    Monster,

    /// <summary>The edge's row names no map (0 or less, or past 37): the game would throw (S5 2.2 point 2).</summary>
    NoMapBeyond,

    /// <summary>The cross coordinate falls outside the map beyond: the game would throw (S5 2.2 point 3).</summary>
    NoCellBeyond
}

/// <summary>Where the walk stands: a game, a map, a cell of it and a facing (1 north, 2 east, 3 south, 4 west).</summary>
/// <param name="Game">Stormhold or Dawnstar.</param>
/// <param name="MapId">The map, 1 (the hub) to 37.</param>
/// <param name="X">The column, 0 the west.</param>
/// <param name="Y">The row, 0 the north.</param>
/// <param name="Facing">The facing, 1 to 4.</param>
internal readonly record struct TravelsWalkState(BethesdaGame Game, int MapId, int X, int Y, int Facing)
{
    /// <summary>The place without the game.</summary>
    public TravelsScreenPlace Place => new(MapId, X, Y, Facing);

    /// <summary>A state of a game at a place.</summary>
    /// <param name="game">The game.</param>
    /// <param name="place">The place.</param>
    /// <returns>The state.</returns>
    public static TravelsWalkState At(BethesdaGame game, TravelsScreenPlace place)
    {
        return new TravelsWalkState(game, place.MapId, place.X, place.Y, place.Facing);
    }
}

/// <summary>The outcome of one move.</summary>
/// <param name="State">The state after the move (the same state when refused).</param>
/// <param name="Refusal">Why it did not move, or None.</param>
/// <param name="Warped">Whether a forward or back commit entered the special cell and was sent to the hub.</param>
internal sealed record TravelsWalkStep(TravelsWalkState State, TravelsWalkRefusal Refusal, bool Warped);

/// <summary>
///     The steps of the Stormhold and Dawnstar walk over every map's stored cells: one cell ahead or behind, a quarter
///     turn, the two sidesteps, the step across an edge with the hub shift, the cells that refuse a step, and the special
///     cell's warp. Pure: no picture, file or clock.
/// </summary>
/// <remarks>
///     <para>
///         <b>One commit</b> (TRAVELS-3D S5 2.1, S7 2.2, Read). Forward targets the cell one ahead along the facing
///         (north y - 1, east x + 1, south y + 1, west x - 1), Back the cell one behind with the facing kept; a turn
///         targets the player's own cell with the facing plus one (right, 4 wraps to 1: clockwise) or minus one (left).
///         A forward or back target outside the map crosses the edge first (below); then the target cell is tested
///         (<see cref="Blocking" />), for a turn the player's own cell (S7 2.2, finding K7), and only an accepted
///         commit moves. A refused move leaves the state as it was.
///     </para>
///     <para>
///         <b>Across an edge</b> (S5 2.1, the same table for Stormhold, S5 3.3; Read). The map entered is the one the
///         left map's row names for that edge (<see cref="TravelsDungeonLayout.Neighbor" />); the crossed coordinate
///         becomes 0 or the last of the map entered, the other moves by (size entered - size left) / 2 when the hub is
///         one of the two (<see cref="TravelsSceneNeighbors.ShiftOf" />: +8 into a dungeon, -8 into the hub), and the
///         facing is kept. Where the game would fail (an edge whose row names no map, or a cross coordinate outside the
///         map entered: S5 2.2 points 2 and 3) this app refuses the step (<see cref="TravelsWalkRefusal.NoMapBeyond" />,
///         <see cref="TravelsWalkRefusal.NoCellBeyond" />): an app choice.
///     </para>
///     <para>
///         <b>What blocks</b> (S7 2.1, Read): the target map's stored cell, no sampler: bit 1 (rock), then bit 32 (a
///         person), then bit 2 (a monster); every other value is entered, a chest's included. The game always tests
///         the three; this app tests bits 32 and 2 only while the objects are shown, so that a step is never refused by
///         something the picture does not draw (an app choice). With the objects shown the cells are each map's object
///         grid, else its walls' grid.
///     </para>
///     <para>
///         <b>The sidesteps</b> (S5 2.3 item 4, S7 1.2, Read): key 4 is a left turn, a forward commit and a right
///         turn, key 6 the mirror. The second turn runs whether or not the forward commit was accepted, so a blocked
///         sidestep leaves the player where he was, facing as before. After a forward commit that warped, Dawnstar
///         skips the second turn and Stormhold runs it at the camp (S7 1.2, finding K1, Inferred from Read lines). One
///         refusal is reported for the three commits: the forward commit's, else the first turn's, else the second's
///         (an app choice; the game discards the result).
///     </para>
///     <para>
///         <b>The warp</b> (S7 3.3, Read): a forward or back commit onto a cell with bit 8 sends the player to the hub,
///         Dawnstar's town (13, 6) facing west, Stormhold's camp (12, 14) facing north, with no test of that cell.
///     </para>
///     <para>
///         <b>Not simulated:</b> the stat a step costs and the refusal of every move at zero, fights, chests and bags
///         and the crystal, talk and the way back after a warp, messages and map names, Dawnstar's roaming monster and
///         Stormhold's boss healing, the 250 ms pass and its busy flag, and Dawnstar's stale sidestep flag after a way
///         back (S7 1.2, 1.3, 2.3, 3.1 to 3.3).
///     </para>
///     <para>
///         <b>Not the sampler.</b> <see cref="TravelsCellSampler" /> reads a cell at any distance past an edge
///         (Dawnstar continues, Stormhold clamps), gives rock for a missing neighbor or a cell outside it, and makes up
///         Dawnstar's gate; the walk moves one cell and refuses there instead (S5 2.2). Written from the clean-room
///         specifications of the games' edges and steps (TRAVELS-3D S5, S7), themselves read from the games' classes
///         with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal sealed class TravelsWalker
{
    // S7 3.3: Dawnstar's warp ends in the town at (13, 6) facing west, Stormhold's in the camp at (12, 14) facing north.
    private const int DawnstarWarpX = 13;
    private const int DawnstarWarpY = 6;
    private const int StormholdWarpX = 12;
    private const int StormholdWarpY = 14;

    private readonly TravelsDungeonLayout _layout;
    private readonly TravelsInteriorGrid[] _objects;
    private readonly TravelsInteriorGrid[] _walls;

    /// <summary>A walker over a placed layout and every map's two grids.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="layout">The placed layout of the install's 37 maps.</param>
    /// <param name="walls">Every map's walls' grid, in map order (map 1 first).</param>
    /// <param name="objects">Every map's object grid, in map order (its walls' grid where no object was placed).</param>
    /// <exception cref="ArgumentNullException">An argument or a grid is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    /// <exception cref="ArgumentException">
    ///     The layout does not place, a list does not hold 37 grids, or a grid is not its map's size.
    /// </exception>
    public TravelsWalker(BethesdaGame game, TravelsDungeonLayout layout, IReadOnlyList<TravelsInteriorGrid> walls,
        IReadOnlyList<TravelsInteriorGrid> objects)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(walls);
        ArgumentNullException.ThrowIfNull(objects);
        if (game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game, "Only Stormhold and Dawnstar share this engine.");
        }

        if (!layout.IsPlaced)
        {
            throw new ArgumentException(
                "The layout does not place on one plane, so no step across an edge can be resolved.", nameof(layout));
        }

        Game = game;
        _layout = layout;
        _walls = Checked(walls, layout, nameof(walls));
        _objects = Checked(objects, layout, nameof(objects));
    }

    /// <summary>The game.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The stored value of a cell: the map's object grid while the objects are shown, else its walls' grid.</summary>
    /// <param name="mapId">The map, 1 to 37.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="objectsShown">Whether the objects are shown.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The map id is not 1 to 37 or the cell is outside the map.</exception>
    public TravelsCellBits Cell(int mapId, int x, int y, bool objectsShown)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mapId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mapId, TravelsGeometryTable.RowCount);
        if (objectsShown)
        {
            return _objects[mapId - 1][x, y];
        }

        return _walls[mapId - 1][x, y];
    }

    /// <summary>
    ///     What a cell holds that refuses a step onto it (see the type remarks): rock always, a person or a monster only
    ///     while the objects are shown, in that order; None when a step may end there.
    /// </summary>
    /// <param name="mapId">The map, 1 to 37.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="objectsShown">Whether the objects are shown.</param>
    /// <returns>The refusal, or None.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The map id is not 1 to 37 or the cell is outside the map.</exception>
    public TravelsWalkRefusal Blocking(int mapId, int x, int y, bool objectsShown)
    {
        var value = Cell(mapId, x, y, objectsShown);
        if ((value & TravelsCellBits.Rock) != 0)
        {
            return TravelsWalkRefusal.Rock;
        }

        if (!objectsShown)
        {
            return TravelsWalkRefusal.None;
        }

        if ((value & TravelsCellBits.Person) != 0)
        {
            return TravelsWalkRefusal.Person;
        }

        if ((value & TravelsCellBits.Monster) != 0)
        {
            return TravelsWalkRefusal.Monster;
        }

        return TravelsWalkRefusal.None;
    }

    /// <summary>One move from a state (see the type remarks).</summary>
    /// <param name="state">Where the walk stands.</param>
    /// <param name="action">The move.</param>
    /// <param name="objectsShown">Whether the objects are shown (and block).</param>
    /// <returns>The outcome: the new state, or the same one with the refusal.</returns>
    /// <exception cref="ArgumentException">The state is another game's.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The state's map, cell or facing is outside the game's ranges, or the move is not one of the six.
    /// </exception>
    public TravelsWalkStep Step(TravelsWalkState state, TravelsWalkAction action, bool objectsShown)
    {
        CheckState(state);
        return action switch
        {
            TravelsWalkAction.Forward or TravelsWalkAction.Back or TravelsWalkAction.TurnRight
                or TravelsWalkAction.TurnLeft => Commit(state, (int)action, objectsShown),
            TravelsWalkAction.SidestepLeft => Sidestep(state, TravelsWalkAction.TurnLeft, TravelsWalkAction.TurnRight,
                objectsShown),
            TravelsWalkAction.SidestepRight => Sidestep(state, TravelsWalkAction.TurnRight, TravelsWalkAction.TurnLeft,
                objectsShown),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Not a move of the games.")
        };
    }

    /// <summary>
    ///     The cell of a state's map nearest to it that refuses no step (<see cref="Blocking" />), by the smallest
    ///     squared distance, rows (y) outer and columns (x) inner, replaced only on a strictly smaller distance; the
    ///     facing kept. An app rule, for a start whose cell refuses.
    /// </summary>
    /// <param name="around">The state.</param>
    /// <param name="objectsShown">Whether the objects are shown (and block).</param>
    /// <returns>The state moved to that cell, or the state itself when its cell refuses nothing.</returns>
    /// <exception cref="ArgumentException">The state is another game's.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The state's map, cell or facing is outside the game's ranges.</exception>
    /// <exception cref="InvalidDataException">Every cell of the map refuses a step.</exception>
    public TravelsWalkState Nearest(TravelsWalkState around, bool objectsShown)
    {
        CheckState(around);
        var size = _layout.Map(around.MapId)!.Size;
        var best = -1L;
        var bestX = 0;
        var bestY = 0;
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                if (Blocking(around.MapId, x, y, objectsShown) != TravelsWalkRefusal.None)
                {
                    continue;
                }

                var dx = (long)x - around.X;
                var dy = (long)y - around.Y;
                var distance = dx * dx + dy * dy;
                if (best < 0 || distance < best)
                {
                    best = distance;
                    bestX = x;
                    bestY = y;
                }
            }
        }

        if (best < 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"Map {around.MapId} has no cell to stand in: every cell refuses a step."));
        }

        return around with { X = bestX, Y = bestY };
    }

    /// <summary>The grids of a list, checked against the layout (see the constructor).</summary>
    /// <param name="grids">The grids in map order.</param>
    /// <param name="layout">The placed layout.</param>
    /// <param name="name">The parameter's name.</param>
    /// <returns>A copy of the list.</returns>
    private static TravelsInteriorGrid[] Checked(IReadOnlyList<TravelsInteriorGrid> grids, TravelsDungeonLayout layout,
        string name)
    {
        if (grids.Count != TravelsGeometryTable.RowCount)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The walk takes one grid for each of the {TravelsGeometryTable.RowCount} maps; {grids.Count} " +
                $"were given."), name);
        }

        var copy = new TravelsInteriorGrid[grids.Count];
        for (var index = 0; index < copy.Length; index++)
        {
            var grid = grids[index];
            ArgumentNullException.ThrowIfNull(grid, name);
            var id = index + 1;
            var size = layout.Map(id)!.Size;
            if (grid.Size != size)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Map {id} is {size} x {size} cells; the grid given is {grid.Size} x {grid.Size}."), name);
            }

            copy[index] = grid;
        }

        return copy;
    }

    /// <summary>The direction one cell ahead of a facing: north (0, -1), east (1, 0), south (0, 1), west (-1, 0).</summary>
    /// <param name="facing">The facing, 1 to 4.</param>
    /// <returns>The step in x and y.</returns>
    private static (int X, int Y) Ahead(int facing)
    {
        return facing switch
        {
            TravelsWorldSceneBuilder.North => (0, -1),
            TravelsWorldSceneBuilder.East => (1, 0),
            TravelsWorldSceneBuilder.South => (0, 1),
            _ => (-1, 0)
        };
    }

    /// <summary>Refuses a state of another game or outside the game's ranges.</summary>
    /// <param name="state">The state.</param>
    private void CheckState(TravelsWalkState state)
    {
        if (state.Game != Game)
        {
            throw new ArgumentException("The state is another game's walk.", nameof(state));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(state.MapId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(state.MapId, TravelsGeometryTable.RowCount);
        var size = _layout.Map(state.MapId)!.Size;
        ArgumentOutOfRangeException.ThrowIfNegative(state.X);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(state.X, size);
        ArgumentOutOfRangeException.ThrowIfNegative(state.Y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(state.Y, size);
        ArgumentOutOfRangeException.ThrowIfLessThan(state.Facing, TravelsWorldSceneBuilder.North);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(state.Facing, TravelsWorldSceneBuilder.West);
    }

    /// <summary>A sidestep: a turn, a forward commit and the turn back (see the type remarks).</summary>
    /// <param name="state">Where the walk stands.</param>
    /// <param name="first">The first turn.</param>
    /// <param name="back">The turn back.</param>
    /// <param name="objectsShown">Whether the objects are shown.</param>
    /// <returns>The outcome.</returns>
    private TravelsWalkStep Sidestep(TravelsWalkState state, TravelsWalkAction first, TravelsWalkAction back,
        bool objectsShown)
    {
        var turned = Commit(state, (int)first, objectsShown);
        var stepped = Commit(turned.State, (int)TravelsWalkAction.Forward, objectsShown);
        var refusal = stepped.Refusal;
        if (refusal == TravelsWalkRefusal.None)
        {
            refusal = turned.Refusal;
        }

        // S7 1.2 (finding K1): Dawnstar skips the turn back after a warp; Stormhold turns back at the camp.
        if (stepped.Warped && Game == BethesdaGame.Dawnstar)
        {
            return new TravelsWalkStep(stepped.State, refusal, true);
        }

        var restored = Commit(stepped.State, (int)back, objectsShown);
        if (refusal == TravelsWalkRefusal.None)
        {
            refusal = restored.Refusal;
        }

        return new TravelsWalkStep(restored.State, refusal, stepped.Warped);
    }

    /// <summary>One commit of a game action, 1 to 4 (see the type remarks).</summary>
    /// <param name="state">Where the walk stands.</param>
    /// <param name="action">The game's action number.</param>
    /// <param name="objectsShown">Whether the objects are shown.</param>
    /// <returns>The outcome.</returns>
    private TravelsWalkStep Commit(TravelsWalkState state, int action, bool objectsShown)
    {
        if (action is 3 or 4)
        {
            // S7 2.2 (finding K7): a turn's target is the player's own cell, tested like a step's.
            var own = Blocking(state.MapId, state.X, state.Y, objectsShown);
            if (own != TravelsWalkRefusal.None)
            {
                return new TravelsWalkStep(state, own, false);
            }

            var facing = action == 3 ? state.Facing % 4 + 1 : (state.Facing + 2) % 4 + 1;
            return new TravelsWalkStep(state with { Facing = facing }, TravelsWalkRefusal.None, false);
        }

        var distance = action == 1 ? 1 : -1;
        var (aheadX, aheadY) = Ahead(state.Facing);
        var (target, crossing) = Across(state, state.X + aheadX * distance, state.Y + aheadY * distance);
        if (target is not { } at)
        {
            return new TravelsWalkStep(state, crossing, false);
        }

        var blocking = Blocking(at.MapId, at.X, at.Y, objectsShown);
        if (blocking != TravelsWalkRefusal.None)
        {
            return new TravelsWalkStep(state, blocking, false);
        }

        if ((Cell(at.MapId, at.X, at.Y, objectsShown) & TravelsCellBits.Warp) != 0)
        {
            return new TravelsWalkStep(WarpPlace(), TravelsWalkRefusal.None, true);
        }

        return new TravelsWalkStep(at, TravelsWalkRefusal.None, false);
    }

    /// <summary>
    ///     The target of a one-cell move: the cell itself inside the map, else the cell across the edge in the map the
    ///     row names (see the type remarks), or a refusal.
    /// </summary>
    /// <param name="state">Where the walk stands.</param>
    /// <param name="x">The target column in the map's own cells.</param>
    /// <param name="y">The target row in the map's own cells.</param>
    /// <returns>The target state, or null with the refusal.</returns>
    private (TravelsWalkState? Target, TravelsWalkRefusal Refusal) Across(TravelsWalkState state, int x, int y)
    {
        var map = _layout.Map(state.MapId)!;
        TravelsEdge edge;
        if (x < 0)
        {
            edge = TravelsEdge.West;
        }
        else if (x >= map.Size)
        {
            edge = TravelsEdge.East;
        }
        else if (y < 0)
        {
            edge = TravelsEdge.North;
        }
        else if (y >= map.Size)
        {
            edge = TravelsEdge.South;
        }
        else
        {
            return (state with { X = x, Y = y }, TravelsWalkRefusal.None);
        }

        if (TravelsDungeonLayout.Neighbor(map.Row, edge) is not { } id || _layout.Map(id) is not { } beyond)
        {
            return (null, TravelsWalkRefusal.NoMapBeyond);
        }

        // S5 2.1: the cross coordinate moves by +8 into a dungeon from the hub and by -8 into the hub.
        var shift = TravelsSceneNeighbors.ShiftOf(map, beyond);
        var (newX, newY) = edge switch
        {
            TravelsEdge.West => (beyond.Size - 1, y + shift),
            TravelsEdge.East => (0, y + shift),
            TravelsEdge.North => (x + shift, beyond.Size - 1),
            _ => (x + shift, 0)
        };
        if (newX < 0 || newY < 0 || newX >= beyond.Size || newY >= beyond.Size)
        {
            return (null, TravelsWalkRefusal.NoCellBeyond);
        }

        return (new TravelsWalkState(Game, id, newX, newY, state.Facing), TravelsWalkRefusal.None);
    }

    /// <summary>Where the special cell sends the walk (see the type remarks).</summary>
    /// <returns>The hub's warp place of the game.</returns>
    private TravelsWalkState WarpPlace()
    {
        if (Game == BethesdaGame.Dawnstar)
        {
            return new TravelsWalkState(Game, TravelsDungeonLayout.HubId, DawnstarWarpX, DawnstarWarpY,
                TravelsWorldSceneBuilder.West);
        }

        return new TravelsWalkState(Game, TravelsDungeonLayout.HubId, StormholdWarpX, StormholdWarpY,
            TravelsWorldSceneBuilder.North);
    }
}
