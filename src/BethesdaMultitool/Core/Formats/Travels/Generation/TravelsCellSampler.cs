using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     The engine's cell read of a Stormhold or Dawnstar world: the value of any cell (x, y) of a map's own grid, a cell
///     past one of its edges included, as the first-person view asks for it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Inside.</b> A cell inside the map's own grid is its stored value. Past an edge the edge is chosen in a fixed
///         order: west when x is below 0, else east when x reaches the width, else north when y is below 0, else south;
///         a diagonal cell therefore takes its x edge. A link of 0 or less names no neighbor and reads as rock.
///     </para>
///     <para>
///         <b>Dawnstar continues, Stormhold clamps.</b> Dawnstar continues into the neighbor: the cell is moved by the
///         neighbor's size across the edge and, when the hub (map 1) is one of the two maps, shifted along the edge by
///         half the size difference, the shifted coordinates cut to a signed byte as the game stores them. Two cells past
///         a hub edge an empty cell is shown as a gate. Stormhold clamps to the neighbor's border row or column at every
///         distance, with the same shift along a hub edge and no cut, and has no gate. A mapped cell outside the
///         neighbor reads as rock; every map counts as ready, so the neighbor's stored value is returned. Written from the
///         clean-room specification of the games' cell read (TRAVELS-3D S5 1.1 to 1.4 and 3.1 to 3.2), itself read
///         from the games' classes with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
///     <para>
///         <b>Refusals.</b> A link above the 37 maps the game holds and a self link whose read falls outside the map's
///         own grid are <see cref="InvalidDataException" />s: the specification gives no result for the first, and the
///         game's array read fails for the second (Inferred). No retail row has either.
///     </para>
///     <para>
///         <b>Values.</b> The game's cells are signed bytes; here they are the unsigned <see cref="TravelsCellBits" />,
///         which hold 0 to 64 only, so every bit test agrees. <see cref="TravelsCellBits.Gate" /> is a result of this
///         read, never a stored value.
///     </para>
/// </remarks>
internal sealed class TravelsCellSampler
{
    private readonly BethesdaGame _game;
    private readonly ImmutableArray<TravelsDungeonLink> _rows;
    private readonly TravelsInteriorGrid[] _grids;

    /// <summary>Takes a world's graph and the grid of every map, checked.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="graph">The install's parsed <c>geomin.dat</c>: 37 rows, row i being map i + 1.</param>
    /// <param name="grids">The grid of every map in id order: 19 x 19 for map 1, 35 x 35 for maps 2 to 37.</param>
    /// <exception cref="ArgumentNullException">An argument or a grid is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    /// <exception cref="ArgumentException">The graph or the grids are not those of a Travels world.</exception>
    public TravelsCellSampler(BethesdaGame game, TravelsGeometryTable graph, IReadOnlyList<TravelsInteriorGrid> grids)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(grids);
        for (var i = 0; i < grids.Count; i++)
        {
            if (grids[i] is null)
            {
                throw new ArgumentNullException(nameof(grids),
                    string.Create(CultureInfo.InvariantCulture, $"Map {i + 1} has no grid."));
            }
        }

        if (game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game, "Only Stormhold and Dawnstar share this engine.");
        }

        if (graph.Dungeons.Length != TravelsGeometryTable.RowCount)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A Travels world has {TravelsGeometryTable.RowCount} maps; the graph has {graph.Dungeons.Length} rows."),
                nameof(graph));
        }

        for (var i = 0; i < graph.Dungeons.Length; i++)
        {
            var id = graph.Dungeons[i].Id;
            if (id != i + 1)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Row {i} of the graph is map {id}; map {i + 1} belongs there."), nameof(graph));
            }
        }

        if (grids.Count != TravelsGeometryTable.RowCount)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A Travels world has {TravelsGeometryTable.RowCount} maps; {grids.Count} grids were given."),
                nameof(grids));
        }

        for (var i = 0; i < grids.Count; i++)
        {
            var size = grids[i].Size;
            var expected = TravelsDungeonLayout.DungeonSize;
            if (i == 0)
            {
                expected = TravelsDungeonLayout.HubSize;
            }

            if (size != expected)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"Map {i + 1}'s grid is {size} x {size} cells; the game's map {i + 1} is {expected} x {expected}."),
                    nameof(grids));
            }
        }

        _game = game;
        _rows = graph.Dungeons;
        _grids = [.. grids];
    }

    /// <summary>The value the game's view reads for cell (x, y) of a map (see the type remarks).</summary>
    /// <param name="mapId">The 1-based id of the map whose grid the cell is given in.</param>
    /// <param name="x">The column in that map's grid; may lie outside it.</param>
    /// <param name="y">The row in that map's grid; may lie outside it.</param>
    /// <returns>The cell's value; <see cref="TravelsCellBits.Gate" /> for a Dawnstar gate.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not 1 to 37.</exception>
    /// <exception cref="InvalidDataException">
    ///     The edge's link names a map above 37, or a self link reads outside the map's own grid.
    /// </exception>
    public TravelsCellBits Sample(int mapId, int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mapId, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(mapId, TravelsGeometryTable.RowCount);
        var own = _grids[mapId - 1];
        var size = own.Size;
        var row = _rows[mapId - 1];
        TravelsEdge edge;
        int neighbor;
        if (x < 0)
        {
            edge = TravelsEdge.West;
            neighbor = row.West;
        }
        else if (x >= size)
        {
            edge = TravelsEdge.East;
            neighbor = row.East;
        }
        else if (y < 0)
        {
            edge = TravelsEdge.North;
            neighbor = row.North;
        }
        else if (y >= size)
        {
            edge = TravelsEdge.South;
            neighbor = row.South;
        }
        else
        {
            return own[x, y];
        }

        if (neighbor <= 0)
        {
            return TravelsCellBits.Rock;
        }

        if (neighbor > TravelsGeometryTable.RowCount)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"Map {mapId}'s {TravelsDungeonLayout.Name(edge)} link names map {neighbor}; the game holds " +
                $"{TravelsGeometryTable.RowCount} maps, so its view cannot read past that edge."));
        }

        var hub = neighbor == TravelsDungeonLayout.HubId || mapId == TravelsDungeonLayout.HubId;
        var other = _grids[neighbor - 1];
        var (mappedX, mappedY, gate) = _game == BethesdaGame.Dawnstar
            ? MapDawnstar(edge, x, y, size, other.Size, hub)
            : MapStormhold(edge, x, y, size, other.Size, hub);

        if (neighbor == mapId)
        {
            var cellX = mappedX;
            var cellY = mappedY;
            if (_game == BethesdaGame.Stormhold)
            {
                cellX = x;
                cellY = y;
            }

            if (cellX >= 0 && cellX < size && cellY >= 0 && cellY < size)
            {
                return own[cellX, cellY];
            }

            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"Map {mapId}'s {TravelsDungeonLayout.Name(edge)} link names map {mapId} itself, and the game reads " +
                $"its own grid at ({cellX}, {cellY}), outside it; the game's read fails there."));
        }

        if (mappedX < 0 || mappedX >= other.Size || mappedY < 0 || mappedY >= other.Size)
        {
            return TravelsCellBits.Rock;
        }

        var stored = other[mappedX, mappedY];
        if (gate && stored == TravelsCellBits.Open)
        {
            return TravelsCellBits.Gate;
        }

        return stored;
    }

    /// <summary>
    ///     Dawnstar's mapping of a cell past an edge into the neighbor's grid: moved across by the neighbor's size, shifted
    ///     along a hub edge and cut to a signed byte; the gate test two cells past a hub edge.
    /// </summary>
    /// <param name="edge">The edge crossed.</param>
    /// <param name="x">The column in the own grid.</param>
    /// <param name="y">The row in the own grid.</param>
    /// <param name="ownSize">The own grid's size.</param>
    /// <param name="otherSize">The neighbor's size.</param>
    /// <param name="hub">Whether the hub is one of the two maps.</param>
    /// <returns>The cell in the neighbor's grid and whether an empty cell there is a gate.</returns>
    private static (int X, int Y, bool Gate) MapDawnstar(TravelsEdge edge, int x, int y, int ownSize, int otherSize,
        bool hub)
    {
        var shift = (otherSize - ownSize) / 2;
        if (edge == TravelsEdge.West)
        {
            var westX = Cut(otherSize + x);
            var westY = y;
            if (hub)
            {
                westY = Cut(y + shift);
            }

            return (westX, westY, hub && westX == otherSize - 2);
        }

        if (edge == TravelsEdge.East)
        {
            var eastX = x - ownSize;
            var eastY = y;
            if (hub)
            {
                eastY = Cut(y + shift);
            }

            return (eastX, eastY, hub && eastX == 1);
        }

        if (edge == TravelsEdge.North)
        {
            var northY = Cut(otherSize + y);
            var northX = x;
            if (hub)
            {
                northX = Cut(x + shift);
            }

            return (northX, northY, hub && northY == otherSize - 2);
        }

        var southY = y - ownSize;
        var southX = x;
        if (hub)
        {
            southX = Cut(x + shift);
        }

        return (southX, southY, hub && southY == 1);
    }

    /// <summary>
    ///     Stormhold's mapping of a cell past an edge: clamped to the neighbor's border row or column, shifted along a hub
    ///     edge without a cut; never a gate.
    /// </summary>
    /// <param name="edge">The edge crossed.</param>
    /// <param name="x">The column in the own grid.</param>
    /// <param name="y">The row in the own grid.</param>
    /// <param name="ownSize">The own grid's size.</param>
    /// <param name="otherSize">The neighbor's size.</param>
    /// <param name="hub">Whether the hub is one of the two maps.</param>
    /// <returns>The cell in the neighbor's grid, and false.</returns>
    private static (int X, int Y, bool Gate) MapStormhold(TravelsEdge edge, int x, int y, int ownSize, int otherSize,
        bool hub)
    {
        var shift = 0;
        if (hub)
        {
            shift = (otherSize - ownSize) / 2;
        }

        if (edge == TravelsEdge.West)
        {
            return (otherSize - 1, y + shift, false);
        }

        if (edge == TravelsEdge.East)
        {
            return (0, y + shift, false);
        }

        if (edge == TravelsEdge.North)
        {
            return (x + shift, otherSize - 1, false);
        }

        return (x + shift, 0, false);
    }

    /// <summary>A coordinate cut to the signed byte the game stores it in, widened back.</summary>
    /// <param name="value">The coordinate.</param>
    /// <returns>The low eight bits read as a signed byte.</returns>
    private static int Cut(int value)
    {
        return unchecked((sbyte)value);
    }
}
